using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.Urgencias;

public sealed record PartidaSolicitudUrgenteItem(
    string ClaveMedicamento,
    int CantidadSolicitada);

/// <summary>
/// Command para suministro inmediato de urgencia / Carro de Paro (FAR-5 / CDU-07).
/// </summary>
public sealed record CrearSolicitudUrgenteCommand(
    string ModuloOrigen,
    string FolioReferencia,
    string? PacienteUuid,
    string? PersonalUuid,
    string? UbicacionDestino,
    string? Prioridad,
    string? Motivo,
    IReadOnlyList<PartidaSolicitudUrgenteItem> Partidas,
    string? PrecintoId = null,
    DateTimeOffset? FechaAperturaPrecinto = null) : ICommand<CrearSolicitudUrgenteResponse>;

public sealed record CrearSolicitudUrgenteResponse(
    string FolioDespacho,
    string Estado,
    IReadOnlyList<string> ObservacionesClinicas,
    bool EsRepetida);

public sealed class CrearSolicitudUrgenteValidator : AbstractValidator<CrearSolicitudUrgenteCommand>
{
    public CrearSolicitudUrgenteValidator()
    {
        RuleFor(x => x.ModuloOrigen)
            .NotEmpty()
            .Must(ContratoNormalizer.EsModuloValido)
            .WithMessage("El moduloOrigen no es un código de módulo válido.");

        RuleFor(x => x.FolioReferencia).NotEmpty().MaximumLength(50);
        RuleFor(x => x.PrecintoId).MaximumLength(80);

        RuleFor(x => x.Partidas)
            .NotEmpty().WithMessage("La solicitud urgente debe incluir al menos un medicamento.");

        RuleForEach(x => x.Partidas).ChildRules(p =>
        {
            p.RuleFor(x => x.ClaveMedicamento)
                .NotEmpty()
                .Must(ContratoNormalizer.EsClaveValida)
                .WithMessage("Cada claveMedicamento debe tener entre 12 y 14 dígitos.");
            p.RuleFor(x => x.CantidadSolicitada).GreaterThan(0);
        });
    }
}

