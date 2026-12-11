using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Entities.ValidacionClinica;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.CasosAsignados;

public sealed record AlternativaDisponibleDto(
    string ClaveMedicamento, string Nombre, string Concentracion, int CantidadDisponible,
    string Justificacion, bool RequiereAutorizacionMedica);
public sealed record ConsultarAlternativasTerapeuticasQuery(string ClaveOrigen)
    : IQuery<IReadOnlyList<AlternativaDisponibleDto>>;
public sealed class ConsultarAlternativasTerapeuticasHandler
    : IRequestHandler<ConsultarAlternativasTerapeuticasQuery, IReadOnlyList<AlternativaDisponibleDto>>
{
    private readonly IReadDbContext _db;
    public ConsultarAlternativasTerapeuticasHandler(IReadDbContext db) => _db = db;
    public async Task<IReadOnlyList<AlternativaDisponibleDto>> Handle(ConsultarAlternativasTerapeuticasQuery request, CancellationToken cancellationToken)
    {
        var clave = ContratoNormalizer.NormalizarClave(request.ClaveOrigen);
        var origen = await _db.Medicamentos.FirstOrDefaultAsync(m => m.ClaveInstitucional == clave && m.Activo, cancellationToken)
            ?? throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", $"No existe un medicamento activo con clave '{clave}'.");
        var alternativas = await (from a in _db.AlternativasTerapeuticas
                                  join m in _db.Medicamentos on a.MedicamentoAlternativoId equals m.MedicamentoId
                                  where a.MedicamentoOrigenId == origen.MedicamentoId && a.Activa && m.Activo
                                  orderby m.DenominacionGenerica
                                  select new { a, m }).ToListAsync(cancellationToken);
        var ids = alternativas.Select(x => x.m.MedicamentoId).ToList();
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var cantidades = await (from e in _db.Existencias
                                join l in _db.Lotes on e.LoteId equals l.LoteId
                                where ids.Contains(l.MedicamentoId) && l.Estado == EstadoLote.Activo && l.FechaCaducidad >= hoy
                                select new { l.MedicamentoId, e.CantidadExistente, e.CantidadReservada })
            .ToListAsync(cancellationToken);
        return alternativas.Select(x => new AlternativaDisponibleDto(
            x.m.ClaveInstitucional, x.m.DenominacionGenerica, x.m.Concentracion,
            cantidades.Where(c => c.MedicamentoId == x.m.MedicamentoId).Sum(c => Math.Max(0, c.CantidadExistente - c.CantidadReservada)),
            x.a.Justificacion, x.a.RequiereAutorizacionMedica))
            .Where(x => x.CantidadDisponible > 0)
            .ToList();
    }
}

public sealed record AlternativaCatalogoDto(
    long Id, string ClaveOrigen, string ClaveAlternativa, string Justificacion,
    bool RequiereAutorizacionMedica, bool Activa);
public sealed record ConfigurarAlternativaCatalogoCommand(
    long? Id, string ClaveOrigen, string ClaveAlternativa, string Justificacion,
    bool RequiereAutorizacionMedica = true, bool Activa = true) : ICommand<AlternativaCatalogoDto>;
