using System.Globalization;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.Caducidades;

public sealed record SemaforoLoteItem(
    string ClaveMedicamento,
    string NombreGenerico,
    string NumeroLote,
    string FechaCaducidad,
    int DiasParaCaducar,
    string Color,
    string Almacen,
    string? UbicacionFisica,
    int CantidadExistente,
    int CantidadDisponible);

/// <summary>
/// Query interna (CDU-19): semáforo de caducidades del stock activo (réplica de lectura).
/// </summary>
public sealed record ConsultarSemaforoCaducidadesQuery(
    string? Color,
    string? ClaveMedicamento) : IQuery<IReadOnlyList<SemaforoLoteItem>>;

public sealed class ConsultarSemaforoCaducidadesValidator : AbstractValidator<ConsultarSemaforoCaducidadesQuery>
{
    public ConsultarSemaforoCaducidadesValidator()
    {
        RuleFor(x => x.Color)
            .Must(c => c is null || ColorSemaforo.Valores.Contains(c.Trim().ToUpperInvariant()))
            .WithMessage("color debe ser VERDE, AMARILLO, ROJO o CADUCADO.");
        RuleFor(x => x.ClaveMedicamento)
            .Must(c => string.IsNullOrWhiteSpace(c) || ContratoNormalizer.EsClaveValida(c))
            .WithMessage("claveMedicamento no tiene el formato institucional.");
    }
}

public sealed class ConsultarSemaforoCaducidadesHandler
    : IRequestHandler<ConsultarSemaforoCaducidadesQuery, IReadOnlyList<SemaforoLoteItem>>
{
    private readonly IReadDbContext _readDb;

    public ConsultarSemaforoCaducidadesHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<SemaforoLoteItem>> Handle(
        ConsultarSemaforoCaducidadesQuery request,
        CancellationToken cancellationToken)
    {
        var lotes = await SemaforoCaducidades.ClasificarAsync(
            _readDb.Existencias,
            string.IsNullOrWhiteSpace(request.ClaveMedicamento) ? null : ContratoNormalizer.NormalizarClave(request.ClaveMedicamento),
            cancellationToken);

        var color = request.Color?.Trim().ToUpperInvariant();
        return color is null ? lotes : lotes.Where(l => l.Color == color).ToList();
    }
}

public sealed record ReporteCaducidadesResponse(
    string Fecha,
    int LotesRojo,
    int LotesCaducados,
    bool EsRepetida);

/// <summary>
/// Command del proceso automático (CDU-19): genera el reporte diario de lotes en ROJO y CADUCADOS
/// para forzar rotación PEPS/FEFO y gestionar su canje con Almacén.
/// </summary>
public sealed record GenerarReporteCaducidadesCommand : ICommand<ReporteCaducidadesResponse>;

public sealed class GenerarReporteCaducidadesHandler
    : IRequestHandler<GenerarReporteCaducidadesCommand, ReporteCaducidadesResponse>
{
    private readonly IWriteDbContext _writeDb;

    public GenerarReporteCaducidadesHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<ReporteCaducidadesResponse> Handle(
        GenerarReporteCaducidadesCommand request,
        CancellationToken cancellationToken)
    {
        var fecha = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var referencia = $"CAD-{fecha}";

        var lotes = await SemaforoCaducidades.ClasificarAsync(_writeDb.Existencias, null, cancellationToken);
        var rojos = lotes.Where(l => l.Color == ColorSemaforo.Rojo).ToList();
        var caducados = lotes.Where(l => l.Color == ColorSemaforo.Caducado).ToList();

        // Un reporte por día.
        var yaGenerado = await _writeDb.BitacoraIntermodular
            .AnyAsync(b => b.TipoOperacion == TipoOperacionBitacora.ReporteCaducidades && b.ReferenciaId == referencia,
                cancellationToken);

        if (yaGenerado)
        {
            return new ReporteCaducidadesResponse(fecha, rojos.Count, caducados.Count, true);
        }

        _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
            "FAR",
            "ALM",
            TipoOperacionBitacora.ReporteCaducidades,
            referencia,
            new { fecha, lotesRojo = rojos, lotesCaducados = caducados },
            observaciones: rojos.Count + caducados.Count == 0
                ? "Sin lotes en rojo ni caducados."
                : "PENDIENTE: gestión de canje con Almacén."));

        await _writeDb.SaveChangesAsync(cancellationToken);
        return new ReporteCaducidadesResponse(fecha, rojos.Count, caducados.Count, false);
    }
}

internal static class SemaforoCaducidades
{
    public static async Task<IReadOnlyList<SemaforoLoteItem>> ClasificarAsync(
        IQueryable<Existencia> existencias,
        string? clave,
        CancellationToken cancellationToken)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);

        var query = existencias.Where(e => e.CantidadExistente > 0
                                           && e.Lote != null
                                           && e.Lote.Estado == EstadoLote.Activo
                                           && e.Lote.Medicamento != null);
        if (clave is not null)
        {
            query = query.Where(e => e.Lote!.Medicamento!.ClaveInstitucional == clave);
        }

        var filas = await query
            .OrderBy(e => e.Lote!.FechaCaducidad)
            .ThenBy(e => e.ExistenciaId)
            .Select(e => new
            {
                e.Lote!.Medicamento!.ClaveInstitucional,
                e.Lote.Medicamento.DenominacionGenerica,
                e.Lote.NumeroLote,
                e.Lote.FechaCaducidad,
                Almacen = e.Almacen != null ? e.Almacen.Nombre : string.Empty,
                e.UbicacionFisica,
                e.CantidadExistente,
                e.CantidadReservada
            })
            .ToListAsync(cancellationToken);

        return filas
            .Select(f => new SemaforoLoteItem(
                f.ClaveInstitucional,
                f.DenominacionGenerica,
                f.NumeroLote,
                f.FechaCaducidad.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                f.FechaCaducidad.DayNumber - hoy.DayNumber,
                ColorSemaforo.Clasificar(f.FechaCaducidad, hoy),
                f.Almacen,
                f.UbicacionFisica,
                f.CantidadExistente,
                Math.Max(0, f.CantidadExistente - f.CantidadReservada)))
            .ToList();
    }
}
