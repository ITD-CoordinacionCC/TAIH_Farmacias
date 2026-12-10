using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Controlados;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.CondicionesAmbientales;

public sealed record CustodiaResponse(
    string Almacen,
    string Responsable,
    string Cargo,
    bool Activa,
    string FechaInicio,
    string? FechaFin,
    string? ResponsableAnterior,
    bool EsRepetida = false);

/// <summary>
/// Command interno (CDU-18): asigna al custodio de la bóveda de un almacén y cierra la custodia anterior.
/// </summary>
public sealed record AsignarCustodiaCommand(
    string Almacen,
    string PersonalUuid,
    string Cargo,
    string? Observaciones) : ICommand<CustodiaResponse>;

public sealed class AsignarCustodiaValidator : AbstractValidator<AsignarCustodiaCommand>
{
    public AsignarCustodiaValidator()
    {
        RuleFor(x => x.Almacen).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Cargo).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
    }
}

public sealed class AsignarCustodiaHandler : IRequestHandler<AsignarCustodiaCommand, CustodiaResponse>
{
    private readonly IWriteDbContext _writeDb;

    public AsignarCustodiaHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<CustodiaResponse> Handle(AsignarCustodiaCommand request, CancellationToken cancellationToken)
    {
        var almacen = await AlmacenLookup.ObtenerAsync(_writeDb, request.Almacen, cancellationToken);
        var responsable = request.PersonalUuid.Trim();
        var cargo = request.Cargo.Trim();

        var activas = await _writeDb.Custodias
            .Where(c => c.AlmacenId == almacen.AlmacenId && c.Activa)
            .ToListAsync(cancellationToken);

        var vigente = activas.FirstOrDefault(c => c.ResponsableReferencia == responsable);
        if (vigente is not null && activas.Count == 1)
        {
            return new CustodiaResponse(
                almacen.Nombre, responsable, vigente.Cargo, true,
                ContratoNormalizer.FormatearFechaHora(vigente.FechaInicio), null, null, true);
        }

        var ahora = DateTimeOffset.UtcNow;
        var anterior = activas.FirstOrDefault()?.ResponsableReferencia;
        var nueva = new Custodia
        {
            ResponsableReferencia = responsable,
            Cargo = cargo,
            AlmacenId = almacen.AlmacenId,
            FechaInicio = ahora,
            Activa = true,
            Observaciones = string.IsNullOrWhiteSpace(request.Observaciones) ? null : request.Observaciones.Trim()
        };

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var custodia in activas)
            {
                custodia.Activa = false;
                custodia.FechaFin = ahora;
            }

            _writeDb.Custodias.Add(nueva);

            // Evento de auditoría de resguardo para Seguridad Informática: pendiente hasta que exista SEG-1.
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR",
                "SEG",
                TipoOperacionBitacora.AuditoriaResguardo,
                $"CUSTODIA:{almacen.Nombre}",
                new { evento = "CAMBIO_CUSTODIO_BOVEDA", almacen = almacen.Nombre, responsable, cargo, responsableAnterior = anterior },
                observaciones: "PENDIENTE: SEG-1 (propuesta de FAR) sin endpoint publicado."));

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        return new CustodiaResponse(
            almacen.Nombre, responsable, cargo, true, ContratoNormalizer.FormatearFechaHora(ahora), null, anterior);
    }
}

/// <summary>
/// Query interna (CDU-18): historial de custodios de bóveda de un almacén, del más reciente al más antiguo.
/// </summary>
public sealed record ConsultarCustodiasQuery(string Almacen) : IQuery<IReadOnlyList<CustodiaResponse>>;

public sealed class ConsultarCustodiasValidator : AbstractValidator<ConsultarCustodiasQuery>
{
    public ConsultarCustodiasValidator()
    {
        RuleFor(x => x.Almacen).NotEmpty().MaximumLength(100);
    }
}

public sealed class ConsultarCustodiasHandler : IRequestHandler<ConsultarCustodiasQuery, IReadOnlyList<CustodiaResponse>>
{
    private readonly IReadDbContext _readDb;

    public ConsultarCustodiasHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<CustodiaResponse>> Handle(ConsultarCustodiasQuery request, CancellationToken cancellationToken)
    {
        var nombre = request.Almacen.Trim().ToUpperInvariant();
        var almacen = await _readDb.Almacenes.FirstOrDefaultAsync(a => a.Nombre.ToUpper() == nombre, cancellationToken)
                      ?? throw new NotFoundException("ALMACEN_NO_ENCONTRADO", $"No existe el almacén '{request.Almacen.Trim()}'.");

        var custodias = await _readDb.Custodias
            .Where(c => c.AlmacenId == almacen.AlmacenId)
            .OrderByDescending(c => c.FechaInicio)
            .ThenByDescending(c => c.CustodiaId)
            .ToListAsync(cancellationToken);

        return custodias
            .Select(c => new CustodiaResponse(
                almacen.Nombre,
                c.ResponsableReferencia,
                c.Cargo,
                c.Activa,
                ContratoNormalizer.FormatearFechaHora(c.FechaInicio),
                c.FechaFin is { } fin ? ContratoNormalizer.FormatearFechaHora(fin) : null,
                null))
            .ToList();
    }
}