public sealed class ConfigurarAlternativaCatalogoValidator : AbstractValidator<ConfigurarAlternativaCatalogoCommand>
{
    public ConfigurarAlternativaCatalogoValidator()
    {
        RuleFor(x => x.ClaveOrigen).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
        RuleFor(x => x.ClaveAlternativa).NotEmpty().Must(ContratoNormalizer.EsClaveValida).NotEqual(x => x.ClaveOrigen);
        RuleFor(x => x.Justificacion).NotEmpty().MaximumLength(1000);
    }
}
public sealed class ConfigurarAlternativaCatalogoHandler : IRequestHandler<ConfigurarAlternativaCatalogoCommand, AlternativaCatalogoDto>
{
    private readonly IWriteDbContext _db;
    public ConfigurarAlternativaCatalogoHandler(IWriteDbContext db) => _db = db;
    public async Task<AlternativaCatalogoDto> Handle(ConfigurarAlternativaCatalogoCommand request, CancellationToken cancellationToken)
    {
        var claveOrigen = ContratoNormalizer.NormalizarClave(request.ClaveOrigen);
        var claveAlternativa = ContratoNormalizer.NormalizarClave(request.ClaveAlternativa);
        var claves = new[] { claveOrigen, claveAlternativa };
        var meds = await _db.Medicamentos.Where(m => claves.Contains(m.ClaveInstitucional))
            .ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);
        if (meds.Count != 2) throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", "Una o ambas claves no existen en el catálogo.");
        var alternativa = request.Id.HasValue
            ? await _db.AlternativasTerapeuticas.FirstOrDefaultAsync(a => a.AlternativaId == request.Id.Value, cancellationToken)
              ?? throw new NotFoundException("ALTERNATIVA_NO_ENCONTRADA", "No existe la equivalencia que se desea actualizar.")
            : new AlternativaTerapeutica();
        if (!request.Id.HasValue && await _db.AlternativasTerapeuticas.AnyAsync(a =>
                a.MedicamentoOrigenId == meds[claveOrigen].MedicamentoId
                && a.MedicamentoAlternativoId == meds[claveAlternativa].MedicamentoId, cancellationToken))
            throw new BusinessRuleException("ALTERNATIVA_DUPLICADA", "La equivalencia terapéutica ya existe.");
        alternativa.MedicamentoOrigenId = meds[claveOrigen].MedicamentoId;
        alternativa.MedicamentoAlternativoId = meds[claveAlternativa].MedicamentoId;
        alternativa.Justificacion = request.Justificacion.Trim();
        alternativa.RequiereAutorizacionMedica = request.RequiereAutorizacionMedica;
        alternativa.Activa = request.Activa;
        if (!request.Id.HasValue) _db.AlternativasTerapeuticas.Add(alternativa);
        await ConfigurarReglaInteraccionHandler.RegistrarCambioAsync(_db, "ALTERNATIVA_TERAPEUTICA", request.Id?.ToString() ?? $"{claveOrigen}:{claveAlternativa}", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return new AlternativaCatalogoDto(alternativa.AlternativaId, claveOrigen, claveAlternativa,
            alternativa.Justificacion, alternativa.RequiereAutorizacionMedica, alternativa.Activa);
    }
}

public sealed record ProponerAlternativaCommand(
    string FolioReceta, string ClaveOrigen, string ClaveAlternativa, string SolicitadoPor)
    : ICommand<PropuestaAlternativaDto>;
public sealed record PropuestaAlternativaDto(
    string FolioPropuesta, string FolioReceta, string ClaveOrigen, string ClaveAlternativa,
    string Estado, string SolicitadoPor, string Fecha);
public sealed class ProponerAlternativaValidator : AbstractValidator<ProponerAlternativaCommand>
{
    public ProponerAlternativaValidator()
    {
        RuleFor(x => x.FolioReceta).NotEmpty().MaximumLength(80);
        RuleFor(x => x.ClaveOrigen).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
        RuleFor(x => x.ClaveAlternativa).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
        RuleFor(x => x.SolicitadoPor).NotEmpty().MaximumLength(100);
    }
}

