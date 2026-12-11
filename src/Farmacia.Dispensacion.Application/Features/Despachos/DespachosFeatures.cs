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
    int CantidadSolicitada = 1);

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
    IReadOnlyList<PartidaDespachoHospitalarioItem> Partidas) : ICommand<CrearDespachoHospitalarioResponse>;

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

        RuleForEach(x => x.Partidas).ChildRules(p =>
        {
            p.RuleFor(x => x.ClaveMedicamento)
                .NotEmpty()
                .Must(ContratoNormalizer.EsClaveValida)
                .WithMessage("Cada claveMedicamento debe contener entre 12 y 14 dígitos.");
            p.RuleFor(x => x.CantidadSolicitada).GreaterThan(0);
        });
    }

    private static string NormalizarTipoApi(string? tipo) =>
        tipo?.Trim().ToUpperInvariant() ?? string.Empty;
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
        var refKey = $"{modulo}:{request.FolioReferencia.Trim()}";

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
        var folioDespacho = ContratoNormalizer.GenerarFolio("DSP");
        var tipoApi = request.TipoDespacho.Trim().ToUpperInvariant();
        var tipoDb = tipoApi == "UNIDOSIS_SDU" ? TipoDespachoHospitalario.Sdu : TipoDespachoHospitalario.KitQuirurgico;

        var faltantes = new List<(string Clave, int Faltante)>();
        var observaciones = new List<string>();
        if (!request.AlergiasValidadasExpediente.HasValue)
        {
            observaciones.Add("Validación de alergias omitida en petición; marcada para revisión clínica farmacéutica.");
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
                Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folioDespacho)}[TIPO_API:{tipoApi}][PAC:{request.PacienteUuid.Trim()}]"
            };

            _writeDb.Despachos.Add(despacho);
            await _writeDb.SaveChangesAsync(ct);

            _writeDb.BitacoraIntermodular.Add(EnviosIntermodularesHelper.Crear(
                modulo, folioDespacho, tipoApi,
                new { folioDespacho, moduloDestino = modulo, request.FolioReferencia, tipoDespacho = tipoApi,
                    partidas = partidasNorm.Select(p => new { p.ClaveMedicamento, p.CantidadSolicitada }) }));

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
                        Observaciones = $"Dosis:{partida.Dosis ?? "N/A"} Via:{partida.ViaAdministracion ?? "N/A"}"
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
    private readonly IMemoryCache _cache;

    public CrearDespachoEspecializadoHandler(
        IWriteDbContext writeDb,
        IAlmacenClient almacenClient,
        IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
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

        if (existente is not null)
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
        var folioDespacho = ContratoNormalizer.GenerarFolio("ESP");
        var tipoInsumo = request.TipoInsumo.Trim().ToUpperInvariant();
        var tipoDb = tipoInsumo == "HEMODERIVADO_INDUSTRIAL"
            ? TipoDespachoHospitalario.BancoSangre
            : TipoDespachoHospitalario.Imagenologia;

        if (tipoInsumo == "MEDIO_CONTRASTE" && request.FuncionRenalValidada != true)
        {
            var estadoBloq = request.FuncionRenalValidada == false
                ? "BLOQUEADO_NEFROTOXICIDAD"
                : "PENDIENTE_VALIDACION_RENAL";
            _writeDb.Despachos.Add(new Despacho
            {
                TipoDespacho = tipoDb,
                Destino = modulo == "BS" ? "BANCO_DE_SANGRE" : "IMAGENOLOGIA",
                ReferenciaExterna = refKey,
                SolicitadoPor = request.PersonalUuid?.Trim() ?? request.PacienteUuid.Trim(),
                Estado = EstadoDespacho.Cancelado,
                FechaSolicitud = ahora,
                Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folioDespacho)}[TIPO_API:{tipoInsumo}][EST_API:{estadoBloq}] " +
                                (request.FuncionRenalValidada == false
                                    ? "Bloqueado por nefrotoxicidad."
                                    : "Pendiente de resultado renal del Expediente Clínico.")
            });
            await _writeDb.SaveChangesAsync(cancellationToken);

            return new CrearDespachoEspecializadoResponse(folioDespacho, estadoBloq, null, null, false);
        }

        string? numeroLote = null;
        string? fechaCaducidad = null;
        var faltante = 0;

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            var despacho = new Despacho
            {
                TipoDespacho = tipoDb,
                Destino = modulo == "BS" ? "BANCO_DE_SANGRE" : "IMAGENOLOGIA",
                ReferenciaExterna = refKey,
                SolicitadoPor = request.PersonalUuid?.Trim() ?? request.PacienteUuid.Trim(),
                Estado = EstadoDespacho.EnPreparacion,
                FechaSolicitud = ahora,
                Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folioDespacho)}[TIPO_API:{tipoInsumo}]"
            };

            _writeDb.Despachos.Add(despacho);
            await _writeDb.SaveChangesAsync(ct);

            _writeDb.BitacoraIntermodular.Add(EnviosIntermodularesHelper.Crear(
                modulo, folioDespacho, tipoInsumo,
                new { folioDespacho, moduloDestino = modulo, request.FolioReferencia, tipoInsumo,
                    request.ClaveMedicamento, request.CantidadSolicitada, request.PacienteUuid }));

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
            despacho.Observaciones += $"[EST_API:{estadoApi}]" +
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
        return new CrearDespachoEspecializadoResponse(folioDespacho, estadoFinal, numeroLote, fechaCaducidad, false);
    }
}

