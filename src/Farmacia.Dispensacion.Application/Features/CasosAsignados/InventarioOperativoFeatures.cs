using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Domain.Entities.Dispensacion;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.CasosAsignados;

public static class EstadoEnvioIntermodular
{
    public const string Pendiente = "PENDIENTE";
    public const string EnTransito = "EN_TRANSITO";
    public const string Entregado = "ENTREGADO";
}

public static class EnviosIntermodularesHelper
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static BitacoraIntermodular Crear(string destino, string folio, string tipo, object detalle)
    {
        var registro = BitacoraHelper.Crear("FAR", destino, TipoOperacionBitacora.EnvioIntermodular, folio, detalle);
        registro.EstadoEnvio = EstadoEnvioIntermodular.Pendiente;
        registro.Observaciones = tipo;
        return registro;
    }

    public static async Task MarcarEnTransitoAsync(
        IWriteDbContext db,
        string folio,
        string? usuario,
        CancellationToken cancellationToken)
    {
        var inicial = await db.BitacoraIntermodular.FirstOrDefaultAsync(
            b => b.ModuloOrigen == "FAR" && b.ReferenciaId == folio && b.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular,
            cancellationToken);
        if (inicial is null || inicial.EstadoEnvio == EstadoEnvioIntermodular.EnTransito
            || inicial.EstadoEnvio == EstadoEnvioIntermodular.Entregado)
        {
            return;
        }

        var ahora = DateTimeOffset.UtcNow;
        inicial.EstadoEnvio = EstadoEnvioIntermodular.EnTransito;
        inicial.FechaTransito = ahora;
        var evento = BitacoraHelper.Crear(
            "FAR", inicial.ModuloDestino, TipoOperacionBitacora.EstadoEnvioIntermodular, folio,
            new { estado = EstadoEnvioIntermodular.EnTransito, usuario, fecha = ahora });
        evento.EstadoEnvio = EstadoEnvioIntermodular.EnTransito;
        evento.AcusePor = usuario?.Trim();
        db.BitacoraIntermodular.Add(evento);
    }

    public static string Serializar(object value) => JsonSerializer.Serialize(value, JsonOpts);
}

public sealed record EventoEnvioDto(string Tipo, string? Estado, string? Usuario, string Fecha, string? Observaciones);
public sealed record EnvioIntermodularDto(
    string Folio,
    string ModuloDestino,
    string TipoEnvio,
    string Estado,
    bool Acuse,
    string? AcusePor,
    string? FechaAcuse,
    IReadOnlyList<EventoEnvioDto> Historial);

public sealed record ConsultarEnviosIntermodularesQuery(string? Estado = null)
    : IQuery<IReadOnlyList<EnvioIntermodularDto>>;

