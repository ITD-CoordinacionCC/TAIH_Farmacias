using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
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
    private readonly ITrabajoSocialClient _trabajoSocialClient;
    private readonly IMemoryCache _cache;

    public RecibirRecetaHandler(
        IWriteDbContext writeDb,
        IAlmacenClient almacenClient,
        ITrabajoSocialClient trabajoSocialClient,
        IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
        _trabajoSocialClient = trabajoSocialClient;
        _cache = cache;
    }

    public async Task<RecibirRecetaResponse> Handle(
        RecibirRecetaCommand request,
        CancellationToken cancellationToken)
    {
        var moduloCodigo = ContratoNormalizer.NormalizarModulo(request.ModuloOrigen);
        var marcaReferencia = ContratoNormalizer.ConstruirMarcaReferencia(moduloCodigo, request.FolioReferencia);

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

        // La receta no se procesa ni reserva inventario si Trabajo Social no confirma vigencia.
        var derechoExterno = await _trabajoSocialClient.ValidarDerechosAsync(
            request.CedulaTrabajoSocial,
            request.NssCurp,
            request.PacienteUuid,
            cancellationToken);
        var resultadoDerecho = !derechoExterno.ModuloDisponible
            ? ResultadoDerecho.Pendiente
            : derechoExterno.Vigente
                ? ResultadoDerecho.Autorizado
                : ResultadoDerecho.Rechazado;
        var motivoDerecho = !derechoExterno.ModuloDisponible
            ? derechoExterno.Observaciones ?? "No fue posible confirmar la vigencia con Trabajo Social."
            : !derechoExterno.Vigente
                ? derechoExterno.Observaciones ?? "El paciente no tiene vigencia de derechos activa."
                : null;

        _writeDb.ValidacionesDerecho.Add(new ValidacionDerecho
        {
            PacienteReferencia = request.PacienteUuid,
            NssCurp = string.IsNullOrWhiteSpace(request.NssCurp) ? "NO_PROPORCIONADO" : request.NssCurp.Trim(),
            CedulaTrabajoSocial = string.IsNullOrWhiteSpace(request.CedulaTrabajoSocial) ? null : request.CedulaTrabajoSocial.Trim(),
            DerechoVigente = derechoExterno.Vigente,
            Resultado = resultadoDerecho,
            Observaciones = motivoDerecho ?? derechoExterno.Observaciones,
            FechaValidacion = DateTimeOffset.UtcNow,
            UsuarioReferencia = request.UsuarioReferencia?.Trim()
        });
        await _writeDb.SaveChangesAsync(cancellationToken);

        if (motivoDerecho is not null)
        {
            var folioRechazada = ContratoNormalizer.GenerarFolio("REC");
            var fechaRechazo = new DateTimeOffset(DateTime.SpecifyKind(request.FechaEmision, DateTimeKind.Local));
            _writeDb.Recetas.Add(new Receta
            {
                Folio = folioRechazada,
                PacienteReferencia = request.PacienteUuid,
                MedicoCedula = request.CedulaMedico?.Trim() ?? "PENDIENTE_TS",
                FechaPrescripcion = fechaRechazo.ToUniversalTime(),
                FechaVigencia = DateOnly.FromDateTime(request.FechaEmision.AddDays(3)),
                Origen = OrigenReceta.MapearDesdeCodigoModulo(moduloCodigo),
                Estado = EstadoReceta.Rechazada,
                EsResurtible = false,
                Observaciones = $"{marcaReferencia} {motivoDerecho}",
                FechaRegistro = DateTimeOffset.UtcNow
            });
            await _writeDb.SaveChangesAsync(cancellationToken);
            return new RecibirRecetaResponse(folioRechazada, EstadoReceta.Rechazada, [], [], motivoDerecho, false);
        }

        // Normalizar claves institucionales para soportar formato con puntos (ej. 010.000.1042.00) o sin puntos
        var partidasNormalizadas = request.Partidas
            .Select(p => p with { ClaveMedicamento = ContratoNormalizer.NormalizarClave(p.ClaveMedicamento) })
            .ToList();

        var claves = partidasNormalizadas.Select(p => p.ClaveMedicamento).Distinct().ToList();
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

        var tipoReceta = request.TipoReceta.Trim().ToUpperInvariant();
        if (tipoReceta == "RESURTIBLE" && request.IntervaloResurtidoDias is < 1 or > 180)
        {
            throw new BusinessRuleException("INTERVALO_RESURTIDO_INVALIDO", "El intervalo de resurtido debe estar entre 1 y 180 días.", 400);
        }
        var personal = await _trabajoSocialClient.ObtenerPersonalPorUuidAsync(
            request.MedicoPersonalUuid!.Trim(), cancellationToken);
        if (!personal.ModuloDisponible || string.IsNullOrWhiteSpace(personal.CedulaProfesional))
            throw new BusinessRuleException("MEDICO_NO_VALIDADO", "Trabajo Social no pudo confirmar la cédula profesional del médico; la receta no se procesa.", 503);
        var cedulaMedicoEfectiva = personal.CedulaProfesional.Trim();
        if (!personal.Simulado && !string.IsNullOrWhiteSpace(request.CedulaMedico)
            && !string.Equals(request.CedulaMedico.Trim(), cedulaMedicoEfectiva, StringComparison.Ordinal))
            throw new BusinessRuleException("CEDULA_MEDICO_NO_COINCIDE", "La cédula recibida no coincide con el registro de Trabajo Social.", 400);

        var ahora = DateTimeOffset.UtcNow;
        var fechaPrescripcion = new DateTimeOffset(DateTime.SpecifyKind(request.FechaEmision, DateTimeKind.Local));
        var vigenciaDias = tipoReceta == "RESURTIBLE" ? 90 : 3;
        var fechaVigencia = DateOnly.FromDateTime(request.FechaEmision.AddDays(vigenciaDias));

        // La ordinaria vale 72 horas y la resurtible 90 días desde su emisión.
        var vencida = tipoReceta == "ORDINARIA"
            ? fechaPrescripcion.AddHours(72) < ahora
            : fechaPrescripcion.AddDays(vigenciaDias) < ahora;
        if (vencida)
        {
            var (marcaVencida, motivoVencida) = tipoReceta == "ORDINARIA"
                ? ("Receta ordinaria vencida (>72h).", "La receta ordinaria superó las 72 horas de vigencia.")
                : ($"Receta resurtible vencida (>{vigenciaDias} días).", $"La receta resurtible superó los {vigenciaDias} días de vigencia.");
            var folioRechazada = ContratoNormalizer.GenerarFolio("REC");
            _writeDb.Recetas.Add(new Receta
            {
                Folio = folioRechazada,
                PacienteReferencia = request.PacienteUuid,
                MedicoCedula = cedulaMedicoEfectiva,
                FechaPrescripcion = fechaPrescripcion.ToUniversalTime(),
                FechaVigencia = fechaVigencia,
                Origen = OrigenReceta.MapearDesdeCodigoModulo(moduloCodigo),
                Estado = EstadoReceta.Rechazada,
                EsResurtible = false,
                NumeroResurtidos = 0,
                MaximoResurtidos = 0,
                Observaciones = $"{marcaReferencia} {marcaVencida}",
                FechaRegistro = ahora
            });
            await _writeDb.SaveChangesAsync(cancellationToken);

            return new RecibirRecetaResponse(
                FolioReceta: folioRechazada,
                Estado: EstadoReceta.Rechazada,
                FoliosVales: [],
                ObservacionesClinicas: [],
                MotivoRechazo: motivoVencida,
                EsRepetida: false);
        }

        var folioReceta = ContratoNormalizer.GenerarFolio("REC");
        var esResurtible = tipoReceta == "RESURTIBLE";
        var maxResurtidos = esResurtible ? (request.EntregasAutorizadas ?? 3) : 0;

        var foliosVales = new List<string>();
        var solicitudesDesabasto = new List<(string Clave, int Faltante)>();
        var estadoFinalReceta = EstadoReceta.ListaParaRecoger;
        var observacionesClinicas = new List<string>();

        if (request.AlergiasValidadasExpediente == false)
        {
            observacionesClinicas.Add("El módulo origen indicó alergiasValidadasExpediente=false; sujeta a verificación clínica en ventanilla.");
        }
        else if (!request.AlergiasValidadasExpediente.HasValue)
        {
            observacionesClinicas.Add("Confirmación explícita de alergias omitida por el módulo origen; recibida por compatibilidad.");
        }

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var medicoRef = string.IsNullOrWhiteSpace(request.MedicoPersonalUuid)
                ? "NO_PROPORCIONADO"
                : request.MedicoPersonalUuid.Trim();

            var receta = new Receta
            {
                Folio = folioReceta,
                PacienteReferencia = request.PacienteUuid,
                MedicoCedula = cedulaMedicoEfectiva,
                FechaPrescripcion = fechaPrescripcion.ToUniversalTime(),
                FechaVigencia = fechaVigencia,
                Origen = OrigenReceta.MapearDesdeCodigoModulo(moduloCodigo),
                Estado = EstadoReceta.EnValidacion,
                EsResurtible = esResurtible,
                NumeroResurtidos = esResurtible ? 1 : 0,
                MaximoResurtidos = maxResurtidos,
                IntervaloResurtidoDias = esResurtible ? request.IntervaloResurtidoDias : 30,
                FechaSiguienteResurtido = esResurtible
                    ? DateOnly.FromDateTime(DateTime.Today).AddDays(request.IntervaloResurtidoDias)
                    : null,
                Observaciones = $"{marcaReferencia} MedicoRef:{medicoRef}"
                                + (request.AlergiasValidadasExpediente == true ? string.Empty : " [ALERGIAS:NO_VALIDADAS]"),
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

            foreach (var partida in partidasNormalizadas)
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

                var resultadoPeps = await InventarioPepsHelper.AsignarAsync(
                    _writeDb,
                    med.MedicamentoId,
                    partida.CantidadSolicitada,
                    soloReservar: true,
                    tipoMovimiento: null,
                    referenciaFolio: folioReceta,
                    motivoMovimiento: "Reserva PEPS en receta",
                    usuarioReferencia: medicoRef,
                    ahora: ahora,
                    cancellationToken: ct);

                foreach (var item in resultadoPeps.Asignaciones)
                {
                    detalleReceta.CantidadDispensada += item.CantidadAsignada;
                    _writeDb.DetallesDispensacion.Add(new DetalleDispensacion
                    {
                        DispensacionId = dispensacion.DispensacionId,
                        DetalleRecetaId = detalleReceta.DetalleRecetaId,
                        LoteId = item.Existencia.LoteId,
                        AlmacenId = item.Existencia.AlmacenId,
                        Cantidad = item.CantidadAsignada,
                        FechaRegistro = ahora
                    });
                }

                if (resultadoPeps.CantidadFaltante > 0)
                {
                    estadoFinalReceta = EstadoReceta.ParcialConVale;
                    var folioVale = ContratoNormalizer.GenerarFolio("VAL");
                    _writeDb.Vales.Add(new Vale
                    {
                        Folio = folioVale,
                        CodigoBarras = folioVale.Replace("-", string.Empty, StringComparison.Ordinal),
                        DetalleRecetaId = detalleReceta.DetalleRecetaId,
                        CantidadPendiente = resultadoPeps.CantidadFaltante,
                        FechaEmision = ahora,
                        FechaVigencia = DateOnly.FromDateTime(DateTime.Today.AddDays(15)),
                        Estado = EstadoVale.Pendiente,
                        Observaciones = $"Desabasto de clave {med.ClaveInstitucional} en alistamiento de {folioReceta}."
                    });

                    foliosVales.Add(folioVale);
                    solicitudesDesabasto.Add((med.ClaveInstitucional, resultadoPeps.CantidadFaltante));
                }
            }

            receta.Estado = estadoFinalReceta;
            dispensacion.Estado = estadoFinalReceta == EstadoReceta.ParcialConVale
                ? EstadoDispensacion.ParcialConVale
                : EstadoDispensacion.ListaParaRecoger;

            // Evaluación no bloqueante de interacciones y duplicidades (Issue #11)
            var medIdsOrdenados = partidasNormalizadas
                .Select(p => medicamentos[p.ClaveMedicamento].MedicamentoId)
                .ToList();

            var analisisClinico = await InteraccionesClinicasHelper.AnalizarAsync(
                _writeDb,
                request.PacienteUuid,
                medIdsOrdenados,
                receta.RecetaId,
                ct);

            if (analisisClinico.TieneAlertas)
            {
                observacionesClinicas.AddRange(analisisClinico.MensajesResumen);
            }

            // CDU-11: dosis máxima, vía según la presentación, alto riesgo y LASA. FAR-3 no trae la edad del
            // paciente, así que se evalúa como ADULTO hasta contar con los datos de Expediente.
            var validacionPrescripcion = await ValidacionPrescripcionHelper.ValidarAsync(
                _writeDb,
                partidasNormalizadas
                    .Select(p => new PartidaPrescripcion(
                        medicamentos[p.ClaveMedicamento].MedicamentoId, p.Dosis, p.ViaAdministracion, p.FrecuenciaHoras))
                    .ToList(),
                GrupoEtario.Adulto,
                ct);
            observacionesClinicas.AddRange(validacionPrescripcion.MensajesFlujo);

            var mensajesEvaluacion = analisisClinico.MensajesResumen
                .Concat(validacionPrescripcion.Alertas
                    .Where(a => a.Severidad == SeveridadAlertaPrescripcion.Critica)
                    .Select(a => a.Mensaje))
                .Distinct()
                .ToList();

            _writeDb.EvaluacionesClinicas.Add(new Domain.Entities.ValidacionClinica.EvaluacionClinica
            {
                RecetaId = receta.RecetaId,
                PacienteReferencia = request.PacienteUuid,
                Resultado = analisisClinico.TieneAlertas || validacionPrescripcion.RequiereRevision
                    ? ResultadoEvaluacionClinica.RequiereRevision
                    : ResultadoEvaluacionClinica.Aprobada,
                InteraccionesDetectadas = analisisClinico.Interacciones.Count > 0,
                DuplicidadesDetectadas = analisisClinico.Duplicidades.Count > 0,
                AlertasLasaDetectadas = validacionPrescripcion.AlertasLasaDetectadas,
                DosisValidada = validacionPrescripcion.DosisValidada,
                ViaValidada = validacionPrescripcion.ViaValidada,
                Observaciones = mensajesEvaluacion.Count > 0
                    ? string.Join(" | ", mensajesEvaluacion)
                    : "Sin interacciones, duplicidades ni alertas de prescripción.",
                EvaluadoPor = "MOTOR_CLINICO_AUTOMATICO",
                FechaEvaluacion = ahora
            });

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        foreach (var clave in claves)
        {
            _cache.Remove($"existencias:{clave}");
        }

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
}