public sealed record ResguardoResponse(
    string FolioResguardo,
    string ClaveMedicamento,
    string NumeroLote,
    string Almacen,
    string? UbicacionAnterior,
    string UbicacionFisica,
    string TipoResguardo,
    string? Custodio,
    string Responsable,
    string FechaAsignacion);

/// <summary>
/// Command interno (CDU-18): asignación segura de un lote en anaquel, bóveda o refrigerador.
/// </summary>
public sealed record AsignarResguardoCommand(
    string ClaveMedicamento,
    string NumeroLote,
    string Almacen,
    string UbicacionFisica,
    string TipoResguardo,
    string PersonalUuid,
    string? Observaciones) : ICommand<ResguardoResponse>;

public sealed class AsignarResguardoValidator : AbstractValidator<AsignarResguardoCommand>
{
    public AsignarResguardoValidator()
    {
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("claveMedicamento no tiene el formato institucional.");
        RuleFor(x => x.NumeroLote).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Almacen).NotEmpty().MaximumLength(100);
        RuleFor(x => x.UbicacionFisica).NotEmpty().MaximumLength(100);
        RuleFor(x => x.TipoResguardo).NotEmpty()
            .Must(t => t is not null && TipoResguardo.Valores.Contains(t.Trim().ToUpperInvariant()))
            .WithMessage("tipoResguardo debe ser ANAQUEL, BOVEDA o REFRIGERADOR.");
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
    }
}

public sealed class AsignarResguardoHandler : IRequestHandler<AsignarResguardoCommand, ResguardoResponse>
{
    private readonly IWriteDbContext _writeDb;

    public AsignarResguardoHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<ResguardoResponse> Handle(AsignarResguardoCommand request, CancellationToken cancellationToken)
    {
        var tipo = request.TipoResguardo.Trim().ToUpperInvariant();
        var (medicamento, lote) = await LoteLookupHelper.ObtenerAsync(
            _writeDb, request.ClaveMedicamento, request.NumeroLote, cancellationToken);
        var almacen = await AlmacenLookup.ObtenerAsync(_writeDb, request.Almacen, cancellationToken);

        var existencia = await _writeDb.Existencias
            .FirstOrDefaultAsync(e => e.LoteId == lote.LoteId && e.AlmacenId == almacen.AlmacenId, cancellationToken)
            ?? throw new NotFoundException(
                "EXISTENCIA_NO_ENCONTRADA",
                $"El lote '{lote.NumeroLote}' no tiene existencias en '{almacen.Nombre}'.");

        var esControlado = !string.IsNullOrWhiteSpace(medicamento.FraccionControlada);
        if (esControlado && tipo != TipoResguardo.Boveda)
        {
            throw new BusinessRuleException(
                "CONTROLADO_REQUIERE_BOVEDA",
                $"'{medicamento.DenominacionGenerica}' es controlado y solo se puede resguardar en BOVEDA.");
        }

        if (medicamento.RequiereRedFria && tipo != TipoResguardo.Refrigerador)
        {
            throw new BusinessRuleException(
                "RED_FRIA_REQUIERE_REFRIGERADOR",
                $"'{medicamento.DenominacionGenerica}' requiere red fría y solo se puede resguardar en REFRIGERADOR.");
        }

        string? custodio = null;
        if (tipo == TipoResguardo.Boveda)
        {
            custodio = await _writeDb.Custodias
                .Where(c => c.AlmacenId == almacen.AlmacenId && c.Activa)
                .Select(c => c.ResponsableReferencia)
                .FirstOrDefaultAsync(cancellationToken);

            if (custodio is null)
            {
                throw new BusinessRuleException(
                    "SIN_CUSTODIA_ACTIVA",
                    $"La bóveda de '{almacen.Nombre}' no tiene custodio activo; asigne uno antes del resguardo.");
            }
        }

        var ahora = DateTimeOffset.UtcNow;
        var folio = ContratoNormalizer.GenerarFolio("RSG");
        var ubicacionAnterior = existencia.UbicacionFisica;
        var ubicacion = request.UbicacionFisica.Trim();
        var responsable = request.PersonalUuid.Trim();

        var respuesta = new ResguardoResponse(
            folio,
            medicamento.ClaveInstitucional,
            lote.NumeroLote,
            almacen.Nombre,
            ubicacionAnterior,
            ubicacion,
            tipo,
            custodio,
            responsable,
            ContratoNormalizer.FormatearFechaHora(ahora));

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            existencia.UbicacionFisica = ubicacion;
            existencia.FechaActualizacion = ahora;

            // Evento de auditoría de resguardo para Seguridad Informática: pendiente hasta que exista SEG-1.
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR",
                "SEG",
                TipoOperacionBitacora.AuditoriaResguardo,
                folio,
                new { evento = "ASIGNACION_RESGUARDO", resguardo = respuesta, observaciones = request.Observaciones },
                observaciones: $"{ContratoNormalizer.ConstruirMarcaFolio(folio)} PENDIENTE: SEG-1 (propuesta de FAR) sin endpoint publicado."));

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        return respuesta;
    }
}