public sealed class ProponerAlternativaHandler : IRequestHandler<ProponerAlternativaCommand, PropuestaAlternativaDto>
{
    private readonly IWriteDbContext _db;
    public ProponerAlternativaHandler(IWriteDbContext db) => _db = db;
    public async Task<PropuestaAlternativaDto> Handle(ProponerAlternativaCommand request, CancellationToken cancellationToken)
    {
        var folioReceta = request.FolioReceta.Trim();
        var origenClave = ContratoNormalizer.NormalizarClave(request.ClaveOrigen);
        var alternativaClave = ContratoNormalizer.NormalizarClave(request.ClaveAlternativa);
        var receta = await _db.Recetas.Include(r => r.Detalles)
            .FirstOrDefaultAsync(r => r.Folio == folioReceta, cancellationToken)
            ?? throw new NotFoundException("RECETA_NO_ENCONTRADA", $"No existe la receta '{folioReceta}'.");
        var origen = await _db.Medicamentos.FirstOrDefaultAsync(m => m.ClaveInstitucional == origenClave && m.Activo, cancellationToken)
            ?? throw new NotFoundException("MEDICAMENTO_ORIGEN_NO_ENCONTRADO", "No existe el medicamento original activo.");
        var alternativa = await _db.Medicamentos.FirstOrDefaultAsync(m => m.ClaveInstitucional == alternativaClave && m.Activo, cancellationToken)
            ?? throw new NotFoundException("ALTERNATIVA_NO_ENCONTRADA", "No existe el medicamento alternativo activo.");
        var relacion = await _db.AlternativasTerapeuticas.FirstOrDefaultAsync(
            a => a.MedicamentoOrigenId == origen.MedicamentoId && a.MedicamentoAlternativoId == alternativa.MedicamentoId && a.Activa,
            cancellationToken)
            ?? throw new BusinessRuleException("ALTERNATIVA_NO_CONFIGURADA", "La equivalencia terapéutica no está registrada en el catálogo clínico.");
        var detalle = receta.Detalles.FirstOrDefault(d => d.MedicamentoId == origen.MedicamentoId)
            ?? throw new NotFoundException("PARTIDA_RECETA_NO_ENCONTRADA", "La receta no contiene el medicamento indicado.");
        var disponible = await ObtenerDisponibleAsync(_db, alternativa.MedicamentoId, cancellationToken);
        var requerido = Math.Max(0, detalle.CantidadPrescrita - detalle.CantidadDispensada);
        if (disponible < requerido)
            throw new BusinessRuleException("ALTERNATIVA_SIN_EXISTENCIA", "La alternativa no tiene existencias suficientes para surtir la cantidad pendiente.");

        var folio = ContratoNormalizer.GenerarFolio("ALT");
        var ahora = DateTimeOffset.UtcNow;
        var detalleJson = EnviosIntermodularesHelper.Serializar(new
        {
            folioPropuesta = folio,
            folioReceta,
            detalleRecetaId = detalle.DetalleRecetaId,
            medicamentoOrigenId = origen.MedicamentoId,
            medicamentoAlternativoId = alternativa.MedicamentoId,
            solicitadoPor = request.SolicitadoPor.Trim(),
            estado = "PENDIENTE_AUTORIZACION_MEDICA",
            justificacion = relacion.Justificacion
        });
        _db.BitacoraIntermodular.Add(new BitacoraIntermodular
        {
            ModuloOrigen = "FAR", ModuloDestino = receta.Origen, TipoOperacion = TipoOperacionBitacora.AlternativaTerapeuticaPropuesta,
            ReferenciaId = folio, Detalle = detalleJson, Fecha = ahora, Acuse = false,
            Observaciones = "Requiere autorización clínica antes de cambiar la prescripción."
        });
        await _db.SaveChangesAsync(cancellationToken);
        return new PropuestaAlternativaDto(folio, folioReceta, origenClave, alternativaClave,
            "PENDIENTE_AUTORIZACION_MEDICA", request.SolicitadoPor.Trim(), ContratoNormalizer.FormatearFechaHora(ahora));
    }

    internal static async Task<int> ObtenerDisponibleAsync(IWriteDbContext db, long medicamentoId, CancellationToken ct)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var filas = await (from e in db.Existencias
                           join l in db.Lotes on e.LoteId equals l.LoteId
                           where l.MedicamentoId == medicamentoId && l.Estado == EstadoLote.Activo && l.FechaCaducidad >= hoy
                           select new { e.CantidadExistente, e.CantidadReservada }).ToListAsync(ct);
        return filas.Sum(x => Math.Max(0, x.CantidadExistente - x.CantidadReservada));
    }
}

public sealed record AutorizarAlternativaCommand(string FolioPropuesta, string AutorizadoPor)
    : ICommand<PropuestaAlternativaDto>;
