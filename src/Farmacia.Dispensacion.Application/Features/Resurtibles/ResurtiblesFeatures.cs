using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.Resurtibles;

public sealed record PartidaResurtibleEstadoDto(
    string ClaveMedicamento,
    string DenominacionGenerica,
    int CantidadPorEntrega,
    int CantidadDispensadaAcumulada,
    int CantidadPendiente);

public sealed record ConsultarResurtibleResponse(
    string FolioReceta,
    string PacienteUuid,
    string Estado,
    bool EsResurtible,
    int EntregasAutorizadas,
    int EntregasRealizadas,
    int EntregasRestantes,
    bool Agotada,
    string FechaVigencia,
    IReadOnlyList<PartidaResurtibleEstadoDto> Partidas,
    string? FechaSiguienteResurtido = null);

/// <summary>
/// Query de seguimiento de receta resurtible hasta completar sus entregas autorizadas (CDU-03) en Réplica Read-Only.
/// </summary>
public sealed record ConsultarResurtibleQuery(string FolioReceta) : IQuery<ConsultarResurtibleResponse>;

public sealed class ConsultarResurtibleValidator : AbstractValidator<ConsultarResurtibleQuery>
{
    public ConsultarResurtibleValidator()
    {
        RuleFor(x => x.FolioReceta).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConsultarResurtibleHandler : IRequestHandler<ConsultarResurtibleQuery, ConsultarResurtibleResponse>
{
    private readonly IReadDbContext _readDb;

    public ConsultarResurtibleHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<ConsultarResurtibleResponse> Handle(
        ConsultarResurtibleQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioReceta.Trim();
        var receta = await _readDb.Recetas
            .Include(r => r.Detalles)
            .FirstOrDefaultAsync(r => r.Folio == folio, cancellationToken);

        if (receta is null)
        {
            throw new NotFoundException("RECETA_NO_ENCONTRADA", $"No existe una receta con folio '{folio}'.");
        }

        if (!receta.EsResurtible)
        {
            throw new BusinessRuleException("NO_ES_RESURTIBLE", $"La receta '{folio}' es ordinaria, no resurtible.");
        }

        var medIds = receta.Detalles.Select(d => d.MedicamentoId).Distinct().ToList();
        var meds = await _readDb.Medicamentos
            .Where(m => medIds.Contains(m.MedicamentoId))
            .ToDictionaryAsync(m => m.MedicamentoId, cancellationToken);

        var partidas = receta.Detalles
            .Select(d =>
            {
                meds.TryGetValue(d.MedicamentoId, out var med);
                return new PartidaResurtibleEstadoDto(
                    ClaveMedicamento: med?.ClaveInstitucional ?? string.Empty,
                    DenominacionGenerica: med?.DenominacionGenerica ?? string.Empty,
                    CantidadPorEntrega: d.CantidadPrescrita,
                    CantidadDispensadaAcumulada: d.CantidadDispensada,
                    CantidadPendiente: Math.Max(0, (d.CantidadPrescrita * receta.MaximoResurtidos) - d.CantidadDispensada));
            })
            .ToList();

        var restantes = Math.Max(0, receta.MaximoResurtidos - receta.NumeroResurtidos);

        return new ConsultarResurtibleResponse(
            FolioReceta: receta.Folio,
            PacienteUuid: receta.PacienteReferencia,
            Estado: receta.Estado,
            EsResurtible: receta.EsResurtible,
            EntregasAutorizadas: receta.MaximoResurtidos,
            EntregasRealizadas: receta.NumeroResurtidos,
            EntregasRestantes: restantes,
            Agotada: restantes == 0,
            FechaVigencia: receta.FechaVigencia.ToString("yyyy-MM-dd"),
            Partidas: partidas,
            FechaSiguienteResurtido: receta.FechaSiguienteResurtido?.ToString("yyyy-MM-dd"));
    }
}

/// <summary>
/// Command para registrar el siguiente surtimiento periódico de una receta resurtible hasta que se agote (CDU-03).
/// </summary>
public sealed record RegistrarEntregaResurtibleCommand(
    string FolioReceta,
    string? AuxiliarPersonalUuid = null,
    string? FolioReferenciaEntrega = null) : ICommand<RegistrarEntregaResurtibleResponse>;

public sealed record RegistrarEntregaResurtibleResponse(
    string FolioReceta,
    string Estado,
    int EntregaNumero,
    int EntregasAutorizadas,
    int EntregasRestantes,
    bool Agotada,
    IReadOnlyList<string> FoliosVales,
    string FechaEntrega,
    bool EsRepetida,
    string? FechaSiguienteResurtido = null);

public sealed class RegistrarEntregaResurtibleValidator : AbstractValidator<RegistrarEntregaResurtibleCommand>
{
    public RegistrarEntregaResurtibleValidator()
    {
        RuleFor(x => x.FolioReceta).NotEmpty().MaximumLength(80);
    }
}

public sealed class RegistrarEntregaResurtibleHandler
    : IRequestHandler<RegistrarEntregaResurtibleCommand, RegistrarEntregaResurtibleResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;
    private readonly IMemoryCache _cache;

    public RegistrarEntregaResurtibleHandler(
        IWriteDbContext writeDb,
        IAlmacenClient almacenClient,
        IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
        _cache = cache;
    }

    public async Task<RegistrarEntregaResurtibleResponse> Handle(
        RegistrarEntregaResurtibleCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioReceta.Trim();
        var receta = await _writeDb.Recetas
            .Include(r => r.Detalles)
            .Include(r => r.Dispensaciones)
            .FirstOrDefaultAsync(r => r.Folio == folio, cancellationToken);

        if (receta is null)
        {
            throw new NotFoundException("RECETA_NO_ENCONTRADA", $"No existe una receta con folio '{folio}'.");
        }

        if (!receta.EsResurtible)
        {
            throw new BusinessRuleException("NO_ES_RESURTIBLE", $"La receta '{folio}' no es de tipo resurtible.");
        }

        if (!string.IsNullOrWhiteSpace(request.FolioReferenciaEntrega))
        {
            var marca = $"[RESURT:{request.FolioReferenciaEntrega.Trim()}]";
            var previa = receta.Dispensaciones.FirstOrDefault(d => d.Observaciones?.Contains(marca, StringComparison.Ordinal) == true);
            if (previa is not null)
            {
                var restPrev = Math.Max(0, receta.MaximoResurtidos - receta.NumeroResurtidos);
                return new RegistrarEntregaResurtibleResponse(
                    FolioReceta: receta.Folio,
                    Estado: receta.Estado,
                    EntregaNumero: receta.NumeroResurtidos,
                    EntregasAutorizadas: receta.MaximoResurtidos,
                    EntregasRestantes: restPrev,
                    Agotada: restPrev == 0,
                    FoliosVales: [],
                    FechaEntrega: ContratoNormalizer.FormatearFechaHora(previa.FechaEntrega ?? previa.FechaRegistro),
                    EsRepetida: true,
                    FechaSiguienteResurtido: receta.FechaSiguienteResurtido?.ToString("yyyy-MM-dd"));
            }
        }

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        if (receta.FechaVigencia < hoy)
        {
            receta.Estado = EstadoReceta.Vencida;
            await _writeDb.SaveChangesAsync(cancellationToken);
            throw new BusinessRuleException("RECETA_VENCIDA", $"La receta resurtible '{folio}' expiró el {receta.FechaVigencia:yyyy-MM-dd}.");
        }

        var fechaProgramada = receta.FechaSiguienteResurtido
            ?? DateOnly.FromDateTime(receta.FechaPrescripcion.LocalDateTime).AddDays(receta.IntervaloResurtidoDias);
        if (hoy < fechaProgramada)
        {
            throw new BusinessRuleException(
                "RESURTIDO_ANTICIPADO",
                $"La siguiente entrega de '{folio}' está programada para {fechaProgramada:yyyy-MM-dd}.");
        }

        if (receta.NumeroResurtidos >= receta.MaximoResurtidos)
        {
            throw new BusinessRuleException(
                "RESURTIBLE_AGOTADA",
                $"La receta resurtible '{folio}' ya completó las {receta.MaximoResurtidos} entregas autorizadas.");
        }

        var medIds = receta.Detalles.Select(d => d.MedicamentoId).Distinct().ToList();
        var meds = await _writeDb.Medicamentos
            .Where(m => medIds.Contains(m.MedicamentoId))
            .ToDictionaryAsync(m => m.MedicamentoId, cancellationToken);

        var ahora = DateTimeOffset.UtcNow;
        var foliosVales = new List<string>();
        var desabasto = new List<(string Clave, int Faltante)>();

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var numeroEntrega = receta.NumeroResurtidos + 1;
            var tag = string.IsNullOrWhiteSpace(request.FolioReferenciaEntrega)
                ? $"Entrega resurtible #{numeroEntrega}"
                : $"[RESURT:{request.FolioReferenciaEntrega.Trim()}] Entrega resurtible #{numeroEntrega}";

            var dispensacion = new DispensacionRegistro
            {
                RecetaId = receta.RecetaId,
                Estado = EstadoDispensacion.Entregada,
                AuxiliarReferencia = request.AuxiliarPersonalUuid?.Trim(),
                FechaAlistamiento = ahora,
                FechaEntrega = ahora,
                Observaciones = tag,
                FechaRegistro = ahora
            };

            _writeDb.Dispensaciones.Add(dispensacion);
            await _writeDb.SaveChangesAsync(ct);

            foreach (var detalle in receta.Detalles)
            {
                var peps = await InventarioPepsHelper.AsignarAsync(
                    _writeDb,
                    detalle.MedicamentoId,
                    detalle.CantidadPrescrita,
                    soloReservar: false,
                    tipoMovimiento: TipoMovimientoInventario.Salida,
                    referenciaFolio: $"{receta.Folio}-R{numeroEntrega}",
                    motivoMovimiento: $"Resurtido #{numeroEntrega} (CDU-03)",
                    usuarioReferencia: request.AuxiliarPersonalUuid,
                    ahora: ahora,
                    cancellationToken: ct);

                foreach (var item in peps.Asignaciones)
                {
                    detalle.CantidadDispensada += item.CantidadAsignada;
                    _writeDb.DetallesDispensacion.Add(new DetalleDispensacion
                    {
                        DispensacionId = dispensacion.DispensacionId,
                        DetalleRecetaId = detalle.DetalleRecetaId,
                        LoteId = item.Existencia.LoteId,
                        AlmacenId = item.Existencia.AlmacenId,
                        Cantidad = item.CantidadAsignada,
                        FechaRegistro = ahora
                    });
                }

                if (peps.CantidadFaltante > 0 && meds.TryGetValue(detalle.MedicamentoId, out var med))
                {
                    var folioVale = ContratoNormalizer.GenerarFolio("VAL");
                    _writeDb.Vales.Add(new Vale
                    {
                        Folio = folioVale,
                        CodigoBarras = folioVale.Replace("-", string.Empty, StringComparison.Ordinal),
                        DetalleRecetaId = detalle.DetalleRecetaId,
                        CantidadPendiente = peps.CantidadFaltante,
                        FechaEmision = ahora,
                        FechaVigencia = hoy.AddDays(15),
                        Estado = EstadoVale.Pendiente,
                        Observaciones = $"Desabasto en resurtido #{numeroEntrega} de {receta.Folio}."
                    });

                    foliosVales.Add(folioVale);
                    desabasto.Add((med.ClaveInstitucional, peps.CantidadFaltante));
                }
            }

            receta.NumeroResurtidos = numeroEntrega;
            receta.FechaSiguienteResurtido = numeroEntrega < receta.MaximoResurtidos
                ? hoy.AddDays(receta.IntervaloResurtidoDias)
                : null;

            if (foliosVales.Count > 0)
            {
                dispensacion.Estado = EstadoDispensacion.ParcialConVale;
                receta.Estado = EstadoReceta.ParcialConVale;
            }
            else if (receta.NumeroResurtidos >= receta.MaximoResurtidos)
            {
                receta.Estado = EstadoReceta.Entregada;
            }
            else
            {
                receta.Estado = EstadoReceta.ListaParaRecoger;
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        foreach (var med in meds.Values)
        {
            _cache.Remove($"existencias:{med.ClaveInstitucional}");
        }

        foreach (var (clave, faltante) in desabasto)
        {
            await _almacenClient.SolicitarResurtidoAsync(
                clave,
                Math.Max(faltante * 2, 50),
                receta.Folio,
                PrioridadUrgente.Normal,
                cancellationToken);
        }

        var restantes = Math.Max(0, receta.MaximoResurtidos - receta.NumeroResurtidos);
        return new RegistrarEntregaResurtibleResponse(
            FolioReceta: receta.Folio,
            Estado: receta.Estado,
            EntregaNumero: receta.NumeroResurtidos,
            EntregasAutorizadas: receta.MaximoResurtidos,
            EntregasRestantes: restantes,
            Agotada: restantes == 0,
            FoliosVales: foliosVales,
            FechaEntrega: ContratoNormalizer.FormatearFechaHora(ahora),
            EsRepetida: false,
            FechaSiguienteResurtido: receta.FechaSiguienteResurtido?.ToString("yyyy-MM-dd"));
    }
}
