using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Farmacia.Dispensacion.Application.Features.CadenaFrio;

/// <summary>
/// Command interno (CDU-17): registra una lectura de temperatura de un refrigerador de red fría (sensor IoT o captura manual).
/// </summary>
public sealed record RegistrarLecturaFrioCommand(
    string Almacen,
    string? OrigenSensor,
    decimal Temperatura,
    decimal? Humedad,
    DateTime? FechaHora,
    string? PersonalUuid,
    string? Observaciones) : ICommand<LecturaFrioResponse>;

public sealed record LoteEnRiesgoItem(
    string ClaveMedicamento,
    string NombreGenerico,
    string NumeroLote,
    string? UbicacionFisica,
    int CantidadExistente);

public sealed record LecturaFrioResponse(
    string Almacen,
    string? OrigenSensor,
    decimal Temperatura,
    string Estado,
    bool Alerta,
    decimal RangoMinimo,
    decimal RangoMaximo,
    string FechaHora,
    IReadOnlyList<LoteEnRiesgoItem> LotesEnRiesgo);

public sealed class RegistrarLecturaFrioValidator : AbstractValidator<RegistrarLecturaFrioCommand>
{
    public RegistrarLecturaFrioValidator()
    {
        RuleFor(x => x.Almacen).NotEmpty().MaximumLength(100);
        RuleFor(x => x.OrigenSensor).MaximumLength(100);
        RuleFor(x => x.Temperatura).InclusiveBetween(-80m, 80m);
        RuleFor(x => x.Humedad).InclusiveBetween(0m, 100m).When(x => x.Humedad.HasValue);
        RuleFor(x => x.FechaHora)
            .Must(f => f is null || f.Value <= DateTime.Now.AddMinutes(5))
            .WithMessage("fechaHora no puede estar en el futuro.");
        RuleFor(x => x.PersonalUuid).MaximumLength(100);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
    }
}

public sealed class RegistrarLecturaFrioHandler : IRequestHandler<RegistrarLecturaFrioCommand, LecturaFrioResponse>
{
    private const string MarcaAlerta = "[ALERTA:EXCURSION_TERMICA]";

    private readonly IWriteDbContext _writeDb;
    private readonly ILogger<RegistrarLecturaFrioHandler> _logger;

    public RegistrarLecturaFrioHandler(IWriteDbContext writeDb, ILogger<RegistrarLecturaFrioHandler> logger)
    {
        _writeDb = writeDb;
        _logger = logger;
    }

    public async Task<LecturaFrioResponse> Handle(RegistrarLecturaFrioCommand request, CancellationToken cancellationToken)
    {
        var nombreAlmacen = request.Almacen.Trim().ToUpperInvariant();
        var almacen = await _writeDb.Almacenes
            .FirstOrDefaultAsync(a => a.Activo && a.Nombre.ToUpper() == nombreAlmacen, cancellationToken)
            ?? throw new NotFoundException("ALMACEN_NO_ENCONTRADO", $"No existe un almacén activo llamado '{request.Almacen.Trim()}'.");

        var sensor = string.IsNullOrWhiteSpace(request.OrigenSensor) ? null : request.OrigenSensor.Trim();
        var temperatura = decimal.Round(request.Temperatura, 2);
        var fechaHora = request.FechaHora is { } f
            ? new DateTimeOffset(DateTime.SpecifyKind(f, DateTimeKind.Local)).ToUniversalTime()
            : DateTimeOffset.UtcNow;

        var enRango = RedFria.EnRango(temperatura);
        var lotesEnRiesgo = enRango
            ? []
            : await BuscarLotesEnRiesgoAsync(almacen.AlmacenId, sensor, cancellationToken);

        var observaciones = string.IsNullOrWhiteSpace(request.Observaciones) ? null : request.Observaciones.Trim();
        if (!enRango)
        {
            observaciones = $"{MarcaAlerta} {observaciones}".Trim();
        }

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            _writeDb.CondicionesAlmacenamiento.Add(new CondicionAlmacenamiento
            {
                AlmacenId = almacen.AlmacenId,
                Temperatura = temperatura,
                Humedad = request.Humedad is { } h ? decimal.Round(h, 2) : null,
                FechaHora = fechaHora,
                OrigenSensor = sensor,
                Observaciones = observaciones
            });

            if (!enRango)
            {
                // Alarma automática: queda en la bitácora sin acuse hasta que el personal de Farmacia la atienda.
                _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                    "FAR",
                    "FAR",
                    TipoOperacionBitacora.AlertaCadenaFrio,
                    $"{almacen.Nombre}:{sensor ?? "SIN_SENSOR"}",
                    new
                    {
                        almacen = almacen.Nombre,
                        origenSensor = sensor,
                        temperatura,
                        rangoMinimo = RedFria.TemperaturaMinima,
                        rangoMaximo = RedFria.TemperaturaMaxima,
                        fechaHora = ContratoNormalizer.FormatearFechaHora(fechaHora),
                        registradoPor = request.PersonalUuid,
                        lotesEnRiesgo
                    }));
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        if (!enRango)
        {
            _logger.LogWarning(
                "Excursión térmica en {Almacen} ({Sensor}): {Temperatura} °C fuera de {Min}-{Max} °C. Lotes en riesgo: {Lotes}.",
                almacen.Nombre, sensor ?? "sin sensor", temperatura, RedFria.TemperaturaMinima, RedFria.TemperaturaMaxima, lotesEnRiesgo.Count);
        }

