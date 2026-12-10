using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.BajasTecnicas;

/// <summary>
/// Command interno (CDU-20): baja técnica de un lote vencido, con pérdida de cadena de frío o daño físico.
/// </summary>
public sealed record RegistrarBajaTecnicaCommand(
    string ClaveMedicamento,
    string NumeroLote,
    string Motivo,
    int? Cantidad,
    string PersonalUuid,
    string? FolioReferencia,
    string? Observaciones) : ICommand<BajaTecnicaResponse>;

public sealed record BajaTecnicaResponse(
    string FolioBaja,
    string ClaveMedicamento,
    string NumeroLote,
    string Motivo,
    int CantidadBaja,
    string EstadoLote,
    string FolioRequerimiento,
    string Responsable,
    string FechaBaja,
    bool EsRepetida = false);

public sealed class RegistrarBajaTecnicaValidator : AbstractValidator<RegistrarBajaTecnicaCommand>
{
    public RegistrarBajaTecnicaValidator()
    {
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("claveMedicamento no tiene el formato institucional.");
        RuleFor(x => x.NumeroLote).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Motivo).NotEmpty()
            .Must(m => m is not null && MotivoBajaTecnica.Valores.Contains(m.Trim().ToUpperInvariant()))
            .WithMessage("motivo debe ser CADUCIDAD, PERDIDA_CADENA_FRIO o DANO_FISICO.");
        RuleFor(x => x.Cantidad).GreaterThan(0).When(x => x.Cantidad.HasValue);
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100)
            .WithMessage("personalUuid de quien autoriza la baja es obligatorio.");
        RuleFor(x => x.FolioReferencia).MaximumLength(50);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
    }
}

public sealed class RegistrarBajaTecnicaHandler : IRequestHandler<RegistrarBajaTecnicaCommand, BajaTecnicaResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IMemoryCache _cache;

    public RegistrarBajaTecnicaHandler(IWriteDbContext writeDb, IMemoryCache cache)
    {
        _writeDb = writeDb;
        _cache = cache;
    }

    public async Task<BajaTecnicaResponse> Handle(RegistrarBajaTecnicaCommand request, CancellationToken cancellationToken)
    {
        var motivo = request.Motivo.Trim().ToUpperInvariant();
        var marcaReferencia = string.IsNullOrWhiteSpace(request.FolioReferencia)
            ? null
            : ContratoNormalizer.ConstruirMarcaReferencia("FAR", request.FolioReferencia);

        if (marcaReferencia is not null)
        {
            var previa = await _writeDb.BitacoraIntermodular
                .FirstOrDefaultAsync(b => b.TipoOperacion == TipoOperacionBitacora.BajaTecnica
                                          && b.Observaciones != null && b.Observaciones.Contains(marcaReferencia), cancellationToken);
            if (previa is not null)
            {
                return BajaTecnicaSerializer.Leer(previa.Detalle) with { EsRepetida = true };
            }
        }

        var (medicamento, lote) = await LoteLookupHelper.ObtenerAsync(
            _writeDb, request.ClaveMedicamento, request.NumeroLote, cancellationToken);
        var hoy = DateOnly.FromDateTime(DateTime.Today);

        if (motivo == MotivoBajaTecnica.Caducidad && lote.FechaCaducidad >= hoy)
        {
            throw new BusinessRuleException(
                "LOTE_NO_CADUCADO",
                $"El lote '{lote.NumeroLote}' caduca el {lote.FechaCaducidad:yyyy-MM-dd}; aún no procede la baja por caducidad.");
        }

        if (motivo == MotivoBajaTecnica.PerdidaCadenaFrio && !medicamento.RequiereRedFria)
        {
            throw new BusinessRuleException(
                "MEDICAMENTO_SIN_RED_FRIA",
                $"El medicamento '{medicamento.ClaveInstitucional}' no requiere red fría; no procede la baja por pérdida de frío.");
        }

        var existencias = await _writeDb.Existencias
            .Include(e => e.Almacen)
            .Where(e => e.LoteId == lote.LoteId && e.CantidadExistente > 0)
            .OrderBy(e => e.ExistenciaId)
            .ToListAsync(cancellationToken);

        var disponible = existencias.Sum(e => e.CantidadDisponible);
        var reservada = existencias.Sum(e => e.CantidadReservada);
        var cantidad = request.Cantidad ?? disponible;

        if (cantidad <= 0)
        {
            throw new BusinessRuleException(
                reservada > 0 ? "EXISTENCIA_RESERVADA" : "LOTE_SIN_EXISTENCIA",
                reservada > 0
                    ? $"Las {reservada} piezas del lote '{lote.NumeroLote}' están reservadas; libere las reservas antes de la baja."
                    : $"El lote '{lote.NumeroLote}' no tiene existencias para dar de baja.");
        }

        if (cantidad > disponible)
        {
            throw new BusinessRuleException(
                "CANTIDAD_EXCEDE_DISPONIBLE",
                $"Se solicitaron {cantidad} piezas y el lote '{lote.NumeroLote}' tiene {disponible} libres ({reservada} reservadas).");
        }

        var ahora = DateTimeOffset.UtcNow;
        var folioBaja = ContratoNormalizer.GenerarFolio("BAJ");
        var folioRequerimiento = ContratoNormalizer.GenerarFolio("REQ");
        var responsable = request.PersonalUuid.Trim();
        var almacenesAfectados = new List<object>();
        BajaTecnicaResponse respuesta = null!;

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var restante = cantidad;
            foreach (var existencia in existencias)
            {
                if (restante <= 0)
                {
                    break;
                }

                var descontar = Math.Min(existencia.CantidadDisponible, restante);
                if (descontar <= 0)
                {
                    continue;
                }

                existencia.CantidadExistente -= descontar;
                existencia.FechaActualizacion = ahora;
                restante -= descontar;
                almacenesAfectados.Add(new { almacen = existencia.Almacen?.Nombre, existencia.UbicacionFisica, cantidad = descontar });

                _writeDb.MovimientosInventario.Add(new MovimientoInventario
                {
                    LoteId = lote.LoteId,
                    AlmacenId = existencia.AlmacenId,
                    TipoMovimiento = TipoMovimientoInventario.Ajuste,
                    Cantidad = descontar,
                    Motivo = $"Baja técnica: {motivo}",
                    Referencia = folioBaja,
                    Observaciones = $"Autoriza:{responsable}",
                    FechaMovimiento = ahora
                });
            }

            if (existencias.Sum(e => e.CantidadExistente) == 0)
            {
                lote.Estado = EstadoLote.Retirado;
            }

            respuesta = new BajaTecnicaResponse(
                folioBaja,
                medicamento.ClaveInstitucional,
                lote.NumeroLote,
                motivo,
                cantidad,
                lote.Estado,
                folioRequerimiento,
                responsable,
                ContratoNormalizer.FormatearFechaHora(ahora));

            // Acta de baja técnica / merma.
            _writeDb.BitacoraIntermodular.Add(new BitacoraIntermodular
            {
                ModuloOrigen = "FAR",
                ModuloDestino = "FAR",
                TipoOperacion = TipoOperacionBitacora.BajaTecnica,
                ReferenciaId = folioBaja,
                Detalle = BajaTecnicaSerializer.Escribir(respuesta),
                Fecha = ahora,
                Acuse = true,
                FechaAcuse = ahora,
                Observaciones = ContratoNormalizer.ConstruirMarcaFolio(folioBaja) + marcaReferencia
                                + (string.IsNullOrWhiteSpace(request.Observaciones) ? string.Empty : $" {request.Observaciones.Trim()}")
            });

            // Requerimiento de reposición para la bitácora de lo que hay que pedir a Almacén.
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR",
                "ALM",
                TipoOperacionBitacora.RequerimientoReposicion,
                folioRequerimiento,
                new
                {
                    folioRequerimiento,
                    folioBaja,
                    claveMedicamento = medicamento.ClaveInstitucional,
                    cantidad,
                    prioridad = motivo == MotivoBajaTecnica.PerdidaCadenaFrio ? "URGENTE" : "NORMAL",
                    motivo = $"Reposición por baja técnica ({motivo})",
                    almacenes = almacenesAfectados
                },
                observaciones: ContratoNormalizer.ConstruirMarcaFolio(folioRequerimiento) + " PENDIENTE: solicitud de reposición a Almacén."));

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        _cache.Remove($"existencias:{medicamento.ClaveInstitucional}");
        return respuesta;
    }
}

