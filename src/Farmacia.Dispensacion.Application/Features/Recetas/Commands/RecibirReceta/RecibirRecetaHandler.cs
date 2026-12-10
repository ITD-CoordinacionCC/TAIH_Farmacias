using System.Globalization;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.Recetas.Commands.RecibirReceta;

public sealed class RecibirRecetaHandler : IRequestHandler<RecibirRecetaCommand, RecibirRecetaResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;
    private readonly IMemoryCache _cache;

    public RecibirRecetaHandler(
        IWriteDbContext writeDb,
        IAlmacenClient almacenClient,
        IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
        _cache = cache;
    }

    public async Task<RecibirRecetaResponse> Handle(
        RecibirRecetaCommand request,
        CancellationToken cancellationToken)
    {
        var moduloCodigo = request.ModuloOrigen.Trim().ToUpperInvariant();
        var marcaReferencia = $"[REF:{moduloCodigo}:{request.FolioReferencia.Trim()}]";

        // Idempotencia (Sección 7 CONTRATO-HOSPITAL.md): mismo moduloOrigen + folioReferencia no se duplica.
        var recetaExistente = await _writeDb.Recetas
            .Include(r => r.Detalles)
            .ThenInclude(d => d.Vales)
            .FirstOrDefaultAsync(
                r => r.Observaciones != null && r.Observaciones.StartsWith(marcaReferencia),
                cancellationToken);

        if (recetaExistente is not null)
        {
            var valesExistentes = recetaExistente.Detalles
                .SelectMany(d => d.Vales)
                .Select(v => v.Folio)
                .ToList();

            return new RecibirRecetaResponse(
                FolioReceta: recetaExistente.Folio,
                Estado: recetaExistente.Estado,
                FoliosVales: valesExistentes,
                ObservacionesClinicas: [],
                MotivoRechazo: recetaExistente.Estado == EstadoReceta.Rechazada ? recetaExistente.Observaciones : null,
                EsRepetida: true);
        }

        // Validar claves de medicamentos en catálogo activo usando BD Primaria
        var claves = request.Partidas.Select(p => p.ClaveMedicamento).Distinct().ToList();
        var medicamentos = await _writeDb.Medicamentos
            .Where(m => claves.Contains(m.ClaveInstitucional) && m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);

        foreach (var clave in claves)
        {
            if (!medicamentos.ContainsKey(clave))
            {
                throw new NotFoundException(
                    "MEDICAMENTO_NO_ENCONTRADO",
                    $"La clave institucional '{clave}' no existe o está inactiva en el catálogo de Farmacia.");
            }
        }

        // Validar vigencia de receta (máximo 72h para recetas ordinarias)
        var ahora = DateTimeOffset.UtcNow;
        var fechaPrescripcion = new DateTimeOffset(DateTime.SpecifyKind(request.FechaEmision, DateTimeKind.Local));
        var vigenciaDias = request.TipoReceta == "RESURTIBLE" ? 90 : 3;
        var fechaVigencia = DateOnly.FromDateTime(request.FechaEmision.AddDays(vigenciaDias));

        if (request.TipoReceta == "ORDINARIA" && fechaPrescripcion.AddHours(72) < ahora)
        {
            var folioRechazada = GenerarFolio("REC");
            var recetaVencida = new Receta
            {
                Folio = folioRechazada,
                PacienteReferencia = request.PacienteUuid,
                MedicoCedula = request.CedulaMedico.Trim(),
                FechaPrescripcion = fechaPrescripcion.ToUniversalTime(),
                FechaVigencia = fechaVigencia,
                Origen = OrigenReceta.MapearDesdeCodigoModulo(moduloCodigo),
                Estado = EstadoReceta.Rechazada,
                EsResurtible = false,
                NumeroResurtidos = 0,
                MaximoResurtidos = 0,
                Observaciones = $"{marcaReferencia} Receta ordinaria vencida (>72h).",
                FechaRegistro = ahora
            };

            _writeDb.Recetas.Add(recetaVencida);
            await _writeDb.SaveChangesAsync(cancellationToken);

            return new RecibirRecetaResponse(
                FolioReceta: folioRechazada,
                Estado: EstadoReceta.Rechazada,
                FoliosVales: [],
                ObservacionesClinicas: [],
                MotivoRechazo: "La receta ordinaria superó las 72 horas de vigencia.",
                EsRepetida: false);
        }

        var folioReceta = GenerarFolio("REC");
        var esResurtible = request.TipoReceta == "RESURTIBLE";
        var maxResurtidos = esResurtible ? (request.EntregasAutorizadas ?? 3) : 0;
        var hoy = DateOnly.FromDateTime(DateTime.Today);

        var foliosVales = new List<string>();
        var solicitudesDesabasto = new List<(string Clave, int Faltante)>();
        var estadoFinalReceta = EstadoReceta.ListaParaRecoger;
        var observacionesClinicas = new List<string>();

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var receta = new Receta
            {
                Folio = folioReceta,
                PacienteReferencia = request.PacienteUuid,
                MedicoCedula = request.CedulaMedico.Trim(),
                FechaPrescripcion = fechaPrescripcion.ToUniversalTime(),
                FechaVigencia = fechaVigencia,
                Origen = OrigenReceta.MapearDesdeCodigoModulo(moduloCodigo),
                Estado = EstadoReceta.EnValidacion,
                EsResurtible = esResurtible,
                NumeroResurtidos = esResurtible ? 1 : 0,
                MaximoResurtidos = maxResurtidos,
                Observaciones = $"{marcaReferencia} MedicoRef:{request.MedicoPersonalUuid}",
                FechaRegistro = ahora
            };

            _writeDb.Recetas.Add(receta);
            await _writeDb.SaveChangesAsync(ct);

            var dispensacion = new DispensacionRegistro
            {
                RecetaId = receta.RecetaId,
                Estado = EstadoDispensacion.EnProceso,
                FechaAlistamiento = ahora,
                Observaciones = "Alistamiento automatizado PEPS (CDU-04)",
                FechaRegistro = ahora
            };

            _writeDb.Dispensaciones.Add(dispensacion);
            await _writeDb.SaveChangesAsync(ct);

            foreach (var partida in request.Partidas)
            {
                var med = medicamentos[partida.ClaveMedicamento];
                var detalleReceta = new DetalleReceta
                {
                    RecetaId = receta.RecetaId,
                    MedicamentoId = med.MedicamentoId,
                    Dosis = partida.Dosis.Trim(),
                    ViaAdministracion = partida.ViaAdministracion.Trim().ToUpperInvariant(),
                    Frecuencia = partida.FrecuenciaHoras.HasValue ? $"Cada {partida.FrecuenciaHoras} h" : null,
                    DuracionDias = partida.DuracionDias,
                    CantidadPrescrita = partida.CantidadSolicitada,
                    CantidadDispensada = 0
                };

                _writeDb.DetallesReceta.Add(detalleReceta);
                await _writeDb.SaveChangesAsync(ct);

                // Asignación PEPS/FEFO leyendo directamente desde IWriteDbContext (BD Primaria)
                var existenciasCandidatas = await _writeDb.Existencias
                    .Include(e => e.Lote)
                    .Where(e => e.Lote != null
                                && e.Lote.MedicamentoId == med.MedicamentoId
                                && e.Lote.Estado == EstadoLote.Activo
                                && e.Lote.FechaCaducidad >= hoy
                                && (e.CantidadExistente - e.CantidadReservada) > 0)
                    .OrderBy(e => e.Lote!.FechaCaducidad)
                    .ThenBy(e => e.ExistenciaId)
                    .ToListAsync(ct);

                var restantePorAsignar = partida.CantidadSolicitada;
                foreach (var existencia in existenciasCandidatas)
                {
                    if (restantePorAsignar <= 0) break;

                    var libre = existencia.CantidadDisponible;
                    if (libre <= 0) continue;

                    var asignar = Math.Min(libre, restantePorAsignar);
                    existencia.CantidadReservada += asignar;
                    existencia.FechaActualizacion = ahora;

                    detalleReceta.CantidadDispensada += asignar;
                    restantePorAsignar -= asignar;

                    _writeDb.DetallesDispensacion.Add(new DetalleDispensacion
                    {
                        DispensacionId = dispensacion.DispensacionId,
                        DetalleRecetaId = detalleReceta.DetalleRecetaId,
                        LoteId = existencia.LoteId,
                        AlmacenId = existencia.AlmacenId,
                        Cantidad = asignar,
                        FechaRegistro = ahora
                    });
                }

                // Si hubo faltante de stock, emitir vale por desabasto (CDU-05)
                if (restantePorAsignar > 0)
                {
                    estadoFinalReceta = EstadoReceta.ParcialConVale;
                    var folioVale = GenerarFolio("VAL");
                    var vale = new Vale
                    {
                        Folio = folioVale,
                        CodigoBarras = folioVale.Replace("-", string.Empty, StringComparison.Ordinal),
                        DetalleRecetaId = detalleReceta.DetalleRecetaId,
                        CantidadPendiente = restantePorAsignar,
                        FechaEmision = ahora,
                        FechaVigencia = DateOnly.FromDateTime(DateTime.Today.AddDays(15)),
                        Estado = EstadoVale.Pendiente,
                        Observaciones = $"Desabasto de clave {med.ClaveInstitucional} en alistamiento de {folioReceta}."
                    };

                    _writeDb.Vales.Add(vale);
                    foliosVales.Add(folioVale);
                    solicitudesDesabasto.Add((med.ClaveInstitucional, restantePorAsignar));
                }
            }

            receta.Estado = estadoFinalReceta;
            dispensacion.Estado = estadoFinalReceta == EstadoReceta.ParcialConVale
                ? EstadoDispensacion.ParcialConVale
                : EstadoDispensacion.ListaParaRecoger;

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        // Invalidar caché L1 de existencias modificadas
        foreach (var clave in claves)
        {
            _cache.Remove($"existencias:{clave}");
        }

        // Si hubo desabasto, notificar solicitud de resurtido a Almacén sin bloquear el CDU si Almacén no responde
        foreach (var (clave, faltante) in solicitudesDesabasto)
        {
            var resurtido = await _almacenClient.SolicitarResurtidoAsync(
                clave,
                Math.Max(faltante * 2, 50),
                folioReceta,
                PrioridadUrgente.Normal,
                cancellationToken);

            if (!resurtido.ModuloDisponible)
            {
                observacionesClinicas.Add($"Solicitud de resurtido para {clave} quedó en estado PENDIENTE.");
            }
        }

        return new RecibirRecetaResponse(
            FolioReceta: folioReceta,
            Estado: estadoFinalReceta,
            FoliosVales: foliosVales,
            ObservacionesClinicas: observacionesClinicas,
            MotivoRechazo: null,
            EsRepetida: false);
    }

    private static string GenerarFolio(string subprefijo)
    {
        var fecha = DateTime.Now.ToString("yyMMdd", CultureInfo.InvariantCulture);
        var sufijo = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        return $"FAR-{subprefijo}-{fecha}-{sufijo}";
    }
}
