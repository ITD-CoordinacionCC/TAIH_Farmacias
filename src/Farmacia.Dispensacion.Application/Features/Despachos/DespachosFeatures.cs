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

namespace Farmacia.Dispensacion.Application.Features.Despachos;

public sealed record PartidaDespachoHospitalarioItem(
    string ClaveMedicamento,
    string? Dosis = null,
    string? ViaAdministracion = null,
    int? FrecuenciaHoras = null,
    int CantidadSolicitada = 1,
    bool Suspendida = false,
    string? OrdenUuid = null);

/// <summary>
/// Command para SDU y Kits Quirúrgicos (FAR-6 / CDU-08) compatible al 100% con INTEGRACION-FARMACIA.md (Quirófano).
/// </summary>
public sealed record CrearDespachoHospitalarioCommand(
    string ModuloOrigen,
    string FolioReferencia,
    string PacienteUuid,
    string? PersonalUuid,
    string TipoDespacho,
    string CamaOSala,
    string? Prioridad,
    bool? AlergiasValidadasExpediente,
    IReadOnlyList<PartidaDespachoHospitalarioItem> Partidas,
    DateTimeOffset? VentanaInicioUtc = null,
    DateTimeOffset? VentanaFinUtc = null,
    string? VersionOrdenes = null,
    string? TipoIntervencion = null,
    string? AnestesiologoUuid = null) : ICommand<CrearDespachoHospitalarioResponse>;

public sealed record CrearDespachoHospitalarioResponse(
    string FolioDespacho,
    string Estado,
    IReadOnlyList<string> ObservacionesClinicas,
    bool EsRepetida);

public sealed class CrearDespachoHospitalarioValidator : AbstractValidator<CrearDespachoHospitalarioCommand>
{
    public CrearDespachoHospitalarioValidator()
    {
        RuleFor(x => x.ModuloOrigen)
            .NotEmpty()
            .Must(ContratoNormalizer.EsModuloValido)
            .WithMessage("El moduloOrigen no es un código de módulo válido.");

        RuleFor(x => x.FolioReferencia).NotEmpty().MaximumLength(50);
        RuleFor(x => x.PacienteUuid).NotEmpty().MaximumLength(100);
        RuleFor(x => x.CamaOSala).NotEmpty().MaximumLength(100);

        RuleFor(x => x.TipoDespacho)
            .NotEmpty()
            .Must(t => NormalizarTipoApi(t) is "UNIDOSIS_SDU" or "KIT_QUIRURGICO" or "SDU")
            .WithMessage("El tipoDespacho debe ser UNIDOSIS_SDU o KIT_QUIRURGICO.");

        RuleFor(x => x.AlergiasValidadasExpediente)
            .Must(v => v != false)
            .WithMessage("No se permite solicitar kit/SDU con alergiasValidadasExpediente = false.");

        RuleFor(x => x.Partidas).NotEmpty();
        When(x => NormalizarTipoApi(x.TipoDespacho) == "UNIDOSIS_SDU", () =>
        {
            RuleFor(x => x.VentanaInicioUtc).NotNull();
            RuleFor(x => x.VentanaFinUtc).NotNull();
            RuleFor(x => x).Must(x => x.VentanaInicioUtc.HasValue && x.VentanaFinUtc.HasValue
                && x.VentanaFinUtc.Value - x.VentanaInicioUtc.Value == TimeSpan.FromHours(24))
                .WithMessage("El lote SDU debe cubrir exactamente 24 horas.");
            RuleFor(x => x.VersionOrdenes).NotEmpty().MaximumLength(30)
                .WithMessage("Se requiere la versión del snapshot de órdenes médicas vigentes.");
            RuleForEach(x => x.Partidas).Where(p => !p.Suspendida).ChildRules(partida =>
                partida.RuleFor(p => p.OrdenUuid).NotEmpty().MaximumLength(100)
                    .WithMessage("Cada dosis unitaria debe referenciar una orden médica activa."));
        });
        When(x => NormalizarTipoApi(x.TipoDespacho) == "KIT_QUIRURGICO", () =>
        {
            // Quirófano no manda tipoIntervencion ni anestesiologoUuid: el anestesiólogo llega en personalUuid.
            RuleFor(x => x.TipoIntervencion).MaximumLength(100);
            RuleFor(x => AnestesiologoDelKit(x))
                .NotEmpty()
                .MaximumLength(100)
                .OverridePropertyName("anestesiologoUuid")
                .WithMessage("El kit quirúrgico requiere anestesiologoUuid o personalUuid del anestesiólogo.");
        });

        RuleForEach(x => x.Partidas).ChildRules(p =>
        {
            p.RuleFor(x => x.ClaveMedicamento)
                .NotEmpty()
                .Must(ContratoNormalizer.EsClaveValida)
                .WithMessage("Cada claveMedicamento debe contener entre 12 y 14 dígitos.");
            p.RuleFor(x => x.CantidadSolicitada).GreaterThan(0);
        });
    }

    internal static string? AnestesiologoDelKit(CrearDespachoHospitalarioCommand comando) =>
        string.IsNullOrWhiteSpace(comando.AnestesiologoUuid)
            ? comando.PersonalUuid?.Trim()
            : comando.AnestesiologoUuid.Trim();

    private static string NormalizarTipoApi(string? tipo) =>
        tipo?.Trim().ToUpperInvariant() switch
        {
            "SDU" => "UNIDOSIS_SDU",
            var value => value ?? string.Empty
        };
}

