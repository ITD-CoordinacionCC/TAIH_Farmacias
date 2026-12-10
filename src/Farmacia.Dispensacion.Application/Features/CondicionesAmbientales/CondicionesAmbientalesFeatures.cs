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

namespace Farmacia.Dispensacion.Application.Features.CondicionesAmbientales;

/// <summary>
/// Command interno (CDU-18): lectura periódica de humedad relativa y temperatura ambiente controlada de un almacén.
/// </summary>
public sealed record RegistrarLecturaAmbientalCommand(
    string Almacen,
    string? OrigenSensor,
    decimal Temperatura,
    decimal Humedad,
    decimal? Iluminacion,
    DateTime? FechaHora,
    string? PersonalUuid,
    string? Observaciones) : ICommand<LecturaAmbientalResponse>;

public sealed record LecturaAmbientalResponse(
    string Almacen,
    string? OrigenSensor,
    decimal? Temperatura,
    decimal? Humedad,
    decimal? Iluminacion,
    string Estado,
    IReadOnlyList<string> Alertas,
    string FechaHora);

public sealed class RegistrarLecturaAmbientalValidator : AbstractValidator<RegistrarLecturaAmbientalCommand>
{
    public RegistrarLecturaAmbientalValidator()
    {
        RuleFor(x => x.Almacen).NotEmpty().MaximumLength(100);
        RuleFor(x => x.OrigenSensor).MaximumLength(100);
        RuleFor(x => x.Temperatura).InclusiveBetween(-80m, 80m);
        RuleFor(x => x.Humedad).InclusiveBetween(0m, 100m);
        RuleFor(x => x.Iluminacion).GreaterThanOrEqualTo(0m).When(x => x.Iluminacion.HasValue);
        RuleFor(x => x.FechaHora)
            .Must(f => f is null || f.Value <= DateTime.Now.AddMinutes(5))
            .WithMessage("fechaHora no puede estar en el futuro.");
        RuleFor(x => x.PersonalUuid).MaximumLength(100);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
    }
}

public sealed class RegistrarLecturaAmbientalHandler
    : IRequestHandler<RegistrarLecturaAmbientalCommand, LecturaAmbientalResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly ILogger<RegistrarLecturaAmbientalHandler> _logger;

    public RegistrarLecturaAmbientalHandler(IWriteDbContext writeDb, ILogger<RegistrarLecturaAmbientalHandler> logger)
    {
        _writeDb = writeDb;
        _logger = logger;
    }

    public async Task<LecturaAmbientalResponse> Handle(RegistrarLecturaAmbientalCommand request, CancellationToken cancellationToken)
    {
        var almacen = await AlmacenLookup.ObtenerAsync(_writeDb, request.Almacen, cancellationToken);
        var sensor = string.IsNullOrWhiteSpace(request.OrigenSensor) ? null : request.OrigenSensor.Trim();
        var temperatura = decimal.Round(request.Temperatura, 2);
        var humedad = decimal.Round(request.Humedad, 2);
        var iluminacion = request.Iluminacion is { } i ? decimal.Round(i, 2) : (decimal?)null;
        var fechaHora = request.FechaHora is { } f
            ? new DateTimeOffset(DateTime.SpecifyKind(f, DateTimeKind.Local)).ToUniversalTime()
            : DateTimeOffset.UtcNow;

        var alertas = NormaAmbiental.Evaluar(temperatura, humedad);
        var observaciones = NormaAmbiental.MarcaLectura
                            + string.Concat(alertas.Select(a => $"[ALERTA:{a}]"))
                            + (string.IsNullOrWhiteSpace(request.Observaciones) ? string.Empty : $" {request.Observaciones.Trim()}");

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            _writeDb.CondicionesAlmacenamiento.Add(new CondicionAlmacenamiento
            {
                AlmacenId = almacen.AlmacenId,
                Temperatura = temperatura,
                Humedad = humedad,
                Iluminacion = iluminacion,
                FechaHora = fechaHora,
                OrigenSensor = sensor,
                Observaciones = observaciones
            });

            if (alertas.Count > 0)
            {
                // Alerta por desviación fuera de norma: queda sin acuse hasta que el personal la atienda.
                _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                    "FAR",
                    "FAR",
                    TipoOperacionBitacora.AlertaCondicionesAmbientales,
                    $"{almacen.Nombre}:{sensor ?? "SIN_SENSOR"}",
                    new
                    {
                        almacen = almacen.Nombre,
                        origenSensor = sensor,
                        temperatura,
                        humedad,
                        alertas,
                        norma = new
                        {
                            NormaAmbiental.TemperaturaMinima,
                            NormaAmbiental.TemperaturaMaxima,
                            NormaAmbiental.HumedadMinima,
                            NormaAmbiental.HumedadMaxima
                        },
                        fechaHora = ContratoNormalizer.FormatearFechaHora(fechaHora),
                        registradoPor = request.PersonalUuid
                    }));
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        if (alertas.Count > 0)
        {
            _logger.LogWarning(
                "Condiciones ambientales fuera de norma en {Almacen} ({Sensor}): {Temperatura} °C, {Humedad} % HR ({Alertas}).",
                almacen.Nombre, sensor ?? "sin sensor", temperatura, humedad, string.Join(", ", alertas));
        }

        return new LecturaAmbientalResponse(
            almacen.Nombre,
            sensor,
            temperatura,
            humedad,
            iluminacion,
            alertas.Count == 0 ? EstadoCondicionAmbiental.Conforme : EstadoCondicionAmbiental.Desviacion,
            alertas,
            ContratoNormalizer.FormatearFechaHora(fechaHora));
    }
}