public sealed class AutorizarAlternativaValidator : AbstractValidator<AutorizarAlternativaCommand>
{
    public AutorizarAlternativaValidator()
    {
        RuleFor(x => x.FolioPropuesta).NotEmpty().MaximumLength(80);
        RuleFor(x => x.AutorizadoPor).NotEmpty().MaximumLength(100);
    }
}
public sealed class AutorizarAlternativaHandler : IRequestHandler<AutorizarAlternativaCommand, PropuestaAlternativaDto>
{
    private readonly IWriteDbContext _db;
    public AutorizarAlternativaHandler(IWriteDbContext db) => _db = db;
    public async Task<PropuestaAlternativaDto> Handle(AutorizarAlternativaCommand request, CancellationToken cancellationToken)
    {
        var folio = request.FolioPropuesta.Trim();
        var propuesta = await _db.BitacoraIntermodular.FirstOrDefaultAsync(
            b => b.ReferenciaId == folio && b.TipoOperacion == TipoOperacionBitacora.AlternativaTerapeuticaPropuesta,
            cancellationToken) ?? throw new NotFoundException("PROPUESTA_NO_ENCONTRADA", $"No existe la propuesta '{folio}'.");
        using var json = JsonDocument.Parse(propuesta.Detalle ?? "{}");
        var data = json.RootElement;
        var estado = data.GetProperty("estado").GetString();
        var folioReceta = data.GetProperty("folioReceta").GetString() ?? string.Empty;
        var detalleId = data.GetProperty("detalleRecetaId").GetInt64();
        var origenId = data.GetProperty("medicamentoOrigenId").GetInt64();
        var alternativaId = data.GetProperty("medicamentoAlternativoId").GetInt64();
        if (estado == "AUTORIZADA")
            return await MapearExistenteAsync(propuesta, cancellationToken);
        var detalle = await _db.DetallesReceta.FirstOrDefaultAsync(d => d.DetalleRecetaId == detalleId, cancellationToken)
            ?? throw new NotFoundException("PARTIDA_RECETA_NO_ENCONTRADA", "La partida vinculada ya no existe.");
        var receta = await _db.Recetas.FirstOrDefaultAsync(r => r.RecetaId == detalle.RecetaId, cancellationToken)
            ?? throw new NotFoundException("RECETA_NO_ENCONTRADA", "La receta vinculada ya no existe.");
        if (detalle.MedicamentoId != origenId || detalle.CantidadDispensada > 0
            || await _db.Vales.AnyAsync(v => v.DetalleRecetaId == detalleId, cancellationToken)
            || await _db.DetallesDispensacion.AnyAsync(d => d.DetalleRecetaId == detalleId, cancellationToken))
            throw new BusinessRuleException("RECETA_NO_MODIFICABLE", "La partida ya tiene surtido o vales asociados y no puede sustituirse automáticamente.");
        var alternativa = await _db.Medicamentos.FirstOrDefaultAsync(m => m.MedicamentoId == alternativaId && m.Activo, cancellationToken)
            ?? throw new NotFoundException("ALTERNATIVA_NO_ENCONTRADA", "El medicamento alternativo ya no está activo.");
        if (await ProponerAlternativaHandler.ObtenerDisponibleAsync(_db, alternativaId, cancellationToken) < detalle.CantidadPrescrita)
            throw new BusinessRuleException("ALTERNATIVA_SIN_EXISTENCIA", "La alternativa ya no tiene existencias suficientes.");
        var validacion = await ValidacionPrescripcionHelper.ValidarAsync(_db,
            [new PartidaPrescripcion(alternativaId, detalle.Dosis, detalle.ViaAdministracion, null)], GrupoEtario.Adulto, cancellationToken);
        if (validacion.RequiereRevision)
            throw new BusinessRuleException("ALTERNATIVA_REQUIERE_REVISION", string.Join(" ", validacion.MensajesFlujo));

        var ahora = DateTimeOffset.UtcNow;
        detalle.MedicamentoId = alternativaId;
        var dict = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(propuesta.Detalle!)!;
        dict["estado"] = JsonSerializer.SerializeToElement("AUTORIZADA");
        dict["autorizadoPor"] = JsonSerializer.SerializeToElement(request.AutorizadoPor.Trim());
        dict["fechaAutorizacion"] = JsonSerializer.SerializeToElement(ahora);
        propuesta.Detalle = JsonSerializer.Serialize(dict, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        propuesta.Acuse = true;
        propuesta.AcusePor = request.AutorizadoPor.Trim();
        propuesta.FechaAcuse = ahora;
        _db.BitacoraIntermodular.Add(BitacoraHelper.Crear("FAR", receta.Origen,
            TipoOperacionBitacora.AlternativaTerapeuticaAutorizada, folio,
            new { folioPropuesta = folio, folioReceta, claveAlternativa = alternativa.ClaveInstitucional, autorizadoPor = request.AutorizadoPor.Trim() }, acuse: true));
        await _db.SaveChangesAsync(cancellationToken);
        var medicamentoOrigen = await _db.Medicamentos.FirstOrDefaultAsync(m => m.MedicamentoId == origenId, cancellationToken);
        return new PropuestaAlternativaDto(folio, folioReceta, medicamentoOrigen?.ClaveInstitucional ?? origenId.ToString(),
            alternativa.ClaveInstitucional, "AUTORIZADA", request.AutorizadoPor.Trim(), ContratoNormalizer.FormatearFechaHora(ahora));
    }

    private async Task<PropuestaAlternativaDto> MapearExistenteAsync(Domain.Entities.Inventario.BitacoraIntermodular propuesta, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(propuesta.Detalle ?? "{}");
        var data = json.RootElement;
        var alternativa = await _db.Medicamentos.FirstOrDefaultAsync(
            m => m.MedicamentoId == data.GetProperty("medicamentoAlternativoId").GetInt64(), ct);
        var origen = await _db.Medicamentos.FirstOrDefaultAsync(
            m => m.MedicamentoId == data.GetProperty("medicamentoOrigenId").GetInt64(), ct);
        return new PropuestaAlternativaDto(
            propuesta.ReferenciaId ?? string.Empty,
            data.GetProperty("folioReceta").GetString() ?? string.Empty,
            origen?.ClaveInstitucional ?? string.Empty,
            alternativa?.ClaveInstitucional ?? string.Empty,
            "AUTORIZADA",
            propuesta.AcusePor ?? string.Empty,
            propuesta.FechaAcuse is null ? ContratoNormalizer.FormatearFechaHora(propuesta.Fecha) : ContratoNormalizer.FormatearFechaHora(propuesta.FechaAcuse.Value));
    }
}

public sealed record ReglaInteraccionAdministracionDto(
    long Id, string ClaveA, string ClaveB, string Severidad, string Descripcion, string? Recomendacion, bool Activa);
public sealed record ConfigurarReglaInteraccionCommand(
    long? Id, string ClaveA, string ClaveB, string Severidad, string Descripcion, string? Recomendacion, bool Activa = true)
    : ICommand<ReglaInteraccionAdministracionDto>;
public sealed class ConfigurarReglaInteraccionValidator : AbstractValidator<ConfigurarReglaInteraccionCommand>
{
    public ConfigurarReglaInteraccionValidator()
    {
        RuleFor(x => x.ClaveA).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
        RuleFor(x => x.ClaveB).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
        RuleFor(x => x.ClaveA).NotEqual(x => x.ClaveB);
        RuleFor(x => x.Severidad).Must(x => new[] { "LEVE", "MODERADA", "GRAVE", "CONTRAINDICADA" }.Contains(x.Trim().ToUpperInvariant()));
        RuleFor(x => x.Descripcion).NotEmpty();
    }
}
public sealed class ConfigurarReglaInteraccionHandler : IRequestHandler<ConfigurarReglaInteraccionCommand, ReglaInteraccionAdministracionDto>
{
    private readonly IWriteDbContext _db;
    public ConfigurarReglaInteraccionHandler(IWriteDbContext db) => _db = db;
    public async Task<ReglaInteraccionAdministracionDto> Handle(ConfigurarReglaInteraccionCommand request, CancellationToken cancellationToken)
    {
        var claves = new[] { ContratoNormalizer.NormalizarClave(request.ClaveA), ContratoNormalizer.NormalizarClave(request.ClaveB) };
        var meds = await _db.Medicamentos.Where(m => claves.Contains(m.ClaveInstitucional)).ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);
        if (meds.Count != 2) throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", "Una o ambas claves no existen en el catálogo.");
        var regla = request.Id.HasValue
            ? await _db.ReglasInteracciones.FirstOrDefaultAsync(x => x.ReglaInteraccionId == request.Id.Value, cancellationToken)
              ?? throw new NotFoundException("REGLA_NO_ENCONTRADA", "No existe la regla de interacción indicada.")
            : await _db.ReglasInteracciones.FirstOrDefaultAsync(x =>
                (x.MedicamentoId == meds[claves[0]].MedicamentoId && x.MedicamentoInteractuanteId == meds[claves[1]].MedicamentoId)
                || (x.MedicamentoId == meds[claves[1]].MedicamentoId && x.MedicamentoInteractuanteId == meds[claves[0]].MedicamentoId),
                cancellationToken) ?? new ReglaInteraccion();
        regla.MedicamentoId = meds[claves[0]].MedicamentoId;
        regla.MedicamentoInteractuanteId = meds[claves[1]].MedicamentoId;
        regla.NivelSeveridad = request.Severidad.Trim().ToUpperInvariant();
        regla.Descripcion = request.Descripcion.Trim();
        regla.Recomendacion = string.IsNullOrWhiteSpace(request.Recomendacion) ? null : request.Recomendacion.Trim();
        regla.Activa = request.Activa;
        if (regla.ReglaInteraccionId == 0) _db.ReglasInteracciones.Add(regla);
        await RegistrarCambioAsync(_db, "REGLA_INTERACCION", request.Id?.ToString() ?? $"{claves[0]}:{claves[1]}", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return new ReglaInteraccionAdministracionDto(regla.ReglaInteraccionId, claves[0], claves[1], regla.NivelSeveridad, regla.Descripcion, regla.Recomendacion, regla.Activa);
    }