public sealed class CrearDespachoHospitalarioHandler
    : IRequestHandler<CrearDespachoHospitalarioCommand, CrearDespachoHospitalarioResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;
    private readonly IMemoryCache _cache;

    public CrearDespachoHospitalarioHandler(
        IWriteDbContext writeDb,
        IAlmacenClient almacenClient,
        IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
        _cache = cache;
    }

    public async Task<CrearDespachoHospitalarioResponse> Handle(
        CrearDespachoHospitalarioCommand request,
        CancellationToken cancellationToken)
    {
        var modulo = ContratoNormalizer.NormalizarModulo(request.ModuloOrigen);
        var tipoApi = request.TipoDespacho.Trim().ToUpperInvariant();
        if (tipoApi == "SDU") tipoApi = "UNIDOSIS_SDU";
        var refKey = tipoApi == "UNIDOSIS_SDU"
            ? $"{modulo}:{request.FolioReferencia.Trim()}:{request.VersionOrdenes!.Trim()}"
            : $"{modulo}:{request.FolioReferencia.Trim()}";

        var existente = await _writeDb.Despachos
            .FirstOrDefaultAsync(d => d.ReferenciaExterna == refKey, cancellationToken);

        if (existente is not null)
        {
            var folioPrevio = ContratoNormalizer.ExtraerFolioDeObservaciones(existente.Observaciones)
                              ?? $"FAR-DSP-{existente.DespachoId:D6}";
            var estadoPrevioApi = ExtraerMarca(existente.Observaciones, "[EST_API:") ?? "PREPARANDO";
            return new CrearDespachoHospitalarioResponse(folioPrevio, estadoPrevioApi, [], true);
        }

        var partidasNorm = request.Partidas
            .Where(p => !p.Suspendida)
            .Select(p => p with { ClaveMedicamento = ContratoNormalizer.NormalizarClave(p.ClaveMedicamento) })
            .ToList();
        if (partidasNorm.Count == 0)
            throw new BusinessRuleException("DESPACHO_SIN_ORDENES_ACTIVAS", "No hay órdenes activas que preparar en el snapshot recibido.", 400);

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
        var folioDespacho = ContratoNormalizer.GenerarFolio("DSP");
        var tipoDb = tipoApi == "UNIDOSIS_SDU" ? TipoDespachoHospitalario.Sdu : TipoDespachoHospitalario.KitQuirurgico;

        var faltantes = new List<(string Clave, int Faltante)>();
        var observaciones = new List<string>();
        if (!request.AlergiasValidadasExpediente.HasValue)
        {
            observaciones.Add("Validación de alergias omitida en petición; marcada para revisión clínica farmacéutica.");
        }

        var anestesiologo = tipoApi == "KIT_QUIRURGICO"
            ? CrearDespachoHospitalarioValidator.AnestesiologoDelKit(request)
            : request.AnestesiologoUuid?.Trim();
        if (tipoApi == "KIT_QUIRURGICO" && string.IsNullOrWhiteSpace(request.TipoIntervencion))
        {
            observaciones.Add("Quirófano no envió tipoIntervencion; el kit se registra con intervención no especificada.");
        }

        // CDU-11: dosis máxima, vía según la presentación y LASA (FAR-6 no trae edad; se evalúa como ADULTO).
        var validacionPrescripcion = await ValidacionPrescripcionHelper.ValidarAsync(
            _writeDb,
            partidasNorm
                .Select(p => new PartidaPrescripcion(meds[p.ClaveMedicamento].MedicamentoId, p.Dosis, p.ViaAdministracion, p.FrecuenciaHoras))
                .ToList(),
            GrupoEtario.Adulto,
            cancellationToken);
        observaciones.AddRange(validacionPrescripcion.MensajesFlujo);

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var despacho = new Despacho
            {
                TipoDespacho = tipoDb,
                Destino = request.CamaOSala.Trim(),
                ReferenciaExterna = refKey,
                SolicitadoPor = request.PersonalUuid?.Trim() ?? request.PacienteUuid.Trim(),
                Estado = EstadoDespacho.EnPreparacion,
                FechaSolicitud = ahora,
                Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folioDespacho)}[TIPO_API:{tipoApi}][PAC:{request.PacienteUuid.Trim()}]",
                VentanaInicioUtc = request.VentanaInicioUtc?.ToUniversalTime(),
                VentanaFinUtc = request.VentanaFinUtc?.ToUniversalTime(),
                VersionOrdenes = request.VersionOrdenes?.Trim(),
                TipoIntervencion = request.TipoIntervencion?.Trim(),
                AnestesiologoUuid = anestesiologo
            };

            _writeDb.Despachos.Add(despacho);
            await _writeDb.SaveChangesAsync(ct);

            _writeDb.BitacoraIntermodular.Add(EnviosIntermodularesHelper.Crear(
                modulo, folioDespacho, tipoApi,
                new { folioDespacho, moduloDestino = modulo, request.FolioReferencia, tipoDespacho = tipoApi,
                    request.VentanaInicioUtc, request.VentanaFinUtc, request.VersionOrdenes, request.TipoIntervencion,
                    AnestesiologoUuid = anestesiologo, partidas = partidasNorm.Select(p => new { p.OrdenUuid, p.ClaveMedicamento, p.Dosis, p.ViaAdministracion, p.FrecuenciaHoras, p.CantidadSolicitada }) }));

            foreach (var partida in partidasNorm)
            {
                var med = meds[partida.ClaveMedicamento];
                var peps = await InventarioPepsHelper.AsignarAsync(
                    _writeDb,
                    med.MedicamentoId,
                    partida.CantidadSolicitada,
                    soloReservar: true,
                    tipoMovimiento: null,
                    referenciaFolio: folioDespacho,
                    motivoMovimiento: $"Reserva {tipoApi} para {request.CamaOSala}",
                    usuarioReferencia: request.PersonalUuid,
                    ahora: ahora,
                    subalmacenPreferido: InventarioPepsHelper.ConstruirSubalmacenPorModulo(modulo),
                    cancellationToken: ct);

                foreach (var item in peps.Asignaciones)
                {
                    _writeDb.DetallesDespacho.Add(new DetalleDespacho
                    {
                        DespachoId = despacho.DespachoId,
                        MedicamentoId = med.MedicamentoId,
                        LoteId = item.Existencia.LoteId,
                        AlmacenId = item.Existencia.AlmacenId,
                        Cantidad = item.CantidadAsignada,
                        Observaciones = $"Orden:{partida.OrdenUuid ?? "N/A"} Dosis:{partida.Dosis ?? "N/A"} Via:{partida.ViaAdministracion ?? "N/A"}" +
                            (tipoApi == "KIT_QUIRURGICO" && !string.IsNullOrWhiteSpace(med.FraccionControlada)
                                ? $" [NARCOTICO_ASIGNADO_A:{anestesiologo}]" : string.Empty)
                    });
                }

                if (peps.CantidadFaltante > 0)
                {
                    faltantes.Add((med.ClaveInstitucional, peps.CantidadFaltante));
                }
            }

            var estadoApi = faltantes.Count > 0 ? "OBSERVADO" : "PREPARANDO";
            despacho.Observaciones += $"[EST_API:{estadoApi}]";
            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        foreach (var clave in claves)
        {
            _cache.Remove($"existencias:{clave}");
        }

        var estadoFinal = faltantes.Count > 0 ? "OBSERVADO" : "PREPARANDO";
        foreach (var (clave, cant) in faltantes)
        {
            observaciones.Add($"Existencia insuficiente para clave {clave}: faltan {cant} piezas.");
            await _almacenClient.SolicitarResurtidoAsync(
                clave,
                Math.Max(cant * 2, 20),
                folioDespacho,
                PrioridadUrgente.Alta,
                cancellationToken);
        }

        return new CrearDespachoHospitalarioResponse(folioDespacho, estadoFinal, observaciones, false);
    }

    internal static string? ExtraerMarca(string? obs, string prefijo)
    {
        if (string.IsNullOrWhiteSpace(obs)) return null;
        var inicio = obs.IndexOf(prefijo, StringComparison.Ordinal);
        if (inicio < 0) return null;
        var fin = obs.IndexOf(']', inicio + prefijo.Length);
        return fin > inicio ? obs.Substring(inicio + prefijo.Length, fin - inicio - prefijo.Length) : null;
    }
}