/// <summary>
/// Query interna (CDU-18): historial de lecturas ambientales y sus desviaciones (réplica de lectura).
/// </summary>
public sealed record ConsultarLecturasAmbientalesQuery(
    string? Almacen,
    DateTime? Desde,
    DateTime? Hasta,
    bool SoloAlertas) : IQuery<IReadOnlyList<LecturaAmbientalResponse>>;

public sealed class ConsultarLecturasAmbientalesValidator : AbstractValidator<ConsultarLecturasAmbientalesQuery>
{
    public ConsultarLecturasAmbientalesValidator()
    {
        RuleFor(x => x.Almacen).MaximumLength(100);
        RuleFor(x => x)
            .Must(x => x.Desde is null || x.Hasta is null || x.Desde <= x.Hasta)
            .WithMessage("desde debe ser anterior o igual a hasta.");
    }
}

public sealed class ConsultarLecturasAmbientalesHandler
    : IRequestHandler<ConsultarLecturasAmbientalesQuery, IReadOnlyList<LecturaAmbientalResponse>>
{
    private const int MaximoLecturas = 500;

    private readonly IReadDbContext _readDb;

    public ConsultarLecturasAmbientalesHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<LecturaAmbientalResponse>> Handle(
        ConsultarLecturasAmbientalesQuery request,
        CancellationToken cancellationToken)
    {
        var query = _readDb.CondicionesAlmacenamiento
            .Where(c => c.Observaciones != null && c.Observaciones.Contains(NormaAmbiental.MarcaLectura));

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
            query = query.Where(c => c.Observaciones!.Contains("[ALERTA:"));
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
                c.Iluminacion,
                c.FechaHora
            })
            .ToListAsync(cancellationToken);

        return lecturas
            .Select(l =>
            {
                var alertas = NormaAmbiental.Evaluar(l.Temperatura, l.Humedad);
                return new LecturaAmbientalResponse(
                    l.Almacen,
                    l.OrigenSensor,
                    l.Temperatura,
                    l.Humedad,
                    l.Iluminacion,
                    alertas.Count == 0 ? EstadoCondicionAmbiental.Conforme : EstadoCondicionAmbiental.Desviacion,
                    alertas,
                    ContratoNormalizer.FormatearFechaHora(l.FechaHora));
            })
            .ToList();
    }
}

/// <summary>
/// Command interno (CDU-18): verifica y documenta la protección lumínica de un lote de medicamento fotosensible.
/// </summary>
public sealed record VerificarFotoproteccionCommand(
    string ClaveMedicamento,
    string NumeroLote,
    string Almacen,
    string? UbicacionFisica,
    bool ProteccionLuminica,
    decimal? IluminacionLux,
    string PersonalUuid,
    string? Observaciones) : ICommand<FotoproteccionResponse>;