public sealed class ConsultarEnviosIntermodularesHandler
    : IRequestHandler<ConsultarEnviosIntermodularesQuery, IReadOnlyList<EnvioIntermodularDto>>
{
    private readonly IReadDbContext _db;
    public ConsultarEnviosIntermodularesHandler(IReadDbContext db) => _db = db;

    public async Task<IReadOnlyList<EnvioIntermodularDto>> Handle(
        ConsultarEnviosIntermodularesQuery request, CancellationToken cancellationToken)
    {
        var iniciales = await _db.BitacoraIntermodular
            .Where(b => b.ModuloOrigen == "FAR" && b.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular)
            .OrderByDescending(b => b.Fecha)
            .ToListAsync(cancellationToken);
        var ids = iniciales.Select(x => x.ReferenciaId).Where(x => x != null).Distinct().ToList();
        var historial = await _db.BitacoraIntermodular
            .Where(b => ids.Contains(b.ReferenciaId)
                        && (b.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular
                            || b.TipoOperacion == TipoOperacionBitacora.EstadoEnvioIntermodular
                            || b.TipoOperacion == TipoOperacionBitacora.AcuseEnvioIntermodular))
            .OrderBy(b => b.Fecha).ThenBy(b => b.BitacoraId)
            .ToListAsync(cancellationToken);

        return iniciales
            .Select(x => CrearRespuesta(x, historial.Where(h => h.ReferenciaId == x.ReferenciaId).ToList()))
            .Where(x => string.IsNullOrWhiteSpace(request.Estado)
                        || x.Estado.Equals(request.Estado.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    internal static EnvioIntermodularDto CrearRespuesta(BitacoraIntermodular inicial, IReadOnlyList<BitacoraIntermodular> historial)
    {
        var eventos = historial.Select(x => new EventoEnvioDto(
            x.TipoOperacion, x.EstadoEnvio, x.AcusePor, ContratoNormalizer.FormatearFechaHora(x.Fecha), x.Observaciones)).ToList();
        return new EnvioIntermodularDto(
            inicial.ReferenciaId ?? string.Empty,
            inicial.ModuloDestino,
            inicial.Observaciones ?? "ENVIO_INTERMODULAR",
            inicial.EstadoEnvio ?? EstadoEnvioIntermodular.Pendiente,
            inicial.Acuse,
            inicial.AcusePor,
            inicial.FechaAcuse is null ? null : ContratoNormalizer.FormatearFechaHora(inicial.FechaAcuse.Value),
            eventos);
    }
}

public sealed record ConsultarEnvioIntermodularQuery(string Folio) : IQuery<EnvioIntermodularDto>;
public sealed class ConsultarEnvioIntermodularHandler : IRequestHandler<ConsultarEnvioIntermodularQuery, EnvioIntermodularDto>
{
    private readonly IReadDbContext _db;
    public ConsultarEnvioIntermodularHandler(IReadDbContext db) => _db = db;
    public async Task<EnvioIntermodularDto> Handle(ConsultarEnvioIntermodularQuery request, CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var registros = await _db.BitacoraIntermodular
            .Where(b => b.ReferenciaId == folio
                        && (b.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular
                            || b.TipoOperacion == TipoOperacionBitacora.EstadoEnvioIntermodular
                            || b.TipoOperacion == TipoOperacionBitacora.AcuseEnvioIntermodular))
            .OrderBy(b => b.Fecha).ThenBy(b => b.BitacoraId)
            .ToListAsync(cancellationToken);
        var inicial = registros.FirstOrDefault(b => b.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular)
            ?? throw new NotFoundException("ENVIO_NO_ENCONTRADO", $"No existe el envío '{folio}'.");
        return ConsultarEnviosIntermodularesHandler.CrearRespuesta(inicial, registros);
    }
}

public sealed record MarcarEnvioEnTransitoCommand(string Folio, string Usuario, string? Observaciones = null)
    : ICommand<EnvioIntermodularDto>;
public sealed record RegistrarAcuseEnvioCommand(string Folio, string Usuario, string? Observaciones = null)
    : ICommand<EnvioIntermodularDto>;

public sealed class MarcarEnvioEnTransitoValidator : AbstractValidator<MarcarEnvioEnTransitoCommand>
{
    public MarcarEnvioEnTransitoValidator()
    {
        RuleFor(x => x.Folio).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Usuario).NotEmpty().MaximumLength(100);
    }
}

public sealed class RegistrarAcuseEnvioValidator : AbstractValidator<RegistrarAcuseEnvioCommand>
{
    public RegistrarAcuseEnvioValidator()
    {
        RuleFor(x => x.Folio).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Usuario).NotEmpty().MaximumLength(100);
    }
}

public sealed class MarcarEnvioEnTransitoHandler : IRequestHandler<MarcarEnvioEnTransitoCommand, EnvioIntermodularDto>
{
    private readonly IWriteDbContext _db;
    public MarcarEnvioEnTransitoHandler(IWriteDbContext db) => _db = db;
    public async Task<EnvioIntermodularDto> Handle(MarcarEnvioEnTransitoCommand request, CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var inicial = await _db.BitacoraIntermodular.FirstOrDefaultAsync(
            b => b.ModuloOrigen == "FAR" && b.ReferenciaId == folio && b.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular,
            cancellationToken) ?? throw new NotFoundException("ENVIO_NO_ENCONTRADO", $"No existe el envío '{folio}'.");
        if (inicial.EstadoEnvio == EstadoEnvioIntermodular.Entregado)
        {
            throw new BusinessRuleException("ENVIO_YA_ENTREGADO", "El envío ya cuenta con acuse de entrega.");
        }
        if (inicial.EstadoEnvio != EstadoEnvioIntermodular.EnTransito)
        {
            var ahora = DateTimeOffset.UtcNow;
            inicial.EstadoEnvio = EstadoEnvioIntermodular.EnTransito;
            inicial.FechaTransito = ahora;
            var evento = BitacoraHelper.Crear("FAR", inicial.ModuloDestino,
                TipoOperacionBitacora.EstadoEnvioIntermodular, folio,
                new { estado = EstadoEnvioIntermodular.EnTransito, usuario = request.Usuario.Trim(), fecha = ahora }, request.Observaciones);
            evento.EstadoEnvio = EstadoEnvioIntermodular.EnTransito;
            _db.BitacoraIntermodular.Add(evento);
            await _db.SaveChangesAsync(cancellationToken);
        }
        return await ObtenerRespuestaAsync(_db, folio, cancellationToken);
    }

    internal static async Task<EnvioIntermodularDto> ObtenerRespuestaAsync(IWriteDbContext db, string folio, CancellationToken ct)
    {
        var registros = await db.BitacoraIntermodular
            .Where(b => b.ReferenciaId == folio
                        && (b.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular
                            || b.TipoOperacion == TipoOperacionBitacora.EstadoEnvioIntermodular
                            || b.TipoOperacion == TipoOperacionBitacora.AcuseEnvioIntermodular))
            .OrderBy(b => b.Fecha).ThenBy(b => b.BitacoraId)
            .ToListAsync(ct);
        return ConsultarEnviosIntermodularesHandler.CrearRespuesta(
            registros.First(x => x.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular), registros);
    }
}

public sealed class RegistrarAcuseEnvioHandler : IRequestHandler<RegistrarAcuseEnvioCommand, EnvioIntermodularDto>
{
    private readonly IWriteDbContext _db;
    public RegistrarAcuseEnvioHandler(IWriteDbContext db) => _db = db;
    public async Task<EnvioIntermodularDto> Handle(RegistrarAcuseEnvioCommand request, CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var inicial = await _db.BitacoraIntermodular.FirstOrDefaultAsync(
            b => b.ModuloOrigen == "FAR" && b.ReferenciaId == folio && b.TipoOperacion == TipoOperacionBitacora.EnvioIntermodular,
            cancellationToken) ?? throw new NotFoundException("ENVIO_NO_ENCONTRADO", $"No existe el envío '{folio}'.");
        if (!inicial.Acuse)
        {
            if (inicial.EstadoEnvio != EstadoEnvioIntermodular.EnTransito)
            {
                throw new BusinessRuleException("ENVIO_NO_EN_TRANSITO", "El envío debe marcarse en tránsito antes de registrar su acuse.");
            }
            var ahora = DateTimeOffset.UtcNow;
            inicial.Acuse = true;
            inicial.AcusePor = request.Usuario.Trim();
            inicial.FechaAcuse = ahora;
            inicial.EstadoEnvio = EstadoEnvioIntermodular.Entregado;
            var evento = BitacoraHelper.Crear("FAR", inicial.ModuloDestino,
                TipoOperacionBitacora.AcuseEnvioIntermodular, folio,
                new { estado = EstadoEnvioIntermodular.Entregado, usuario = request.Usuario.Trim(), fecha = ahora }, request.Observaciones, acuse: true);
            evento.EstadoEnvio = EstadoEnvioIntermodular.Entregado;
            evento.AcusePor = request.Usuario.Trim();
            _db.BitacoraIntermodular.Add(evento);
            await _db.SaveChangesAsync(cancellationToken);
        }
        return await MarcarEnvioEnTransitoHandler.ObtenerRespuestaAsync(_db, folio, cancellationToken);
    }
}

public sealed record IniciarAuditoriaInventarioCommand(long AlmacenId, string? UbicacionFisica, string? CreadoPor)
    : ICommand<HojaAuditoriaInventarioDto>;
public sealed record RenglonHojaAuditoriaDto(
    long DetalleId, string ClaveMedicamento, string Denominacion, string NumeroLote, DateOnly FechaCaducidad,
    string? UbicacionFisica, int? CantidadFisica, int? Diferencia);
public sealed record HojaAuditoriaInventarioDto(string Folio, long AlmacenId, string Estado, IReadOnlyList<RenglonHojaAuditoriaDto> Renglones);

public sealed class IniciarAuditoriaInventarioValidator : AbstractValidator<IniciarAuditoriaInventarioCommand>
{
    public IniciarAuditoriaInventarioValidator()
    {
        RuleFor(x => x.AlmacenId).GreaterThan(0);
        RuleFor(x => x.UbicacionFisica).MaximumLength(100);
        RuleFor(x => x.CreadoPor).NotEmpty().MaximumLength(100);
    }
}

public sealed class IniciarAuditoriaInventarioHandler : IRequestHandler<IniciarAuditoriaInventarioCommand, HojaAuditoriaInventarioDto>
{
    private readonly IWriteDbContext _db;
    public IniciarAuditoriaInventarioHandler(IWriteDbContext db) => _db = db;
    public async Task<HojaAuditoriaInventarioDto> Handle(IniciarAuditoriaInventarioCommand request, CancellationToken cancellationToken)
    {
        var almacen = await _db.Almacenes.FirstOrDefaultAsync(a => a.AlmacenId == request.AlmacenId && a.Activo, cancellationToken)
            ?? throw new NotFoundException("ALMACEN_NO_ENCONTRADO", "No existe un almacén activo con ese identificador.");
        var ubicacionFiltro = string.IsNullOrWhiteSpace(request.UbicacionFisica) ? null : request.UbicacionFisica.Trim();
        var existencias = await _db.Existencias
            .Include(e => e.Lote).ThenInclude(l => l!.Medicamento)
            .Where(e => e.AlmacenId == almacen.AlmacenId
                        && (ubicacionFiltro == null || e.UbicacionFisica == ubicacionFiltro)
                        && e.Lote != null && e.Lote.Medicamento != null)
            .OrderBy(e => e.Lote!.Medicamento!.ClaveInstitucional).ThenBy(e => e.Lote!.FechaCaducidad)
            .ToListAsync(cancellationToken);
        if (existencias.Count == 0)
        {
            throw new BusinessRuleException("SIN_EXISTENCIAS_PARA_CONTEO", "No hay existencias en la ubicación seleccionada para generar la hoja ciega.");
        }

        var auditoria = new AuditoriaInventario
        {
            Folio = ContratoNormalizer.GenerarFolio("AUD"),
            AlmacenId = almacen.AlmacenId,
            UbicacionFisica = ubicacionFiltro,
            Estado = "ABIERTA",
            CreadoPor = request.CreadoPor!.Trim(),
            FechaInicio = DateTimeOffset.UtcNow
        };
        _db.AuditoriasInventario.Add(auditoria);
        await _db.SaveChangesAsync(cancellationToken);
        foreach (var existencia in existencias)
        {
            _db.DetallesAuditoriaInventario.Add(new DetalleAuditoriaInventario
            {
                AuditoriaId = auditoria.AuditoriaId,
                ExistenciaId = existencia.ExistenciaId,
                LoteId = existencia.LoteId,
                CantidadTeorica = existencia.CantidadExistente
            });
        }
        await _db.SaveChangesAsync(cancellationToken);
        var detalles = await _db.DetallesAuditoriaInventario
            .Include(d => d.Lote).ThenInclude(l => l!.Medicamento)
            .Include(d => d.Existencia)
            .Where(d => d.AuditoriaId == auditoria.AuditoriaId)
            .ToListAsync(cancellationToken);
        return Mapear(auditoria, detalles, revelarDiferencia: false);
    }

    internal static HojaAuditoriaInventarioDto Mapear(
        AuditoriaInventario auditoria, IReadOnlyList<DetalleAuditoriaInventario> detalles, bool revelarDiferencia) =>
        new(auditoria.Folio, auditoria.AlmacenId, auditoria.Estado,
            detalles.Select(d => new RenglonHojaAuditoriaDto(
                d.DetalleAuditoriaId,
                d.Lote?.Medicamento?.ClaveInstitucional ?? string.Empty,
                d.Lote?.Medicamento?.DenominacionGenerica ?? string.Empty,
                d.Lote?.NumeroLote ?? string.Empty,
                d.Lote?.FechaCaducidad ?? default,
                d.Existencia?.UbicacionFisica,
                d.CantidadFisica,
                revelarDiferencia ? d.Diferencia : null)).ToList());
}

public sealed record ConsultarHojaAuditoriaQuery(string Folio) : IQuery<HojaAuditoriaInventarioDto>;
public sealed class ConsultarHojaAuditoriaHandler : IRequestHandler<ConsultarHojaAuditoriaQuery, HojaAuditoriaInventarioDto>
{
    private readonly IReadDbContext _db;
    public ConsultarHojaAuditoriaHandler(IReadDbContext db) => _db = db;
    public async Task<HojaAuditoriaInventarioDto> Handle(ConsultarHojaAuditoriaQuery request, CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var auditoria = await _db.AuditoriasInventario.FirstOrDefaultAsync(a => a.Folio == folio, cancellationToken)
            ?? throw new NotFoundException("AUDITORIA_NO_ENCONTRADA", $"No existe la auditoría '{folio}'.");
        var detalles = await _db.DetallesAuditoriaInventario
            .Include(d => d.Lote).ThenInclude(l => l!.Medicamento)
            .Include(d => d.Existencia)
            .Where(d => d.AuditoriaId == auditoria.AuditoriaId)
            .OrderBy(d => d.DetalleAuditoriaId)
            .ToListAsync(cancellationToken);
        return IniciarAuditoriaInventarioHandler.Mapear(auditoria, detalles, auditoria.Estado == "CERRADA");
    }
}

public sealed record RegistrarConteoItem(long DetalleId, int CantidadFisica, string? Justificacion);
public sealed record RegistrarConteoInventarioCommand(string Folio, string? PersonalUuid, IReadOnlyList<RegistrarConteoItem> Conteos)
    : ICommand<HojaAuditoriaInventarioDto>;

public sealed class RegistrarConteoInventarioValidator : AbstractValidator<RegistrarConteoInventarioCommand>
{
    public RegistrarConteoInventarioValidator()
    {
        RuleFor(x => x.Folio).NotEmpty().MaximumLength(80);
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Conteos).NotEmpty();
        RuleForEach(x => x.Conteos).ChildRules(c => c.RuleFor(x => x.CantidadFisica).GreaterThanOrEqualTo(0));
    }
}