public sealed record PartidaConsumoTransoperatorio(string ClaveMedicamento, int CantidadConsumida);
public sealed record ConciliarConsumoKitCommand(
    string FolioDespacho,
    string HojaConsumoReferencia,
    string Usuario,
    IReadOnlyList<PartidaConsumoTransoperatorio> Partidas) : ICommand<ConciliarConsumoKitResponse>;
public sealed record ConciliarConsumoKitResponse(string FolioDespacho, string Estado, string FechaConciliacion);

public sealed class ConciliarConsumoKitValidator : AbstractValidator<ConciliarConsumoKitCommand>
{
    public ConciliarConsumoKitValidator()
    {
        RuleFor(x => x.FolioDespacho).NotEmpty().MaximumLength(80);
        RuleFor(x => x.HojaConsumoReferencia).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Usuario).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Partidas).NotNull();
        RuleForEach(x => x.Partidas).ChildRules(p => p.RuleFor(i => i.CantidadConsumida).GreaterThanOrEqualTo(0));
    }
}

public sealed record CancelarSnapshotSduCommand(string FolioDespacho, string Usuario, string Motivo)
    : ICommand<CancelarSnapshotSduResponse>;
public sealed record CancelarSnapshotSduResponse(string FolioDespacho, string Estado, bool EsRepetida);

public sealed class CancelarSnapshotSduValidator : AbstractValidator<CancelarSnapshotSduCommand>
{
    public CancelarSnapshotSduValidator()
    {
        RuleFor(x => x.FolioDespacho).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Usuario).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Motivo).NotEmpty().MaximumLength(200);
    }
}

public sealed class CancelarSnapshotSduHandler : IRequestHandler<CancelarSnapshotSduCommand, CancelarSnapshotSduResponse>
{
    private readonly IWriteDbContext _db;
    public CancelarSnapshotSduHandler(IWriteDbContext db) => _db = db;

    public async Task<CancelarSnapshotSduResponse> Handle(CancelarSnapshotSduCommand request, CancellationToken cancellationToken)
    {
        var marca = ContratoNormalizer.ConstruirMarcaFolio(request.FolioDespacho.Trim());
        var despacho = await _db.Despachos.Include(x => x.Detalles)
            .FirstOrDefaultAsync(x => x.Observaciones != null && x.Observaciones.Contains(marca), cancellationToken);
        if (despacho is null)
            throw new NotFoundException("DESPACHO_NO_ENCONTRADO", $"No existe el snapshot '{request.FolioDespacho}'.");
        if (despacho.TipoDespacho != TipoDespachoHospitalario.Sdu)
            throw new BusinessRuleException("NO_ES_SDU", "Solo se pueden sustituir lotes de dosis unitaria.");
        if (despacho.Estado == EstadoDespacho.Cancelado)
            return new CancelarSnapshotSduResponse(request.FolioDespacho, "CANCELADO", true);
        if (despacho.Estado != EstadoDespacho.EnPreparacion)
            throw new BusinessRuleException("SDU_NO_CANCELABLE", "Un lote SDU ya despachado no se puede reemplazar.");

        var ahora = DateTimeOffset.UtcNow;
        await _db.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var linea in despacho.Detalles)
                await InventarioPepsHelper.LiberarReservaAsync(_db, linea.LoteId, linea.AlmacenId, linea.Cantidad, ahora, ct);
            despacho.Estado = EstadoDespacho.Cancelado;
            var observaciones = despacho.Observaciones ?? string.Empty;
            var estadoActual = CrearDespachoHospitalarioHandler.ExtraerMarca(observaciones, "[EST_API:");
            if (estadoActual is not null)
                observaciones = observaciones.Replace($"[EST_API:{estadoActual}]", "[EST_API:CANCELADO]", StringComparison.Ordinal);
            despacho.Observaciones = $"{observaciones} [CANCELACION:{request.Motivo.Trim()}]";
            var (moduloOrigen, _) = ConsultarDespachoHospitalarioHandler.SepararReferenciaExterna(despacho.ReferenciaExterna);
            _db.BitacoraIntermodular.Add(EnviosIntermodularesHelper.Crear(
                moduloOrigen, request.FolioDespacho, "SNAPSHOT_SDU_CANCELADO",
                new { request.FolioDespacho, request.Usuario, request.Motivo, despacho.VersionOrdenes }));
            await _db.SaveChangesAsync(ct);
        }, cancellationToken);
        return new CancelarSnapshotSduResponse(request.FolioDespacho, "CANCELADO", false);
    }
}