public sealed record FotoproteccionResponse(
    string FolioVerificacion,
    string ClaveMedicamento,
    string NumeroLote,
    string Almacen,
    string? UbicacionFisica,
    string Resultado,
    decimal? IluminacionLux,
    string Responsable,
    string FechaVerificacion);

public sealed class VerificarFotoproteccionValidator : AbstractValidator<VerificarFotoproteccionCommand>
{
    public VerificarFotoproteccionValidator()
    {
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("claveMedicamento no tiene el formato institucional.");
        RuleFor(x => x.NumeroLote).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Almacen).NotEmpty().MaximumLength(100);
        RuleFor(x => x.UbicacionFisica).MaximumLength(100);
        RuleFor(x => x.IluminacionLux).GreaterThanOrEqualTo(0m).When(x => x.IluminacionLux.HasValue);
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100)
            .WithMessage("personalUuid de quien verifica es obligatorio.");
        RuleFor(x => x.Observaciones).MaximumLength(2000);
    }
}

public sealed class VerificarFotoproteccionHandler : IRequestHandler<VerificarFotoproteccionCommand, FotoproteccionResponse>
{
    private readonly IWriteDbContext _writeDb;

    public VerificarFotoproteccionHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<FotoproteccionResponse> Handle(VerificarFotoproteccionCommand request, CancellationToken cancellationToken)
    {
        var (medicamento, lote) = await LoteLookupHelper.ObtenerAsync(
            _writeDb, request.ClaveMedicamento, request.NumeroLote, cancellationToken);
        var almacen = await AlmacenLookup.ObtenerAsync(_writeDb, request.Almacen, cancellationToken);

        var ubicacion = string.IsNullOrWhiteSpace(request.UbicacionFisica)
            ? await _writeDb.Existencias
                .Where(e => e.LoteId == lote.LoteId && e.AlmacenId == almacen.AlmacenId)
                .Select(e => e.UbicacionFisica)
                .FirstOrDefaultAsync(cancellationToken)
            : request.UbicacionFisica.Trim();

        var ahora = DateTimeOffset.UtcNow;
        var folio = ContratoNormalizer.GenerarFolio("FOT");
        var resultado = request.ProteccionLuminica ? EstadoCondicionAmbiental.Conforme : EstadoCondicionAmbiental.NoConforme;
        var lux = request.IluminacionLux is { } l ? decimal.Round(l, 2) : (decimal?)null;
        var responsable = request.PersonalUuid.Trim();

        var respuesta = new FotoproteccionResponse(
            folio,
            medicamento.ClaveInstitucional,
            lote.NumeroLote,
            almacen.Nombre,
            ubicacion,
            resultado,
            lux,
            responsable,
            ContratoNormalizer.FormatearFechaHora(ahora));

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            // La verificación queda documentada; si no es conforme, queda sin acuse hasta su corrección.
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR",
                "FAR",
                TipoOperacionBitacora.VerificacionFotoproteccion,
                folio,
                new { verificacion = respuesta, proteccionLuminica = request.ProteccionLuminica, observaciones = request.Observaciones },
                observaciones: ContratoNormalizer.ConstruirMarcaFolio(folio),
                acuse: request.ProteccionLuminica));

            if (lux is not null)
            {
                _writeDb.CondicionesAlmacenamiento.Add(new CondicionAlmacenamiento
                {
                    AlmacenId = almacen.AlmacenId,
                    Iluminacion = lux,
                    FechaHora = ahora,
                    OrigenSensor = ubicacion,
                    Observaciones = $"{NormaAmbiental.MarcaLectura}[FOTOPROTECCION:{folio}]"
                });
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        return respuesta;
    }
}

internal static class AlmacenLookup
{
    public static async Task<Almacen> ObtenerAsync(IWriteDbContext writeDb, string nombre, CancellationToken cancellationToken)
    {
        var nombreNormalizado = nombre.Trim().ToUpperInvariant();
        return await writeDb.Almacenes
                   .FirstOrDefaultAsync(a => a.Activo && a.Nombre.ToUpper() == nombreNormalizado, cancellationToken)
               ?? throw new NotFoundException("ALMACEN_NO_ENCONTRADO", $"No existe un almacén activo llamado '{nombre.Trim()}'.");
    }
}