public sealed record EstadoDespachoHospitalarioResponse(
    string FolioDespacho,
    string ModuloOrigen,
    string? FolioReferencia,
    string TipoDespacho,
    string Estado,
    string FechaDespacho);

public sealed record EstadoDespachoEspecializadoResponse(
    string FolioDespacho,
    string ModuloOrigen,
    string? FolioReferencia,
    string TipoInsumo,
    string Estado,
    string? NumeroLote,
    string? FechaCaducidad);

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
            .FirstOrDefaultAsync(d => d.Observaciones != null && d.Observaciones.Contains(marcaFolio), cancellationToken);

        if (despacho is not null)
        {
            var (modulo, refExt) = SepararReferenciaExterna(despacho.ReferenciaExterna);
            var tipoApi = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[TIPO_API:") ?? despacho.TipoDespacho;
            var estadoApi = CrearDespachoHospitalarioHandler.ExtraerMarca(despacho.Observaciones, "[EST_API:") ?? "PREPARANDO";
            var fecha = despacho.FechaEntrega ?? despacho.FechaSolicitud;

            return new EstadoDespachoHospitalarioResponse(
                FolioDespacho: folio,
                ModuloOrigen: modulo,
                FolioReferencia: refExt,
                TipoDespacho: tipoApi,
                Estado: estadoApi,
                FechaDespacho: ContratoNormalizer.FormatearFechaHora(fecha));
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
                FechaDespacho: ContratoNormalizer.FormatearFechaHora(fecha));
        }

        throw new NotFoundException("DESPACHO_NO_ENCONTRADO", $"No existe un despacho con folio '{folio}'.");
    }

    internal static (string Modulo, string? FolioRef) SepararReferenciaExterna(string? refExterna)
    {
        if (string.IsNullOrWhiteSpace(refExterna)) return ("OTRO", null);
        var idx = refExterna.IndexOf(':', StringComparison.Ordinal);
        return idx > 0
            ? (refExterna[..idx], refExterna[(idx + 1)..])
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

        return new EstadoDespachoEspecializadoResponse(
            FolioDespacho: folio,
            ModuloOrigen: modulo,
            FolioReferencia: refExt,
            TipoInsumo: tipoInsumo,
            Estado: estadoApi,
            NumeroLote: lote,
            FechaCaducidad: cad);
    }
}