public sealed class ConciliarConsumoKitHandler : IRequestHandler<ConciliarConsumoKitCommand, ConciliarConsumoKitResponse>
{
    private readonly IWriteDbContext _db;

    public ConciliarConsumoKitHandler(IWriteDbContext db) => _db = db;

    public async Task<ConciliarConsumoKitResponse> Handle(ConciliarConsumoKitCommand request, CancellationToken cancellationToken)
    {
        var marca = ContratoNormalizer.ConstruirMarcaFolio(request.FolioDespacho.Trim());
        var despacho = await _db.Despachos.Include(x => x.Detalles)
            .FirstOrDefaultAsync(x => x.Observaciones != null && x.Observaciones.Contains(marca), cancellationToken);
        if (despacho is null)
            throw new NotFoundException("DESPACHO_NO_ENCONTRADO", $"No existe el kit '{request.FolioDespacho}'.");
        if (despacho.TipoDespacho != TipoDespachoHospitalario.KitQuirurgico || despacho.Estado != EstadoDespacho.Despachado)
            throw new BusinessRuleException("KIT_NO_DESPACHADO", "Solo se concilian kits quirúrgicos que ya fueron despachados.");
        if (!string.Equals(despacho.AnestesiologoUuid, request.Usuario.Trim(), StringComparison.Ordinal))
            throw new BusinessRuleException("ANESTESIOLOGO_NO_ASIGNADO", "La conciliación debe realizarla el anestesiólogo asignado al kit.", 403);
        if (despacho.EstadoConciliacionKit == "CONCILIADA")
        {
            if (despacho.HojaConsumoReferencia == request.HojaConsumoReferencia.Trim())
                return new ConciliarConsumoKitResponse(request.FolioDespacho, "CONCILIADA", ContratoNormalizer.FormatearFechaHora(despacho.FechaConciliacionKit ?? despacho.FechaSolicitud));
            throw new BusinessRuleException("KIT_YA_CONCILIADO", "El kit ya tiene una hoja de consumo conciliada.");
        }

        var detalleIds = despacho.Detalles.Select(x => x.MedicamentoId).Distinct().ToList();
        var controlados = await _db.Medicamentos
            .Where(x => detalleIds.Contains(x.MedicamentoId) && x.FraccionControlada != null)
            .ToDictionaryAsync(x => x.MedicamentoId, cancellationToken);
        var entregadoPorClave = despacho.Detalles
            .Where(x => controlados.ContainsKey(x.MedicamentoId))
            .GroupBy(x => controlados[x.MedicamentoId].ClaveInstitucional)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Cantidad), StringComparer.OrdinalIgnoreCase);
        var consumidoPorClave = request.Partidas
            .GroupBy(x => ContratoNormalizer.NormalizarClave(x.ClaveMedicamento), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.CantidadConsumida), StringComparer.OrdinalIgnoreCase);

        if (request.Partidas.Any(x => x.CantidadConsumida < 0))
            throw new BusinessRuleException("CONSUMO_INVALIDO", "Las cantidades consumidas no pueden ser negativas.", 400);
        foreach (var (clave, entregado) in entregadoPorClave)
        {
            if (!consumidoPorClave.TryGetValue(clave, out var consumido))
                throw new BusinessRuleException("NARCOTICO_SIN_CONCILIAR", $"Falta conciliar el narcótico {clave}.", 400);
            if (consumido > entregado)
                throw new BusinessRuleException("CONSUMO_EXCEDE_KIT", $"El consumo de {clave} excede las {entregado} piezas asignadas.", 400);
        }

        var ahora = DateTimeOffset.UtcNow;
        despacho.ConsumoRealJson = System.Text.Json.JsonSerializer.Serialize(request.Partidas);
        despacho.HojaConsumoReferencia = request.HojaConsumoReferencia.Trim();
        despacho.EstadoConciliacionKit = "CONCILIADA";
        despacho.FechaConciliacionKit = ahora;
        despacho.ConciliadoPorKit = request.Usuario.Trim();
        despacho.Observaciones = $"{despacho.Observaciones} [CONSUMO_CONCILIADO:{request.HojaConsumoReferencia.Trim()}]";
        await _db.SaveChangesAsync(cancellationToken);
        return new ConciliarConsumoKitResponse(request.FolioDespacho, "CONCILIADA", ContratoNormalizer.FormatearFechaHora(ahora));
    }
}

/// <summary>
/// Command para despachos especializados de Imagenología y Banco de Sangre (FAR-8 / CDU-27).
/// </summary>
public sealed record CrearDespachoEspecializadoCommand(
    string ModuloOrigen,
    string FolioReferencia,
    string PacienteUuid,
    string? PersonalUuid,
    string TipoInsumo,
    string? Prioridad,
    string ClaveMedicamento,
    int CantidadSolicitada,
    bool? FuncionRenalValidada,
    string? Motivo) : ICommand<CrearDespachoEspecializadoResponse>;

public sealed record CrearDespachoEspecializadoResponse(
    string FolioDespacho,
    string Estado,
    string? NumeroLote,
    string? FechaCaducidad,
    bool EsRepetida);

public sealed class CrearDespachoEspecializadoValidator : AbstractValidator<CrearDespachoEspecializadoCommand>
{
    public CrearDespachoEspecializadoValidator()
    {
        RuleFor(x => x.ModuloOrigen).NotEmpty().Must(ContratoNormalizer.EsModuloValido);
        RuleFor(x => x.FolioReferencia).NotEmpty().MaximumLength(50);
        RuleFor(x => x.PacienteUuid).NotEmpty().MaximumLength(100);
        RuleFor(x => x.TipoInsumo)
            .NotEmpty()
            .Must(t => t.Trim().ToUpperInvariant() is "MEDIO_CONTRASTE" or "HEMODERIVADO_INDUSTRIAL")
            .WithMessage("El tipoInsumo debe ser MEDIO_CONTRASTE o HEMODERIVADO_INDUSTRIAL.");
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
        RuleFor(x => x.CantidadSolicitada).GreaterThan(0);
    }
}