public sealed class CrearSolicitudUrgenteHandler
    : IRequestHandler<CrearSolicitudUrgenteCommand, CrearSolicitudUrgenteResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;
    private readonly IMemoryCache _cache;

    public CrearSolicitudUrgenteHandler(
        IWriteDbContext writeDb,
        IAlmacenClient almacenClient,
        IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
        _cache = cache;
    }

    public async Task<CrearSolicitudUrgenteResponse> Handle(
        CrearSolicitudUrgenteCommand request,
        CancellationToken cancellationToken)
    {
        var modulo = ContratoNormalizer.NormalizarModulo(request.ModuloOrigen);
        var referenciaExterna = $"{modulo}:{request.FolioReferencia.Trim()}";

        var existentes = await _writeDb.SolicitudesUrgentes
            .Where(s => s.ReferenciaUrgencia == referenciaExterna)
            .ToListAsync(cancellationToken);

        if (existentes.Count > 0)
        {
            var folioPrevio = ContratoNormalizer.ExtraerFolioDeObservaciones(existentes[0].Observaciones)
                              ?? $"FAR-URG-{existentes[0].SolicitudUrgenteId:D6}";
            var estadoPrevioApi = ExtraerEstadoApi(existentes[0].Observaciones) ?? "DESPACHADO";

            return new CrearSolicitudUrgenteResponse(folioPrevio, estadoPrevioApi, [], true);
        }

        var partidasNorm = request.Partidas
            .Select(p => p with { ClaveMedicamento = ContratoNormalizer.NormalizarClave(p.ClaveMedicamento) })
            .ToList();

        var claves = partidasNorm.Select(p => p.ClaveMedicamento).Distinct().ToList();
        var meds = await _writeDb.Medicamentos
            .Where(m => claves.Contains(m.ClaveInstitucional) && m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);

        foreach (var clave in claves)
        {
            if (!meds.ContainsKey(clave))
            {
                throw new NotFoundException(
                    "MEDICAMENTO_NO_ENCONTRADO",
                    $"La clave institucional '{clave}' no existe o está inactiva.");
            }
        }

        var ahora = DateTimeOffset.UtcNow;
        var folioDespacho = ContratoNormalizer.GenerarFolio("URG");
        var prioridadDb = MapearPrioridadDb(request.Prioridad);
        var faltantes = new List<(string Clave, int Cantidad)>();
        var totalSolicitado = 0;
        var totalSurtido = 0;

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var partida in partidasNorm)
            {
                var med = meds[partida.ClaveMedicamento];
                totalSolicitado += partida.CantidadSolicitada;

                var peps = await InventarioPepsHelper.AsignarAsync(
                    _writeDb,
                    med.MedicamentoId,
                    partida.CantidadSolicitada,
                    soloReservar: false,
                    tipoMovimiento: TipoMovimientoInventario.Salida,
                    referenciaFolio: folioDespacho,
                    motivoMovimiento: $"Despacho urgente ({modulo}) destino {request.UbicacionDestino ?? "CHOQUE"}",
                    usuarioReferencia: request.PersonalUuid,
                    ahora: ahora,
                    subalmacenPreferido: InventarioPepsHelper.ConstruirSubalmacenPorModulo(modulo),
                    cancellationToken: ct);

                var entregadoPartida = peps.Asignaciones.Sum(a => a.CantidadAsignada);
                totalSurtido += entregadoPartida;

                if (peps.CantidadFaltante > 0)
                {
                    faltantes.Add((med.ClaveInstitucional, peps.CantidadFaltante));
                }

                var estadoPartidaDb = peps.CantidadFaltante == 0
                    ? EstadoSolicitudUrgente.Despachada
                    : entregadoPartida > 0
                        ? EstadoSolicitudUrgente.EnProceso
                        : EstadoSolicitudUrgente.Solicitada;

                _writeDb.SolicitudesUrgentes.Add(new SolicitudUrgente
                {
                    ReferenciaUrgencia = referenciaExterna,
                    MedicamentoId = med.MedicamentoId,
                    CantidadSolicitada = partida.CantidadSolicitada,
                    Prioridad = prioridadDb,
                    Estado = estadoPartidaDb,
                    SolicitanteReferencia = request.PersonalUuid?.Trim() ?? request.PacienteUuid?.Trim(),
                    FechaSolicitud = ahora,
                    FechaAtencion = entregadoPartida > 0 ? ahora : null,
                    Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folioDespacho)}[DEST:{request.UbicacionDestino ?? "SALA_CHOQUE"}]",
                    PrecintoId = request.PrecintoId?.Trim(),
                    FechaAperturaPrecinto = string.IsNullOrWhiteSpace(request.PrecintoId)
                        ? null
                        : request.FechaAperturaPrecinto?.ToUniversalTime() ?? ahora,
                    EstadoConciliacion = "PENDIENTE"
                });
            }

            _writeDb.BitacoraIntermodular.Add(EnviosIntermodularesHelper.Crear(
                modulo, folioDespacho, "DESPACHO_URGENTE",
                new { folioDespacho, moduloDestino = modulo, request.FolioReferencia, destino = request.UbicacionDestino,
                    partidas = partidasNorm.Select(p => new { p.ClaveMedicamento, p.CantidadSolicitada }) }));

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        foreach (var clave in claves)
        {
            _cache.Remove($"existencias:{clave}");
        }

        var estadoApi = totalSurtido == totalSolicitado
            ? "DESPACHADO"
            : totalSurtido > 0
                ? "PARCIAL"
                : "PENDIENTE";

        // Actualizar marca [EST_API:...] para futuras consultas idempotentes o GET FAR-7
        var creadas = await _writeDb.SolicitudesUrgentes
            .Where(s => s.ReferenciaUrgencia == referenciaExterna)
            .ToListAsync(cancellationToken);
        foreach (var item in creadas)
        {
            item.Observaciones = $"{item.Observaciones}[EST_API:{estadoApi}]";
        }
        await _writeDb.SaveChangesAsync(cancellationToken);

        if (totalSurtido > 0)
        {
            await EnviosIntermodularesHelper.MarcarEnTransitoAsync(_writeDb, folioDespacho, request.PersonalUuid, cancellationToken);
            await _writeDb.SaveChangesAsync(cancellationToken);
        }

        var observaciones = new List<string>();
        foreach (var (clave, cant) in faltantes)
        {
            var res = await _almacenClient.SolicitarResurtidoAsync(
                clave,
                Math.Max(cant * 3, 30),
                folioDespacho,
                PrioridadUrgente.Stat,
                cancellationToken);

            observaciones.Add(res.ModuloDisponible
                ? $"Faltante urgente de {clave} ({cant} pzas): requisición STAT enviada a Almacén."
                : $"Faltante urgente de {clave} ({cant} pzas): Almacén pendiente de enlace.");
        }

        return new CrearSolicitudUrgenteResponse(folioDespacho, estadoApi, observaciones, false);
    }

    private static string MapearPrioridadDb(string? prioridad) =>
        prioridad?.Trim().ToUpperInvariant() switch
        {
            "URGENTE" or "STAT" => PrioridadUrgente.Stat,
            "ALTA" => PrioridadUrgente.Alta,
            _ => PrioridadUrgente.Normal
        };

    private static string? ExtraerEstadoApi(string? observaciones)
    {
        if (string.IsNullOrWhiteSpace(observaciones)) return null;
        const string prefijo = "[EST_API:";
        var inicio = observaciones.IndexOf(prefijo, StringComparison.Ordinal);
        if (inicio < 0) return null;
        var fin = observaciones.IndexOf(']', inicio + prefijo.Length);
        return fin > inicio ? observaciones.Substring(inicio + prefijo.Length, fin - inicio - prefijo.Length) : null;
    }
}