    internal static Task RegistrarCambioAsync(IWriteDbContext db, string tipo, string? referencia, CancellationToken ct)
    {
        db.BitacoraIntermodular.Add(BitacoraHelper.Crear("FAR", "FAR", TipoOperacionBitacora.ReglaClinicaActualizada,
            referencia, new { regla = tipo, referencia, fecha = DateTimeOffset.UtcNow }));
        return Task.CompletedTask;
    }
}

public sealed record ReglaDosisAdministracionDto(
    long Id, string ClaveMedicamento, string GrupoEtario, decimal DosisMaxima, string UnidadMedida, string? PeriodoReferencia, bool Activa);
public sealed record ConfigurarReglaDosisCommand(
    long? Id, string ClaveMedicamento, string GrupoEtario, decimal DosisMaxima, string UnidadMedida,
    string? PeriodoReferencia, string? Observaciones, bool Activa = true) : ICommand<ReglaDosisAdministracionDto>;
public sealed class ConfigurarReglaDosisValidator : AbstractValidator<ConfigurarReglaDosisCommand>
{
    public ConfigurarReglaDosisValidator()
    {
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
        RuleFor(x => x.GrupoEtario).Must(x => new[] { "NEONATO", "PEDIATRICO", "ADULTO", "GERIATRICO" }.Contains(x.Trim().ToUpperInvariant()));
        RuleFor(x => x.DosisMaxima).GreaterThan(0);
        RuleFor(x => x.UnidadMedida).NotEmpty().MaximumLength(30);
        RuleFor(x => x.PeriodoReferencia).Must(x => x is null || new[] { "DOSIS", "DIA" }.Contains(x.Trim().ToUpperInvariant()));
    }
}
public sealed class ConfigurarReglaDosisHandler : IRequestHandler<ConfigurarReglaDosisCommand, ReglaDosisAdministracionDto>
{
    private readonly IWriteDbContext _db;
    public ConfigurarReglaDosisHandler(IWriteDbContext db) => _db = db;
    public async Task<ReglaDosisAdministracionDto> Handle(ConfigurarReglaDosisCommand request, CancellationToken cancellationToken)
    {
        var clave = ContratoNormalizer.NormalizarClave(request.ClaveMedicamento);
        var med = await _db.Medicamentos.FirstOrDefaultAsync(m => m.ClaveInstitucional == clave, cancellationToken)
            ?? throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", $"No existe la clave '{clave}'.");
        var grupo = request.GrupoEtario.Trim().ToUpperInvariant();
        var periodo = request.PeriodoReferencia?.Trim().ToUpperInvariant();
        var regla = request.Id.HasValue
            ? await _db.ReglasDosisMaximas.FirstOrDefaultAsync(x => x.ReglaDosisId == request.Id.Value, cancellationToken)
              ?? throw new NotFoundException("REGLA_NO_ENCONTRADA", "No existe la regla de dosis indicada.")
            : await _db.ReglasDosisMaximas.FirstOrDefaultAsync(x => x.MedicamentoId == med.MedicamentoId
                && x.GrupoEtario == grupo && x.PeriodoReferencia == periodo, cancellationToken) ?? new ReglaDosisMaxima();
        regla.MedicamentoId = med.MedicamentoId;
        regla.GrupoEtario = grupo;
        regla.DosisMaxima = request.DosisMaxima;
        regla.UnidadMedida = request.UnidadMedida.Trim();
        regla.PeriodoReferencia = periodo;
        regla.Observaciones = request.Observaciones;
        regla.Activa = request.Activa;
        if (regla.ReglaDosisId == 0) _db.ReglasDosisMaximas.Add(regla);
        await ConfigurarReglaInteraccionHandler.RegistrarCambioAsync(_db, "REGLA_DOSIS", request.Id?.ToString() ?? $"{clave}:{grupo}:{periodo}", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return new ReglaDosisAdministracionDto(regla.ReglaDosisId, clave, regla.GrupoEtario, regla.DosisMaxima, regla.UnidadMedida, regla.PeriodoReferencia, regla.Activa);
    }
}

public sealed record AlertaLasaAdministracionDto(
    long Id, string ClaveA, string ClaveB, string TipoSimilitud, string Descripcion, string? MedidaPrevencion, bool Activa);
public sealed record ConfigurarAlertaLasaCommand(
    long? Id, string ClaveA, string ClaveB, string TipoSimilitud, string Descripcion, string? MedidaPrevencion, bool Activa = true)
    : ICommand<AlertaLasaAdministracionDto>;
public sealed class ConfigurarAlertaLasaValidator : AbstractValidator<ConfigurarAlertaLasaCommand>
{
    public ConfigurarAlertaLasaValidator()
    {
        RuleFor(x => x.ClaveA).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
        RuleFor(x => x.ClaveB).NotEmpty().Must(ContratoNormalizer.EsClaveValida).NotEqual(x => x.ClaveA);
        RuleFor(x => x.TipoSimilitud).Must(x => new[] { "NOMBRE", "APARIENCIA", "FONETICA", "MIXTA" }.Contains(x.Trim().ToUpperInvariant()));
        RuleFor(x => x.Descripcion).NotEmpty();
    }
}
public sealed class ConfigurarAlertaLasaHandler : IRequestHandler<ConfigurarAlertaLasaCommand, AlertaLasaAdministracionDto>
{
    private readonly IWriteDbContext _db;
    public ConfigurarAlertaLasaHandler(IWriteDbContext db) => _db = db;
    public async Task<AlertaLasaAdministracionDto> Handle(ConfigurarAlertaLasaCommand request, CancellationToken cancellationToken)
    {
        var claves = new[] { ContratoNormalizer.NormalizarClave(request.ClaveA), ContratoNormalizer.NormalizarClave(request.ClaveB) };
        var meds = await _db.Medicamentos.Where(m => claves.Contains(m.ClaveInstitucional)).ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);
        if (meds.Count != 2) throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", "Una o ambas claves no existen en el catálogo.");
        var alerta = request.Id.HasValue
            ? await _db.AlertasLasa.FirstOrDefaultAsync(x => x.AlertaLasaId == request.Id.Value, cancellationToken)
              ?? throw new NotFoundException("ALERTA_NO_ENCONTRADA", "No existe la alerta LASA indicada.")
            : await _db.AlertasLasa.FirstOrDefaultAsync(x =>
                ((x.MedicamentoId == meds[claves[0]].MedicamentoId && x.MedicamentoSimilarId == meds[claves[1]].MedicamentoId)
                 || (x.MedicamentoId == meds[claves[1]].MedicamentoId && x.MedicamentoSimilarId == meds[claves[0]].MedicamentoId))
                && x.TipoSimilitud == request.TipoSimilitud.Trim().ToUpperInvariant(), cancellationToken) ?? new AlertaLasa();
        alerta.MedicamentoId = meds[claves[0]].MedicamentoId;
        alerta.MedicamentoSimilarId = meds[claves[1]].MedicamentoId;
        alerta.TipoSimilitud = request.TipoSimilitud.Trim().ToUpperInvariant();
        alerta.Descripcion = request.Descripcion.Trim();
        alerta.MedidaPrevencion = request.MedidaPrevencion;
        alerta.Activa = request.Activa;
        if (alerta.AlertaLasaId == 0) _db.AlertasLasa.Add(alerta);
        await ConfigurarReglaInteraccionHandler.RegistrarCambioAsync(_db, "ALERTA_LASA", request.Id?.ToString() ?? $"{claves[0]}:{claves[1]}", cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        return new AlertaLasaAdministracionDto(alerta.AlertaLasaId, claves[0], claves[1], alerta.TipoSimilitud, alerta.Descripcion, alerta.MedidaPrevencion, alerta.Activa);
    }
}

public sealed record ListarReglasDosisQuery : IQuery<IReadOnlyList<ReglaDosisAdministracionDto>>;
public sealed class ListarReglasDosisHandler : IRequestHandler<ListarReglasDosisQuery, IReadOnlyList<ReglaDosisAdministracionDto>>
{
    private readonly IReadDbContext _db;
    public ListarReglasDosisHandler(IReadDbContext db) => _db = db;
    public async Task<IReadOnlyList<ReglaDosisAdministracionDto>> Handle(ListarReglasDosisQuery request, CancellationToken cancellationToken)
    {
        var filas = await (from r in _db.ReglasDosisMaximas join m in _db.Medicamentos on r.MedicamentoId equals m.MedicamentoId
                           where r.Activa orderby m.ClaveInstitucional, r.GrupoEtario select new { r, m }).ToListAsync(cancellationToken);
        return filas.Select(x => new ReglaDosisAdministracionDto(x.r.ReglaDosisId, x.m.ClaveInstitucional,
            x.r.GrupoEtario, x.r.DosisMaxima, x.r.UnidadMedida, x.r.PeriodoReferencia, x.r.Activa)).ToList();
    }
}
public sealed record ListarAlertasLasaQuery : IQuery<IReadOnlyList<AlertaLasaAdministracionDto>>;
public sealed class ListarAlertasLasaHandler : IRequestHandler<ListarAlertasLasaQuery, IReadOnlyList<AlertaLasaAdministracionDto>>
{
    private readonly IReadDbContext _db;
    public ListarAlertasLasaHandler(IReadDbContext db) => _db = db;
    public async Task<IReadOnlyList<AlertaLasaAdministracionDto>> Handle(ListarAlertasLasaQuery request, CancellationToken cancellationToken)
    {
        var filas = await (from a in _db.AlertasLasa
                           join m in _db.Medicamentos on a.MedicamentoId equals m.MedicamentoId
                           join b in _db.Medicamentos on a.MedicamentoSimilarId equals b.MedicamentoId
                           where a.Activa orderby m.ClaveInstitucional, b.ClaveInstitucional select new { a, m, b }).ToListAsync(cancellationToken);
        return filas.Select(x => new AlertaLasaAdministracionDto(x.a.AlertaLasaId, x.m.ClaveInstitucional,
            x.b.ClaveInstitucional, x.a.TipoSimilitud, x.a.Descripcion, x.a.MedidaPrevencion, x.a.Activa)).ToList();
    }
}