public sealed class CrearDespachoEspecializadoHandler
    : IRequestHandler<CrearDespachoEspecializadoCommand, CrearDespachoEspecializadoResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;
    private readonly IExpedienteClient _expedienteClient;
    private readonly IMemoryCache _cache;

    public CrearDespachoEspecializadoHandler(
        IWriteDbContext writeDb,
        IAlmacenClient almacenClient,
        IExpedienteClient expedienteClient,
        IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
        _expedienteClient = expedienteClient;
        _cache = cache;
    }

    public async Task<CrearDespachoEspecializadoResponse> Handle(
        CrearDespachoEspecializadoCommand request,
        CancellationToken cancellationToken)
    {
        var modulo = ContratoNormalizer.NormalizarModulo(request.ModuloOrigen);
        var refKey = $"{modulo}:{request.FolioReferencia.Trim()}";

        var existente = await _writeDb.Despachos
            .Include(d => d.Detalles)
            .FirstOrDefaultAsync(d => d.ReferenciaExterna == refKey, cancellationToken);

        var esRevalidacion = existente is not null
                             && CrearDespachoHospitalarioHandler.ExtraerMarca(existente.Observaciones, "[EST_API:") == "PENDIENTE_VALIDACION_RENAL";
        if (existente is not null && !esRevalidacion)
        {
            var folioPrevio = ContratoNormalizer.ExtraerFolioDeObservaciones(existente.Observaciones)
                              ?? $"FAR-ESP-{existente.DespachoId:D6}";
            var estPrevio = CrearDespachoHospitalarioHandler.ExtraerMarca(existente.Observaciones, "[EST_API:") ?? "LISTO_PARA_ENTREGA";
            var lotePrevio = CrearDespachoHospitalarioHandler.ExtraerMarca(existente.Observaciones, "[LOTE:");
            var cadPrevio = CrearDespachoHospitalarioHandler.ExtraerMarca(existente.Observaciones, "[CAD:");
            return new CrearDespachoEspecializadoResponse(folioPrevio, estPrevio, lotePrevio, cadPrevio, true);
        }

        var claveNorm = ContratoNormalizer.NormalizarClave(request.ClaveMedicamento);
        var med = await _writeDb.Medicamentos
            .FirstOrDefaultAsync(m => m.ClaveInstitucional == claveNorm && m.Activo, cancellationToken);

        if (med is null)
        {
            throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", $"No existe medicamento activo con clave '{claveNorm}'.");
        }

        var ahora = DateTimeOffset.UtcNow;
        var folioDespacho = existente is null
            ? ContratoNormalizer.GenerarFolio("ESP")
            : ContratoNormalizer.ExtraerFolioDeObservaciones(existente.Observaciones) ?? ContratoNormalizer.GenerarFolio("ESP");
        var tipoInsumo = request.TipoInsumo.Trim().ToUpperInvariant();
        var tipoDb = tipoInsumo == "HEMODERIVADO_INDUSTRIAL"
            ? TipoDespachoHospitalario.BancoSangre
            : TipoDespachoHospitalario.Imagenologia;

        LaboratoriosPacienteResult? validacionRenal = null;
        if (tipoInsumo == "MEDIO_CONTRASTE")
        {
            validacionRenal = await _expedienteClient.ObtenerLaboratoriosAsync(request.PacienteUuid, cancellationToken);
            var renalDisponible = validacionRenal.ModuloDisponible && validacionRenal.Encontrado && validacionRenal.Tfg.HasValue;
            var estadoRenal = !renalDisponible
                ? "PENDIENTE_VALIDACION_RENAL"
                : validacionRenal.Tfg < 30m ? "BLOQUEADO_NEFROTOXICIDAD" : null;

            if (estadoRenal is not null)
            {
                var despachoPendiente = existente ?? new Despacho
                {
                    TipoDespacho = tipoDb,
                    Destino = modulo == "BS" ? "BANCO_DE_SANGRE" : "IMAGENOLOGIA",
                    ReferenciaExterna = refKey,
                    SolicitadoPor = request.PersonalUuid?.Trim() ?? request.PacienteUuid.Trim(),
                    Estado = EstadoDespacho.Cancelado,
                    FechaSolicitud = ahora,
                    Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folioDespacho)}[TIPO_API:{tipoInsumo}][PAC:{request.PacienteUuid.Trim()}]"
                };
                despachoPendiente.Observaciones = ActualizarMarca(despachoPendiente.Observaciones, "[EST_API:", estadoRenal)
                    + (validacionRenal.Tfg is null ? string.Empty : $"[TFG:{validacionRenal.Tfg.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}]")
                    + (validacionRenal.FechaMuestra is null ? string.Empty : $"[FECHA_MUESTRA_RENAL:{validacionRenal.FechaMuestra}]");
                if (existente is null) _writeDb.Despachos.Add(despachoPendiente);
                await _writeDb.SaveChangesAsync(cancellationToken);

                return new CrearDespachoEspecializadoResponse(
                    ContratoNormalizer.ExtraerFolioDeObservaciones(despachoPendiente.Observaciones) ?? folioDespacho,
                    estadoRenal, null, null, existente is not null);
            }
        }

        string? numeroLote = null;
        string? fechaCaducidad = null;
        var faltante = 0;

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var despacho = existente ?? new Despacho
            {
                TipoDespacho = tipoDb,
                Destino = modulo == "BS" ? "BANCO_DE_SANGRE" : "IMAGENOLOGIA",
                ReferenciaExterna = refKey,
                SolicitadoPor = request.PersonalUuid?.Trim() ?? request.PacienteUuid.Trim(),
                Estado = EstadoDespacho.EnPreparacion,
                FechaSolicitud = ahora,
                Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folioDespacho)}[TIPO_API:{tipoInsumo}][PAC:{request.PacienteUuid.Trim()}]"
            };

            if (existente is null) _writeDb.Despachos.Add(despacho);
            despacho.Estado = EstadoDespacho.EnPreparacion;
            despacho.Observaciones = ActualizarMarca(despacho.Observaciones, "[EST_API:", "PREPARANDO")
                                     + (validacionRenal?.Tfg is null ? string.Empty : $"[TFG:{validacionRenal.Tfg.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}]")
                                     + (validacionRenal?.FechaMuestra is null ? string.Empty : $"[FECHA_MUESTRA_RENAL:{validacionRenal.FechaMuestra}]");
            await _writeDb.SaveChangesAsync(ct);

            if (existente is null)
            {
                _writeDb.BitacoraIntermodular.Add(EnviosIntermodularesHelper.Crear(
                    modulo, folioDespacho, tipoInsumo,
                    new { folioDespacho, moduloDestino = modulo, request.FolioReferencia, tipoInsumo,
                        request.ClaveMedicamento, request.CantidadSolicitada, request.PacienteUuid,
                        tfg = validacionRenal?.Tfg, fechaMuestraRenal = validacionRenal?.FechaMuestra }));
            }

            var peps = await InventarioPepsHelper.AsignarAsync(
                _writeDb,
                med.MedicamentoId,
                request.CantidadSolicitada,
                soloReservar: true,
                tipoMovimiento: null,
                referenciaFolio: folioDespacho,
                motivoMovimiento: $"Despacho especializado {tipoInsumo} ({modulo})",
                usuarioReferencia: request.PersonalUuid,
                ahora: ahora,
                cancellationToken: ct);

            faltante = peps.CantidadFaltante;
            if (peps.Asignaciones.Count > 0)
            {
                numeroLote = peps.Asignaciones[0].Lote.NumeroLote;
                fechaCaducidad = peps.Asignaciones[0].Lote.FechaCaducidad.ToString("yyyy-MM-dd");
            }

            foreach (var item in peps.Asignaciones)
            {
                _writeDb.DetallesDespacho.Add(new DetalleDespacho
                {
                    DespachoId = despacho.DespachoId,
                    MedicamentoId = med.MedicamentoId,
                    LoteId = item.Existencia.LoteId,
                    AlmacenId = item.Existencia.AlmacenId,
                    Cantidad = item.CantidadAsignada,
                    Observaciones = request.Motivo
                });
            }

            var estadoApi = peps.CantidadFaltante == 0 ? "LISTO_PARA_ENTREGA" : "PENDIENTE";
            despacho.Observaciones = ActualizarMarca(despacho.Observaciones, "[EST_API:", estadoApi) +
                                      (numeroLote is null ? string.Empty : $"[LOTE:{numeroLote}][CAD:{fechaCaducidad}]");
            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        _cache.Remove($"existencias:{claveNorm}");

        if (faltante > 0)
        {
            await _almacenClient.SolicitarResurtidoAsync(
                claveNorm,
                Math.Max(faltante * 2, 10),
                folioDespacho,
                PrioridadUrgente.Alta,
                cancellationToken);
        }

        var estadoFinal = faltante == 0 ? "LISTO_PARA_ENTREGA" : "PENDIENTE";
        return new CrearDespachoEspecializadoResponse(folioDespacho, estadoFinal, numeroLote, fechaCaducidad, existente is not null);
    }

    private static string ActualizarMarca(string? observaciones, string prefijo, string valor)
    {
        var texto = observaciones ?? string.Empty;
        var anterior = CrearDespachoHospitalarioHandler.ExtraerMarca(texto, prefijo);
        return anterior is null ? texto + $"{prefijo}{valor}]" : texto.Replace($"{prefijo}{anterior}]", $"{prefijo}{valor}]", StringComparison.Ordinal);
    }
}