public sealed record ConciliarUrgenciaCommand(
    string FolioDespacho,
    string Usuario,
    string? Observaciones = null,
    string? PrecintoId = null,
    DateTimeOffset? FechaAperturaPrecinto = null)
    : ICommand<ConciliarUrgenciaResponse>;

public sealed record ConciliarUrgenciaResponse(string FolioDespacho, string EstadoConciliacion, string FechaConciliacion);

public sealed class ConciliarUrgenciaValidator : AbstractValidator<ConciliarUrgenciaCommand>
{
    public ConciliarUrgenciaValidator()
    {
        RuleFor(x => x.FolioDespacho).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Usuario).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PrecintoId).MaximumLength(80);
        RuleFor(x => x.FechaAperturaPrecinto).LessThanOrEqualTo(DateTimeOffset.UtcNow.AddMinutes(1));
        RuleFor(x => x.Observaciones).MaximumLength(500);
    }
}

public sealed class ConciliarUrgenciaHandler : IRequestHandler<ConciliarUrgenciaCommand, ConciliarUrgenciaResponse>
{
    private readonly IWriteDbContext _db;

    public ConciliarUrgenciaHandler(IWriteDbContext db) => _db = db;

    public async Task<ConciliarUrgenciaResponse> Handle(ConciliarUrgenciaCommand request, CancellationToken cancellationToken)
    {
        var marca = ContratoNormalizer.ConstruirMarcaFolio(request.FolioDespacho.Trim());
        var filas = await _db.SolicitudesUrgentes
            .Where(x => x.Observaciones != null && x.Observaciones.Contains(marca))
            .ToListAsync(cancellationToken);

        if (filas.Count == 0)
            throw new NotFoundException("URGENCIA_NO_ENCONTRADA", $"No existe el despacho urgente '{request.FolioDespacho}'.");

        if (filas.All(x => x.EstadoConciliacion == "CONCILIADA"))
            return new ConciliarUrgenciaResponse(request.FolioDespacho, "CONCILIADA", ContratoNormalizer.FormatearFechaHora(filas[0].FechaConciliacion ?? filas[0].FechaSolicitud));

        var ahora = DateTimeOffset.UtcNow;
        if (filas.Any(x => string.IsNullOrWhiteSpace(x.PrecintoId))
            && (string.IsNullOrWhiteSpace(request.PrecintoId) || request.FechaAperturaPrecinto is null))
            throw new BusinessRuleException("PRECINTO_PENDIENTE", "Registra el identificador y la fecha/hora reales de apertura del precinto antes de cerrar la conciliación.", 400);
        foreach (var fila in filas)
        {
            if (string.IsNullOrWhiteSpace(fila.PrecintoId))
            {
                fila.PrecintoId = request.PrecintoId!.Trim();
                fila.FechaAperturaPrecinto = request.FechaAperturaPrecinto!.Value.ToUniversalTime();
            }
            fila.EstadoConciliacion = "CONCILIADA";
            fila.FechaConciliacion = ahora;
            fila.ConciliadoPor = request.Usuario.Trim();
            if (!string.IsNullOrWhiteSpace(request.Observaciones))
                fila.Observaciones = $"{fila.Observaciones} [CONCILIACION:{request.Observaciones.Trim()}]";
        }

        await _db.SaveChangesAsync(cancellationToken);
        return new ConciliarUrgenciaResponse(request.FolioDespacho, "CONCILIADA", ContratoNormalizer.FormatearFechaHora(ahora));
    }
}