        return new LecturaFrioResponse(
            almacen.Nombre,
            sensor,
            temperatura,
            enRango ? EstadoLecturaFrio.EnRango : EstadoLecturaFrio.ExcursionTermica,
            !enRango,
            RedFria.TemperaturaMinima,
            RedFria.TemperaturaMaxima,
            ContratoNormalizer.FormatearFechaHora(fechaHora),
            lotesEnRiesgo);
    }

    /// <summary>
    /// Lotes de red fría con existencia en el almacén. Si el sensor coincide con la ubicación física, se acota a ese refrigerador.
    /// </summary>
    private async Task<IReadOnlyList<LoteEnRiesgoItem>> BuscarLotesEnRiesgoAsync(
        long almacenId,
        string? sensor,
        CancellationToken cancellationToken)
    {
        var lotes = await _writeDb.Existencias
            .Where(e => e.AlmacenId == almacenId
                        && e.CantidadExistente > 0
                        && e.Lote != null
                        && e.Lote.Medicamento != null
                        && e.Lote.Medicamento.RequiereRedFria)
            .Select(e => new LoteEnRiesgoItem(
                e.Lote!.Medicamento!.ClaveInstitucional,
                e.Lote.Medicamento.DenominacionGenerica,
                e.Lote.NumeroLote,
                e.UbicacionFisica,
                e.CantidadExistente))
            .ToListAsync(cancellationToken);

        if (sensor is null)
        {
            return lotes;
        }

        var delSensor = lotes
            .Where(l => l.UbicacionFisica != null && l.UbicacionFisica.Contains(sensor, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return delSensor.Count > 0 ? delSensor : lotes;
    }
}

public sealed record LecturaFrioItem(
    string Almacen,
    string? OrigenSensor,
    decimal? Temperatura,
    decimal? Humedad,
    string Estado,
    string FechaHora,
    string? Observaciones);

/// <summary>
/// Query interna (CDU-17): historial auditable de lecturas y alertas térmicas desde la réplica de lectura.
/// </summary>
public sealed record ConsultarLecturasFrioQuery(
    string? Almacen,
    DateTime? Desde,
    DateTime? Hasta,
    bool SoloAlertas) : IQuery<IReadOnlyList<LecturaFrioItem>>;

public sealed class ConsultarLecturasFrioValidator : AbstractValidator<ConsultarLecturasFrioQuery>
{
    public ConsultarLecturasFrioValidator()
    {
        RuleFor(x => x.Almacen).MaximumLength(100);
        RuleFor(x => x)
            .Must(x => x.Desde is null || x.Hasta is null || x.Desde <= x.Hasta)
            .WithMessage("desde debe ser anterior o igual a hasta.");
    }
}

public sealed class ConsultarLecturasFrioHandler
    : IRequestHandler<ConsultarLecturasFrioQuery, IReadOnlyList<LecturaFrioItem>>
{
    private const int MaximoLecturas = 500;

    private readonly IReadDbContext _readDb;

    public ConsultarLecturasFrioHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<LecturaFrioItem>> Handle(
        ConsultarLecturasFrioQuery request,
        CancellationToken cancellationToken)
    {
        // Las lecturas de temperatura ambiente (CDU-18) comparten tabla; aquí solo van las de red fría.
        var query = _readDb.CondicionesAlmacenamiento
            .Where(c => c.Temperatura != null
                        && (c.Observaciones == null || !c.Observaciones.Contains(NormaAmbiental.MarcaLectura)));

        if (!string.IsNullOrWhiteSpace(request.Almacen))
        {
            var nombre = request.Almacen.Trim().ToUpperInvariant();
            query = query.Where(c => c.Almacen != null && c.Almacen.Nombre.ToUpper() == nombre);
        }

        if (request.Desde is { } desde)
        {
            var desdeUtc = new DateTimeOffset(DateTime.SpecifyKind(desde, DateTimeKind.Local)).ToUniversalTime();
            query = query.Where(c => c.FechaHora >= desdeUtc);
        }

        if (request.Hasta is { } hasta)
        {
            var hastaUtc = new DateTimeOffset(DateTime.SpecifyKind(hasta, DateTimeKind.Local)).ToUniversalTime();
            query = query.Where(c => c.FechaHora <= hastaUtc);
        }

        if (request.SoloAlertas)
        {
            query = query.Where(c => c.Temperatura < RedFria.TemperaturaMinima || c.Temperatura > RedFria.TemperaturaMaxima);
        }

        var lecturas = await query
            .OrderByDescending(c => c.FechaHora)
            .Take(MaximoLecturas)
            .Select(c => new
            {
                Almacen = c.Almacen != null ? c.Almacen.Nombre : string.Empty,
                c.OrigenSensor,
                c.Temperatura,
                c.Humedad,
                c.FechaHora,
                c.Observaciones
            })
            .ToListAsync(cancellationToken);

        return lecturas
            .Select(l => new LecturaFrioItem(
                l.Almacen,
                l.OrigenSensor,
                l.Temperatura,
                l.Humedad,
                l.Temperatura is { } t
                    ? RedFria.EnRango(t) ? EstadoLecturaFrio.EnRango : EstadoLecturaFrio.ExcursionTermica
                    : EstadoLecturaFrio.SinTemperatura,
                ContratoNormalizer.FormatearFechaHora(l.FechaHora),
                l.Observaciones))
            .ToList();
    }
}