public sealed record EstadoDespachoHospitalarioResponse(
    string FolioDespacho,
    string ModuloOrigen,
    string? FolioReferencia,
    string TipoDespacho,
    string Estado,
    string FechaDespacho,
    string? PrecintoId = null,
    string? EstadoConciliacion = null,
    string? AnestesiologoUuid = null,
    string? TipoIntervencion = null,
    string? EstadoConciliacionKit = null,
    IReadOnlyList<PartidaDespachoEstadoDto>? Partidas = null);

public sealed record PartidaDespachoEstadoDto(
    string ClaveMedicamento,
    string DenominacionGenerica,
    int Cantidad,
    bool EsControlado,
    string? DetalleClinico);

public sealed record EstadoDespachoEspecializadoResponse(
    string FolioDespacho,
    string ModuloOrigen,
    string? FolioReferencia,
    string TipoInsumo,
    string Estado,
    string? NumeroLote,
    string? FechaCaducidad,
    string? PacienteUuid = null,
    decimal? TfgValidada = null,
    string? FechaMuestraRenal = null,
    IReadOnlyList<PartidaEspecializadaDto>? Partidas = null);

public sealed record PartidaEspecializadaDto(
    string ClaveMedicamento,
    string NumeroLote,
    string FechaCaducidad,
    int Cantidad);

/// <summary>
/// Query FAR-7: Consulta de despacho hospitalario (FAR-DSP-*) o urgente (FAR-URG-*) desde Réplica Read-Only.
/// </summary>
public sealed record ConsultarDespachoHospitalarioQuery(string FolioDespacho) : IQuery<EstadoDespachoHospitalarioResponse>;