/// <summary>
/// Query interna (CDU-20): consulta el acta de una baja técnica por folio FAR-BAJ-*.
/// </summary>
public sealed record ConsultarBajaTecnicaQuery(string FolioBaja) : IQuery<BajaTecnicaResponse>;

public sealed class ConsultarBajaTecnicaValidator : AbstractValidator<ConsultarBajaTecnicaQuery>
{
    public ConsultarBajaTecnicaValidator()
    {
        RuleFor(x => x.FolioBaja).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConsultarBajaTecnicaHandler : IRequestHandler<ConsultarBajaTecnicaQuery, BajaTecnicaResponse>
{
    private readonly IReadDbContext _readDb;

    public ConsultarBajaTecnicaHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<BajaTecnicaResponse> Handle(ConsultarBajaTecnicaQuery request, CancellationToken cancellationToken)
    {
        var folio = request.FolioBaja.Trim();
        var registro = await _readDb.BitacoraIntermodular
            .FirstOrDefaultAsync(b => b.TipoOperacion == TipoOperacionBitacora.BajaTecnica && b.ReferenciaId == folio, cancellationToken)
            ?? throw new NotFoundException("BAJA_NO_ENCONTRADA", $"No existe una baja técnica con folio '{folio}'.");

        return BajaTecnicaSerializer.Leer(registro.Detalle);
    }
}

internal static class BajaTecnicaSerializer
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static string Escribir(BajaTecnicaResponse acta) => JsonSerializer.Serialize(acta with { EsRepetida = false }, JsonOpts);

    public static BajaTecnicaResponse Leer(string? detalle) =>
        (string.IsNullOrWhiteSpace(detalle) ? null : JsonSerializer.Deserialize<BajaTecnicaResponse>(detalle, JsonOpts))
        ?? throw new BusinessRuleException("BAJA_ILEGIBLE", "El acta de la baja técnica no tiene un detalle válido.", 500);
}