public sealed class RegistrarConteoInventarioHandler : IRequestHandler<RegistrarConteoInventarioCommand, HojaAuditoriaInventarioDto>
{
    private readonly IWriteDbContext _db;
    public RegistrarConteoInventarioHandler(IWriteDbContext db) => _db = db;
    public async Task<HojaAuditoriaInventarioDto> Handle(RegistrarConteoInventarioCommand request, CancellationToken cancellationToken)
    {
        var folio = request.Folio.Trim();
        var auditoria = await _db.AuditoriasInventario.FirstOrDefaultAsync(a => a.Folio == folio, cancellationToken)
            ?? throw new NotFoundException("AUDITORIA_NO_ENCONTRADA", $"No existe la auditoría '{folio}'.");
        var detalles = await _db.DetallesAuditoriaInventario
            .Include(d => d.Lote).ThenInclude(l => l!.Medicamento)
            .Include(d => d.Existencia)
            .Where(d => d.AuditoriaId == auditoria.AuditoriaId)
            .OrderBy(d => d.DetalleAuditoriaId)
            .ToListAsync(cancellationToken);
        if (auditoria.Estado == "CERRADA")
        {
            return IniciarAuditoriaInventarioHandler.Mapear(auditoria, detalles, revelarDiferencia: true);
        }
        if (request.Conteos.Select(x => x.DetalleId).Distinct().Count() != request.Conteos.Count)
        {
            throw new BusinessRuleException("CONTEO_DUPLICADO", "Cada renglón solo puede contarse una vez.");
        }
        var capturas = request.Conteos.ToDictionary(x => x.DetalleId);
        if (capturas.Count != detalles.Count
            || detalles.Any(d => !capturas.ContainsKey(d.DetalleAuditoriaId)))
        {
            throw new BusinessRuleException("CONTEO_INCOMPLETO", "Debe capturar una sola cantidad para cada renglón de la hoja ciega.");
        }
        foreach (var detalle in detalles)
        {
            if (detalle.Existencia is null || detalle.Existencia.CantidadExistente != detalle.CantidadTeorica)
            {
                throw new BusinessRuleException("INVENTARIO_MODIFICADO_DURANTE_CONTEO", "El inventario cambió después de abrir la hoja. Cancele la auditoría y genere un conteo nuevo.");
            }
            var captura = capturas[detalle.DetalleAuditoriaId];
            var diferencia = captura.CantidadFisica - detalle.CantidadTeorica;
            if (diferencia != 0 && string.IsNullOrWhiteSpace(captura.Justificacion))
            {
                throw new BusinessRuleException("JUSTIFICACION_REQUERIDA", "Cada diferencia física requiere una justificación.");
            }
        }

        var ahora = DateTimeOffset.UtcNow;
        await _db.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var detalle in detalles)
            {
                var captura = capturas[detalle.DetalleAuditoriaId];
                var diferencia = captura.CantidadFisica - detalle.CantidadTeorica;
                detalle.CantidadFisica = captura.CantidadFisica;
                detalle.Diferencia = diferencia;
                detalle.Justificacion = captura.Justificacion?.Trim();
                if (diferencia == 0) continue;
                detalle.Existencia!.CantidadExistente = captura.CantidadFisica;
                detalle.Existencia.FechaActualizacion = ahora;
                _db.MovimientosInventario.Add(new MovimientoInventario
                {
                    LoteId = detalle.LoteId,
                    AlmacenId = auditoria.AlmacenId,
                    TipoMovimiento = TipoMovimientoInventario.Ajuste,
                    Cantidad = Math.Abs(diferencia),
                    Motivo = $"Ajuste por auditoría física {folio}",
                    Referencia = folio,
                    Observaciones = $"Diferencia:{diferencia}; Usuario:{request.PersonalUuid!.Trim()}; Justificación:{captura.Justificacion!.Trim()}",
                    FechaMovimiento = ahora
                });
            }
            auditoria.Estado = "CERRADA";
            auditoria.FechaCierre = ahora;
            _db.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR", "SEG", TipoOperacionBitacora.AjusteInventarioFisico, folio,
                new { auditoria = folio, almacenId = auditoria.AlmacenId, ajustes = detalles.Count(x => x.Diferencia != 0), usuario = request.PersonalUuid!.Trim() },
                "Evento de auditoría pendiente de consulta por SEG-1."));
            await _db.SaveChangesAsync(ct);
        }, cancellationToken);
        return IniciarAuditoriaInventarioHandler.Mapear(auditoria, detalles, revelarDiferencia: true);
    }
}