public sealed class ConsultarDespachoHospitalarioValidator : AbstractValidator<ConsultarDespachoHospitalarioQuery>
{
    public ConsultarDespachoHospitalarioValidator()
    {
        RuleFor(x => x.FolioDespacho).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConsultarDespachoHospitalarioHandler
    : IRequestHandler<ConsultarDespachoHospitalarioQuery, EstadoDespachoHospitalarioResponse>
{
    private readonly IReadDbContext _readDb;

    public ConsultarDespachoHospitalarioHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<EstadoDespachoHospitalarioResponse> Handle(
        ConsultarDespachoHospitalarioQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioDespacho.Trim();
        var marcaFolio = ContratoNormalizer.ConstruirMarcaFolio(folio);

        var despacho = await _readDb.Despachos
            .Include(d => d.Detalles)
            .FirstOrDefaultAsync(d => d.Observaciones != null && d.Observaciones.Contains(marcaFolio), cancellationToken);

        if (despacho is not null)
        {
            var (modulo, refExt) = SepararReferenciaExterna(despacho.ReferenciaExterna, despacho.VersionOrdenes);
            var tipoApi = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[TIPO_API:") ?? despacho.TipoDespacho;
            var estadoApi = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[EST_API:") ?? "PREPARANDO";
            var fecha = despacho.FechaEntrega ?? despacho.FechaSolicitud;
            var idsMedicamentos = despacho.Detalles.Select(d => d.MedicamentoId).Distinct().ToList();
            var medicamentos = await _readDb.Medicamentos
                .Where(m => idsMedicamentos.Contains(m.MedicamentoId))
                .ToDictionaryAsync(m => m.MedicamentoId, cancellationToken);
            var partidas = despacho.Detalles.Select(d =>
            {
                medicamentos.TryGetValue(d.MedicamentoId, out var med);
                return new PartidaDespachoEstadoDto(
                    med?.ClaveInstitucional ?? string.Empty,
                    med?.DenominacionGenerica ?? string.Empty,
                    d.Cantidad,
                    !string.IsNullOrWhiteSpace(med?.FraccionControlada),
                    d.Observaciones);
            }).ToList();

            return new EstadoDespachoHospitalarioResponse(
                FolioDespacho: folio,
                ModuloOrigen: modulo,
                FolioReferencia: refExt,
                TipoDespacho: tipoApi,
                Estado: estadoApi,
                FechaDespacho: ContratoNormalizer.FormatearFechaHora(fecha),
                AnestesiologoUuid: despacho.AnestesiologoUuid,
                TipoIntervencion: despacho.TipoIntervencion,
                EstadoConciliacionKit: despacho.EstadoConciliacionKit,
                Partidas: partidas);
        }

        // FAR-7 explícitamente cubre también despachos urgentes (FAR-URG-*)
        var urgente = await _readDb.SolicitudesUrgentes
            .FirstOrDefaultAsync(s => s.Observaciones != null && s.Observaciones.Contains(marcaFolio), cancellationToken);

        if (urgente is not null)
        {
            var (modulo, refExt) = SepararReferenciaExterna(urgente.ReferenciaUrgencia);
            var estadoApi = CrearDespachoHospitalarioHandler.ExtraerMarca(urgente.Observaciones, "[EST_API:") ?? "DESPACHADO";
            var fecha = urgente.FechaAtencion ?? urgente.FechaSolicitud;

            return new EstadoDespachoHospitalarioResponse(
                FolioDespacho: folio,
                ModuloOrigen: modulo,
                FolioReferencia: refExt,
                TipoDespacho: "URGENTE",
                Estado: estadoApi,
                FechaDespacho: ContratoNormalizer.FormatearFechaHora(fecha),
                PrecintoId: urgente.PrecintoId,
                EstadoConciliacion: urgente.EstadoConciliacion);
        }

        throw new NotFoundException("DESPACHO_NO_ENCONTRADO", $"No existe un despacho con folio '{folio}'.");
    }

    internal static (string Modulo, string? FolioRef) SepararReferenciaExterna(string? refExterna, string? versionOrdenes = null)
    {
        if (string.IsNullOrWhiteSpace(refExterna)) return ("OTRO", null);
        var idx = refExterna.IndexOf(':', StringComparison.Ordinal);
        var folioRef = idx > 0 ? refExterna[(idx + 1)..] : refExterna;
        if (!string.IsNullOrWhiteSpace(versionOrdenes))
        {
            var sufijoVersion = $":{versionOrdenes}";
            if (folioRef.EndsWith(sufijoVersion, StringComparison.Ordinal))
                folioRef = folioRef[..^sufijoVersion.Length];
        }
        return idx > 0
            ? (refExterna[..idx], folioRef)
            : ("OTRO", refExterna);
    }
}

/// <summary>
/// Query FAR-9: Consulta estado de despacho especializado desde Réplica Read-Only.
/// </summary>
public sealed record ConsultarDespachoEspecializadoQuery(string FolioDespacho) : IQuery<EstadoDespachoEspecializadoResponse>;

public sealed class ConsultarDespachoEspecializadoValidator : AbstractValidator<ConsultarDespachoEspecializadoQuery>
{
    public ConsultarDespachoEspecializadoValidator()
    {
        RuleFor(x => x.FolioDespacho).NotEmpty().MaximumLength(80);
    }
}

/// <summary>
/// Command interno de Farmacia (CDU-08 / CDU-27) para confirmar entrega física de un despacho reservado (PREPARANDO/LISTO_PARA_ENTREGA -> DESPACHADO).
/// </summary>
public sealed record ConfirmarSalidaDespachoCommand(
    string FolioDespacho,
    string? RecibidoPor = null) : ICommand<ConfirmarSalidaDespachoResponse>;

public sealed record ConfirmarSalidaDespachoResponse(
    string FolioDespacho,
    string Estado,
    string FechaDespacho,
    bool EsRepetida);

public sealed class ConfirmarSalidaDespachoValidator : AbstractValidator<ConfirmarSalidaDespachoCommand>
{
    public ConfirmarSalidaDespachoValidator()
    {
        RuleFor(x => x.FolioDespacho).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConfirmarSalidaDespachoHandler
    : IRequestHandler<ConfirmarSalidaDespachoCommand, ConfirmarSalidaDespachoResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IMemoryCache _cache;

    public ConfirmarSalidaDespachoHandler(IWriteDbContext writeDb, IMemoryCache cache)
    {
        _writeDb = writeDb;
        _cache = cache;
    }

    public async Task<ConfirmarSalidaDespachoResponse> Handle(
        ConfirmarSalidaDespachoCommand request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioDespacho.Trim();
        var marca = ContratoNormalizer.ConstruirMarcaFolio(folio);

        var despacho = await _writeDb.Despachos
            .Include(d => d.Detalles)
            .FirstOrDefaultAsync(d => d.Observaciones != null && d.Observaciones.Contains(marca), cancellationToken);

        if (despacho is null)
        {
            throw new NotFoundException("DESPACHO_NO_ENCONTRADO", $"No existe un despacho con folio '{folio}'.");
        }

        if (despacho.Estado == EstadoDespacho.Despachado)
        {
            return new ConfirmarSalidaDespachoResponse(
                folio,
                "DESPACHADO",
                ContratoNormalizer.FormatearFechaHora(despacho.FechaEntrega ?? despacho.FechaSolicitud),
                true);
        }

        if (despacho.Estado == EstadoDespacho.Cancelado)
        {
            throw new BusinessRuleException("DESPACHO_CANCELADO", $"El despacho '{folio}' fue cancelado o bloqueado.");
        }

        var ahora = DateTimeOffset.UtcNow;
        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var det in despacho.Detalles)
            {
                await InventarioPepsHelper.ConfirmarSalidaDeReservaAsync(
                    _writeDb,
                    det.LoteId,
                    det.AlmacenId,
                    det.Cantidad,
                    folio,
                    $"Entrega física de despacho {despacho.TipoDespacho} hacia {despacho.Destino}",
                    request.RecibidoPor,
                    ahora,
                    ct);
            }

            despacho.Estado = EstadoDespacho.Despachado;
            despacho.FechaEntrega = ahora;
            despacho.RecibidoPor = request.RecibidoPor?.Trim();

            var obs = despacho.Observaciones ?? string.Empty;
            var actualEst = CrearDespachoHospitalarioHandler.ExtraerMarca(obs, "[EST_API:");
            if (actualEst is not null)
            {
                obs = obs.Replace($"[EST_API:{actualEst}]", "[EST_API:DESPACHADO]", StringComparison.Ordinal);
            }
            else
            {
                obs += "[EST_API:DESPACHADO]";
            }

            despacho.Observaciones = obs;
            await EnviosIntermodularesHelper.MarcarEnTransitoAsync(_writeDb, folio, request.RecibidoPor, ct);
            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        var medIds = despacho.Detalles.Select(d => d.MedicamentoId).Distinct().ToList();
        var claves = await _writeDb.Medicamentos
            .Where(m => medIds.Contains(m.MedicamentoId))
            .Select(m => m.ClaveInstitucional)
            .ToListAsync(cancellationToken);

        foreach (var clave in claves)
        {
            _cache.Remove($"existencias:{clave}");
        }

        return new ConfirmarSalidaDespachoResponse(
            folio,
            "DESPACHADO",
            ContratoNormalizer.FormatearFechaHora(ahora),
            false);
    }
}

public sealed class ConsultarDespachoEspecializadoHandler
    : IRequestHandler<ConsultarDespachoEspecializadoQuery, EstadoDespachoEspecializadoResponse>
{
    private readonly IReadDbContext _readDb;

    public ConsultarDespachoEspecializadoHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<EstadoDespachoEspecializadoResponse> Handle(
        ConsultarDespachoEspecializadoQuery request,
        CancellationToken cancellationToken)
    {
        var folio = request.FolioDespacho.Trim();
        var marcaFolio = ContratoNormalizer.ConstruirMarcaFolio(folio);

        var despacho = await _readDb.Despachos
            .Include(d => d.Detalles)
            .FirstOrDefaultAsync(d => d.Observaciones != null && d.Observaciones.Contains(marcaFolio), cancellationToken);

        if (despacho is null)
        {
            throw new NotFoundException("DESPACHO_NO_ENCONTRADO", $"No existe un despacho especializado con folio '{folio}'.");
        }

        var (modulo, refExt) = ConsultarDespachoHospitalarioHandler.SepararReferenciaExterna(despacho.ReferenciaExterna);
        var tipoInsumo = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[TIPO_API:") ?? despacho.TipoDespacho;
        var estadoApi = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[EST_API:") ?? "LISTO_PARA_ENTREGA";
        var lote = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[LOTE:");
        var cad = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[CAD:");
        var paciente = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[PAC:");
        var tfgTexto = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[TFG:");
        decimal? tfg = decimal.TryParse(tfgTexto, System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var tfgParseado) ? tfgParseado : null;
        var filasPartidas = await (from detalle in _readDb.DetallesDespacho
                                   join medicamento in _readDb.Medicamentos on detalle.MedicamentoId equals medicamento.MedicamentoId
                                   join loteInventario in _readDb.Lotes on detalle.LoteId equals loteInventario.LoteId
                                   where detalle.DespachoId == despacho.DespachoId
                                   select new { medicamento.ClaveInstitucional, loteInventario.NumeroLote,
                                       loteInventario.FechaCaducidad, detalle.Cantidad })
            .ToListAsync(cancellationToken);
        var partidas = filasPartidas.Select(x => new PartidaEspecializadaDto(
            x.ClaveInstitucional, x.NumeroLote, x.FechaCaducidad.ToString("yyyy-MM-dd"), x.Cantidad)).ToList();

        return new EstadoDespachoEspecializadoResponse(
            FolioDespacho: folio,
            ModuloOrigen: modulo,
            FolioReferencia: refExt,
            TipoInsumo: tipoInsumo,
            Estado: estadoApi,
            NumeroLote: lote,
            FechaCaducidad: cad,
            PacienteUuid: paciente,
            TfgValidada: tfg,
            FechaMuestraRenal: CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[FECHA_MUESTRA_RENAL:"),
            Partidas: partidas);
    }
}