public sealed record CrearTransferenciaInternaCommand(
    long LoteId, long AlmacenOrigenId, long AlmacenDestinoId, int Cantidad, string ReferenciaUnica, string? PersonalUuid)
    : ICommand<TransferenciaInternaDto>;
public sealed record TransferenciaInternaDto(string Folio, long LoteId, long AlmacenOrigenId, long AlmacenDestinoId, int Cantidad, bool EsRepetida);

public sealed class CrearTransferenciaInternaValidator : AbstractValidator<CrearTransferenciaInternaCommand>
{
    public CrearTransferenciaInternaValidator()
    {
        RuleFor(x => x.LoteId).GreaterThan(0);
        RuleFor(x => x.AlmacenOrigenId).GreaterThan(0);
        RuleFor(x => x.AlmacenDestinoId).GreaterThan(0).NotEqual(x => x.AlmacenOrigenId);
        RuleFor(x => x.Cantidad).GreaterThan(0);
        RuleFor(x => x.ReferenciaUnica).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100);
    }
}

public sealed class CrearTransferenciaInternaHandler : IRequestHandler<CrearTransferenciaInternaCommand, TransferenciaInternaDto>
{
    private readonly IWriteDbContext _db;
    public CrearTransferenciaInternaHandler(IWriteDbContext db) => _db = db;
    public async Task<TransferenciaInternaDto> Handle(CrearTransferenciaInternaCommand request, CancellationToken cancellationToken)
    {
        var referencia = request.ReferenciaUnica.Trim();
        var previa = await _db.BitacoraIntermodular.FirstOrDefaultAsync(
            b => b.TipoOperacion == TipoOperacionBitacora.TransferenciaInterna && b.ReferenciaId == referencia,
            cancellationToken);
        if (previa is not null)
        {
            using var json = JsonDocument.Parse(previa.Detalle ?? "{}");
            var root = json.RootElement;
            var previoLoteId = root.GetProperty("loteId").GetInt64();
            var previoOrigen = root.GetProperty("origen").GetInt64();
            var previoDestino = root.GetProperty("destino").GetInt64();
            var previaCantidad = root.GetProperty("cantidad").GetInt32();
            if (previoLoteId != request.LoteId || previoOrigen != request.AlmacenOrigenId
                || previoDestino != request.AlmacenDestinoId || previaCantidad != request.Cantidad)
                throw new BusinessRuleException("REFERENCIA_TRANSFERENCIA_REUTILIZADA", "La referencia ya se usó con datos distintos.");
            return new TransferenciaInternaDto(
                root.TryGetProperty("folio", out var f) ? f.GetString() ?? referencia : referencia,
                previoLoteId, previoOrigen, previoDestino, previaCantidad, true);
        }
        var lote = await _db.Lotes.FirstOrDefaultAsync(l => l.LoteId == request.LoteId, cancellationToken)
            ?? throw new NotFoundException("LOTE_NO_ENCONTRADO", "No existe el lote indicado.");
        if (lote.Estado != EstadoLote.Activo || lote.FechaCaducidad < DateOnly.FromDateTime(DateTime.Today))
            throw new BusinessRuleException("LOTE_NO_TRANSFERIBLE", "El lote está bloqueado, retirado o caducado.");
        var origen = await _db.Almacenes.FirstOrDefaultAsync(a => a.AlmacenId == request.AlmacenOrigenId && a.Activo, cancellationToken)
            ?? throw new NotFoundException("ALMACEN_ORIGEN_NO_ENCONTRADO", "No existe un almacén de origen activo.");
        var destino = await _db.Almacenes.FirstOrDefaultAsync(a => a.AlmacenId == request.AlmacenDestinoId && a.Activo, cancellationToken)
            ?? throw new NotFoundException("ALMACEN_DESTINO_NO_ENCONTRADO", "No existe un almacén de destino activo.");
        var existenciaOrigen = await _db.Existencias.FirstOrDefaultAsync(
            e => e.LoteId == lote.LoteId && e.AlmacenId == origen.AlmacenId, cancellationToken)
            ?? throw new BusinessRuleException("EXISTENCIA_ORIGEN_NO_ENCONTRADA", "El lote no tiene existencia en el almacén de origen.");
        if (existenciaOrigen.CantidadDisponible < request.Cantidad)
            throw new BusinessRuleException("STOCK_INSUFICIENTE", "La existencia disponible no alcanza para completar el traspaso.");
        var ahora = DateTimeOffset.UtcNow;
        var folio = ContratoNormalizer.GenerarFolio("TRF");
        await _db.ExecuteInTransactionAsync(async ct =>
        {
            existenciaOrigen.CantidadExistente -= request.Cantidad;
            existenciaOrigen.FechaActualizacion = ahora;
            var existenciaDestino = await _db.Existencias.FirstOrDefaultAsync(
                e => e.LoteId == lote.LoteId && e.AlmacenId == destino.AlmacenId, ct);
            if (existenciaDestino is null)
            {
                existenciaDestino = new Existencia
                {
                    LoteId = lote.LoteId, AlmacenId = destino.AlmacenId, CantidadExistente = request.Cantidad,
                    CantidadReservada = 0, CantidadMinima = 0, UbicacionFisica = destino.Ubicacion, FechaActualizacion = ahora
                };
                _db.Existencias.Add(existenciaDestino);
            }
            else
            {
                existenciaDestino.CantidadExistente += request.Cantidad;
                existenciaDestino.FechaActualizacion = ahora;
            }
            _db.MovimientosInventario.AddRange(
                new MovimientoInventario
                {
                    LoteId = lote.LoteId, AlmacenId = origen.AlmacenId, TipoMovimiento = TipoMovimientoInventario.Transferencia,
                    Cantidad = request.Cantidad, Motivo = $"Traspaso interno a {destino.Nombre}", Referencia = folio,
                    Observaciones = $"ORIGEN:{origen.AlmacenId};Usuario:{request.PersonalUuid!.Trim()}", FechaMovimiento = ahora
                },
                new MovimientoInventario
                {
                    LoteId = lote.LoteId, AlmacenId = destino.AlmacenId, TipoMovimiento = TipoMovimientoInventario.Transferencia,
                    Cantidad = request.Cantidad, Motivo = $"Traspaso interno desde {origen.Nombre}", Referencia = folio,
                    Observaciones = $"DESTINO:{destino.AlmacenId};Usuario:{request.PersonalUuid!.Trim()}", FechaMovimiento = ahora
                });
            _db.BitacoraIntermodular.Add(BitacoraHelper.Crear("FAR", "FAR", TipoOperacionBitacora.TransferenciaInterna, referencia,
                new { folio, loteId = lote.LoteId, origen = origen.AlmacenId, destino = destino.AlmacenId, request.Cantidad, usuario = request.PersonalUuid!.Trim() }));
            await _db.SaveChangesAsync(ct);
        }, cancellationToken);
        return new TransferenciaInternaDto(folio, lote.LoteId, origen.AlmacenId, destino.AlmacenId, request.Cantidad, false);
    }
}

public sealed record PartidaConsumoCarro(string ClaveMedicamento, int Cantidad);
public sealed record RegistrarConsumoCarroCommand(
    long AlmacenDestinoId, string ReferenciaConsumo, string? PersonalUuid, IReadOnlyList<PartidaConsumoCarro> Partidas)
    : ICommand<ReposicionCarroDto>;
public sealed record ReposicionCarroDto(string FolioConsumo, string FolioReposicion, string Estado, bool EsRepetida);

public sealed class RegistrarConsumoCarroValidator : AbstractValidator<RegistrarConsumoCarroCommand>
{
    public RegistrarConsumoCarroValidator()
    {
        RuleFor(x => x.AlmacenDestinoId).GreaterThan(0);
        RuleFor(x => x.ReferenciaConsumo).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Partidas).NotEmpty();
        RuleForEach(x => x.Partidas).ChildRules(p =>
        {
            p.RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida);
            p.RuleFor(x => x.Cantidad).GreaterThan(0);
        });
    }
}

public sealed class RegistrarConsumoCarroHandler : IRequestHandler<RegistrarConsumoCarroCommand, ReposicionCarroDto>
{
    private readonly IWriteDbContext _db;
    public RegistrarConsumoCarroHandler(IWriteDbContext db) => _db = db;
    public async Task<ReposicionCarroDto> Handle(RegistrarConsumoCarroCommand request, CancellationToken cancellationToken)
    {
        var referencia = request.ReferenciaConsumo.Trim();
        var previa = await _db.BitacoraIntermodular.FirstOrDefaultAsync(
            b => b.TipoOperacion == TipoOperacionBitacora.ConsumoCarroRojo && b.ReferenciaId == referencia, cancellationToken);
        if (previa is not null)
        {
            using var json = JsonDocument.Parse(previa.Detalle ?? "{}");
            var folioPrevio = json.RootElement.TryGetProperty("folioReposicion", out var field) ? field.GetString() ?? string.Empty : string.Empty;
            return new ReposicionCarroDto(referencia, folioPrevio, "RECIBIDO", true);
        }
        var destino = await _db.Almacenes.FirstOrDefaultAsync(a => a.AlmacenId == request.AlmacenDestinoId && a.Activo, cancellationToken)
            ?? throw new NotFoundException("ALMACEN_DESTINO_NO_ENCONTRADO", "No existe un subalmacén activo para reponer.");
        if (!destino.Tipo.Equals("SUBALMACEN", StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException("DESTINO_NO_ES_SUBALMACEN", "La reposición de carros y botiquines requiere un subalmacén.");
        var partidasAgrupadas = request.Partidas
            .GroupBy(x => ContratoNormalizer.NormalizarClave(x.ClaveMedicamento))
            .Select(g => new PartidaConsumoCarro(g.Key, g.Sum(x => x.Cantidad)))
            .ToList();
        var claves = partidasAgrupadas.Select(x => x.ClaveMedicamento).Distinct().ToList();
        var meds = await _db.Medicamentos.Where(m => claves.Contains(m.ClaveInstitucional) && m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);
        if (meds.Count != claves.Count) throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", "Una o más claves no existen o están inactivas.");
        var centrales = await _db.Almacenes.Where(a => a.Tipo == "CENTRAL" && a.Activo).Select(a => a.AlmacenId).ToListAsync(cancellationToken);
        if (centrales.Count == 0) throw new BusinessRuleException("ALMACEN_CENTRAL_NO_CONFIGURADO", "No hay un almacén central activo.");

        var movimientosConsumo = new List<(Existencia Existencia, Lote Lote, int Cantidad)>();
        var reposiciones = new List<(Existencia Origen, Lote Lote, int Cantidad, Medicamento Medicamento)>();
        foreach (var partida in partidasAgrupadas)
        {
            var clave = ContratoNormalizer.NormalizarClave(partida.ClaveMedicamento);
            var med = meds[clave];
            var local = await _db.Existencias.Include(e => e.Lote)
                .Where(e => e.AlmacenId == destino.AlmacenId && e.Lote != null && e.Lote.MedicamentoId == med.MedicamentoId
                            && e.Lote.Estado == EstadoLote.Activo && e.Lote.FechaCaducidad >= DateOnly.FromDateTime(DateTime.Today)
                            && e.CantidadExistente > e.CantidadReservada)
                .OrderBy(e => e.Lote!.FechaCaducidad).ThenBy(e => e.ExistenciaId)
                .ToListAsync(cancellationToken);
            var restanteConsumo = partida.Cantidad;
            foreach (var existencia in local)
            {
                if (restanteConsumo == 0) break;
                var cantidad = Math.Min(existencia.CantidadDisponible, restanteConsumo);
                movimientosConsumo.Add((existencia, existencia.Lote!, cantidad));
                restanteConsumo -= cantidad;
            }
            if (restanteConsumo > 0)
                throw new BusinessRuleException("CONSUMO_SUPERA_EXISTENCIA", $"El consumo de '{clave}' supera el saldo disponible del subalmacén.");

            var central = await _db.Existencias.Include(e => e.Lote)
                .Where(e => centrales.Contains(e.AlmacenId) && e.Lote != null && e.Lote.MedicamentoId == med.MedicamentoId
                            && e.Lote.Estado == EstadoLote.Activo && e.Lote.FechaCaducidad >= DateOnly.FromDateTime(DateTime.Today)
                            && e.CantidadExistente > e.CantidadReservada)
                .OrderBy(e => e.Lote!.FechaCaducidad).ThenBy(e => e.ExistenciaId)
                .ToListAsync(cancellationToken);
            var restanteReposicion = partida.Cantidad;
            foreach (var existencia in central)
            {
                if (restanteReposicion == 0) break;
                var yaAsignado = reposiciones.Where(x => x.Origen.ExistenciaId == existencia.ExistenciaId).Sum(x => x.Cantidad);
                var cantidad = Math.Min(Math.Max(0, existencia.CantidadDisponible - yaAsignado), restanteReposicion);
                if (cantidad == 0) continue;
                reposiciones.Add((existencia, existencia.Lote!, cantidad, med));
                restanteReposicion -= cantidad;
            }
            if (restanteReposicion > 0)
                throw new BusinessRuleException("STOCK_CENTRAL_INSUFICIENTE", $"No hay stock central suficiente para reponer '{clave}'.");
        }

        var ahora = DateTimeOffset.UtcNow;
        var folio = ContratoNormalizer.GenerarFolio("RCR");
        await _db.ExecuteInTransactionAsync(async ct =>
        {
            foreach (var (existencia, lote, cantidad) in movimientosConsumo)
            {
                existencia.CantidadExistente -= cantidad;
                existencia.FechaActualizacion = ahora;
                _db.MovimientosInventario.Add(new MovimientoInventario
                {
                    LoteId = lote.LoteId, AlmacenId = destino.AlmacenId, TipoMovimiento = TipoMovimientoInventario.Salida,
                    Cantidad = cantidad, Motivo = $"Consumo registrado en {destino.Nombre}", Referencia = referencia,
                    Observaciones = $"Usuario:{request.PersonalUuid!.Trim()}", FechaMovimiento = ahora
                });
            }
            var despacho = new Despacho
            {
                TipoDespacho = destino.Nombre.Contains("quirófano", StringComparison.OrdinalIgnoreCase)
                    || destino.Nombre.Contains("botiqu", StringComparison.OrdinalIgnoreCase) ? "BOTIQUIN" : TipoDespachoHospitalario.CarroRojo,
                Destino = destino.Nombre,
                ReferenciaExterna = referencia,
                SolicitadoPor = request.PersonalUuid!.Trim(),
                Estado = EstadoDespacho.Recibido,
                FechaSolicitud = ahora,
                FechaEntrega = ahora,
                RecibidoPor = request.PersonalUuid.Trim(),
                Observaciones = $"{ContratoNormalizer.ConstruirMarcaFolio(folio)} Reposición automática tras consumo {referencia}."
            };
            _db.Despachos.Add(despacho);
            await _db.SaveChangesAsync(ct);
            foreach (var (origen, lote, cantidad, med) in reposiciones)
            {
                origen.CantidadExistente -= cantidad;
                origen.FechaActualizacion = ahora;
                var entrada = await _db.Existencias.FirstOrDefaultAsync(
                    e => e.LoteId == lote.LoteId && e.AlmacenId == destino.AlmacenId, ct);
                if (entrada is null)
                {
                    entrada = new Existencia
                    {
                        LoteId = lote.LoteId, AlmacenId = destino.AlmacenId, CantidadExistente = cantidad,
                        CantidadReservada = 0, CantidadMinima = 0, UbicacionFisica = destino.Ubicacion, FechaActualizacion = ahora
                    };
                    _db.Existencias.Add(entrada);
                }
                else
                {
                    entrada.CantidadExistente += cantidad;
                    entrada.FechaActualizacion = ahora;
                }
                _db.MovimientosInventario.AddRange(
                    new MovimientoInventario
                    {
                        LoteId = lote.LoteId, AlmacenId = origen.AlmacenId, TipoMovimiento = TipoMovimientoInventario.Transferencia,
                        Cantidad = cantidad, Motivo = $"Reposición interna de {destino.Nombre}", Referencia = folio,
                        Observaciones = $"ORIGEN;Usuario:{request.PersonalUuid!.Trim()}", FechaMovimiento = ahora
                    },
                    new MovimientoInventario
                    {
                        LoteId = lote.LoteId, AlmacenId = destino.AlmacenId, TipoMovimiento = TipoMovimientoInventario.Transferencia,
                        Cantidad = cantidad, Motivo = $"Reposición interna desde Farmacia Central", Referencia = folio,
                        Observaciones = $"DESTINO;Usuario:{request.PersonalUuid!.Trim()}", FechaMovimiento = ahora
                    });
                _db.DetallesDespacho.Add(new DetalleDespacho
                {
                    DespachoId = despacho.DespachoId, MedicamentoId = med.MedicamentoId,
                    LoteId = lote.LoteId, AlmacenId = destino.AlmacenId, Cantidad = cantidad,
                    Observaciones = $"Reposición del consumo {referencia}"
                });
            }
            _db.BitacoraIntermodular.Add(BitacoraHelper.Crear("FAR", "FAR", TipoOperacionBitacora.ConsumoCarroRojo, referencia,
                new { referenciaConsumo = referencia, folioReposicion = folio, almacenId = destino.AlmacenId, usuario = request.PersonalUuid!.Trim() }));
            await _db.SaveChangesAsync(ct);
        }, cancellationToken);
        return new ReposicionCarroDto(referencia, folio, "RECIBIDO", false);
    }
}

public sealed record AlertaCaducidadSubalmacenDto(
    long AlmacenId, string Almacen, long MedicamentoId, string ClaveMedicamento, string NombreMedicamento,
    string NumeroLote, DateOnly FechaCaducidad, int Cantidad, int DiasRestantes, string Estado);
public sealed record ConsultarCaducidadSubalmacenesQuery(int Dias = 30)
    : IQuery<IReadOnlyList<AlertaCaducidadSubalmacenDto>>;
public sealed class ConsultarCaducidadSubalmacenesValidator : AbstractValidator<ConsultarCaducidadSubalmacenesQuery>
{
    public ConsultarCaducidadSubalmacenesValidator() => RuleFor(x => x.Dias).InclusiveBetween(1, 365);
}
public sealed class ConsultarCaducidadSubalmacenesHandler : IRequestHandler<ConsultarCaducidadSubalmacenesQuery, IReadOnlyList<AlertaCaducidadSubalmacenDto>>
{
    private readonly IReadDbContext _db;
    public ConsultarCaducidadSubalmacenesHandler(IReadDbContext db) => _db = db;
    public async Task<IReadOnlyList<AlertaCaducidadSubalmacenDto>> Handle(ConsultarCaducidadSubalmacenesQuery request, CancellationToken cancellationToken)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var limite = hoy.AddDays(request.Dias);
        var filas = await (from e in _db.Existencias
                           join l in _db.Lotes on e.LoteId equals l.LoteId
                           join m in _db.Medicamentos on l.MedicamentoId equals m.MedicamentoId
                           join a in _db.Almacenes on e.AlmacenId equals a.AlmacenId
                           where a.Tipo == "SUBALMACEN" && a.Activo && e.CantidadExistente > 0
                                 && l.Estado == EstadoLote.Activo && l.FechaCaducidad <= limite
                           orderby l.FechaCaducidad, a.Nombre, m.ClaveInstitucional
                           select new { e, l, m, a }).ToListAsync(cancellationToken);
        return filas.Select(x => new AlertaCaducidadSubalmacenDto(
            x.a.AlmacenId, x.a.Nombre, x.m.MedicamentoId, x.m.ClaveInstitucional, x.m.DenominacionGenerica,
            x.l.NumeroLote, x.l.FechaCaducidad, x.e.CantidadExistente,
            x.l.FechaCaducidad.DayNumber - hoy.DayNumber,
            x.l.FechaCaducidad < hoy ? "VENCIDO" : "PROXIMO_A_CADUCAR")).ToList();
    }
}
