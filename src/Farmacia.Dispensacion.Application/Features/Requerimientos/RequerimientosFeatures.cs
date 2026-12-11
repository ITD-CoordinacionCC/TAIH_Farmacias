using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Application.Features.Despachos;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.Requerimientos;

public sealed record RequerimientoResponse(
    string FolioRequerimiento,
    string Origen,
    string ModuloDestino,
    string Prioridad,
    string Estado,
    string? ClaveMedicamento,
    int? Cantidad,
    string Motivo,
    string? Referencia,
    string? FolioExterno,
    string FechaRegistro,
    string FechaActualizacion,
    IReadOnlyList<HistorialRequerimientoItem> Historial,
    bool EsRepetida = false);

internal static class RequerimientoMapper
{
    public static RequerimientoResponse ARespuesta(BitacoraIntermodular registro, DetalleRequerimiento detalle, bool esRepetida = false) =>
        new(
            detalle.FolioRequerimiento,
            detalle.Origen,
            registro.ModuloDestino,
            detalle.Prioridad,
            detalle.Estado,
            detalle.ClaveMedicamento,
            detalle.Cantidad,
            detalle.Motivo,
            detalle.Referencia,
            detalle.FolioExterno,
            ContratoNormalizer.FormatearFechaHora(registro.Fecha),
            detalle.Historial.Count > 0 ? detalle.Historial[^1].Fecha : ContratoNormalizer.FormatearFechaHora(registro.Fecha),
            detalle.Historial,
            esRepetida);
}

public sealed record ConsolidacionRequerimientosResponse(
    int StockMinimo,
    int ValesPendientes,
    int DatosClinicos,
    IReadOnlyList<string> FoliosNuevos);

/// <summary>
/// Command del proceso automático (CDU-21): consolida lo que Farmacia debe pedir por stock mínimo crítico,
/// vales sin surtir y datos clínicos faltantes. Los requerimientos por baja técnica se registran al dar la baja.
/// </summary>
public sealed record ConsolidarRequerimientosCommand : ICommand<ConsolidacionRequerimientosResponse>;

public sealed class ConsolidarRequerimientosHandler
    : IRequestHandler<ConsolidarRequerimientosCommand, ConsolidacionRequerimientosResponse>
{
    private const string Sistema = "SISTEMA";

    private static readonly IReadOnlySet<string> EstadosRecetaCerrados = new HashSet<string>
    {
        EstadoReceta.Entregada, EstadoReceta.Cancelada, EstadoReceta.Rechazada, EstadoReceta.Vencida
    };

    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;

    public ConsolidarRequerimientosHandler(IWriteDbContext writeDb, IAlmacenClient almacenClient)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
    }

    public async Task<ConsolidacionRequerimientosResponse> Handle(
        ConsolidarRequerimientosCommand request,
        CancellationToken cancellationToken)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);

        // Requerimientos abiertos para no duplicar: (origen, clave) o (origen, referencia).
        var abiertos = (await _writeDb.BitacoraIntermodular
                .Where(b => b.ModuloOrigen == "FAR" && RequerimientosHelper.TiposOperacion.Contains(b.TipoOperacion))
                .ToListAsync(cancellationToken))
            .Select(RequerimientosHelper.Leer)
            .Where(d => !EstadoRequerimiento.Finales.Contains(d.Estado))
            .Select(d => $"{d.Origen}|{d.ClaveMedicamento ?? d.Referencia}")
            .ToHashSet();

        var nuevos = new List<BitacoraIntermodular>();
        int stock = 0, vales = 0, datos = 0;

        // 1. Stock mínimo crítico: disponible (lotes ACTIVO y vigentes) menor o igual al mínimo configurado.
        var existencias = await _writeDb.Existencias
            .Where(e => e.Lote != null && e.Lote.Medicamento != null && e.Lote.Medicamento.Activo)
            .Select(e => new
            {
                e.Lote!.Medicamento!.ClaveInstitucional,
                e.Lote.Estado,
                e.Lote.FechaCaducidad,
                e.CantidadExistente,
                e.CantidadReservada,
                e.CantidadMinima
            })
            .ToListAsync(cancellationToken);

        foreach (var med in existencias.GroupBy(e => e.ClaveInstitucional))
        {
            var minimo = med.Sum(e => e.CantidadMinima);
            var disponible = med
                .Where(e => e.Estado == EstadoLote.Activo && e.FechaCaducidad >= hoy)
                .Sum(e => Math.Max(0, e.CantidadExistente - e.CantidadReservada));

            if (minimo <= 0 || disponible > minimo || !abiertos.Add($"{OrigenRequerimiento.StockMinimo}|{med.Key}"))
            {
                continue;
            }

            nuevos.Add(RequerimientosHelper.Crear(
                OrigenRequerimiento.StockMinimo,
                "ALM",
                med.Key,
                Math.Max(2 * minimo - disponible, minimo),
                disponible == 0 ? PrioridadRequerimiento.Urgente : PrioridadRequerimiento.Alta,
                $"Stock mínimo crítico: {disponible} disponibles contra un mínimo de {minimo}.",
                null,
                Sistema,
                new { disponible, minimo }));
            stock++;
        }

        // 2. Vales sin surtir: piezas pendientes de vales vigentes, por medicamento.
        var valesPendientes = await (
                from v in _writeDb.Vales
                join d in _writeDb.DetallesReceta on v.DetalleRecetaId equals d.DetalleRecetaId
                join m in _writeDb.Medicamentos on d.MedicamentoId equals m.MedicamentoId
                where v.Estado == EstadoVale.Pendiente && v.FechaVigencia >= hoy
                select new { m.ClaveInstitucional, v.Folio, v.CantidadPendiente })
            .ToListAsync(cancellationToken);

        foreach (var med in valesPendientes.GroupBy(v => v.ClaveInstitucional))
        {
            if (!abiertos.Add($"{OrigenRequerimiento.ValePendiente}|{med.Key}"))
            {
                continue;
            }

            nuevos.Add(RequerimientosHelper.Crear(
                OrigenRequerimiento.ValePendiente,
                "ALM",
                med.Key,
                med.Sum(v => v.CantidadPendiente),
                PrioridadRequerimiento.Alta,
                $"Vales sin surtir: {med.Count()} vale(s) pendiente(s).",
                null,
                Sistema,
                new { vales = med.Select(v => v.Folio).ToList() }));
            vales++;
        }

        // 3. Datos clínicos faltantes: recetas abiertas sin médico prescriptor o sin alergias validadas.
        var recetas = await _writeDb.Recetas
            .Where(r => r.Observaciones != null
                        && (r.Observaciones.Contains("MedicoRef:NO_PROPORCIONADO") || r.Observaciones.Contains("[ALERGIAS:NO_VALIDADAS]")))
            .Select(r => new { r.Folio, r.Estado, r.Observaciones })
            .ToListAsync(cancellationToken);

        foreach (var receta in recetas.Where(r => !EstadosRecetaCerrados.Contains(r.Estado)))
        {
            var marcaReferencia = CrearDespachoHospitalarioHandler.ExtraerMarca(receta.Observaciones, "[REF:");
            var separador = marcaReferencia?.IndexOf(':') ?? -1;
            var modulo = separador > 0 ? marcaReferencia![..separador] : null;
            var folioOrigen = separador > 0 ? marcaReferencia![(separador + 1)..] : null;

            if (modulo is null || !DestinoRequerimiento.Valores.Contains(modulo)
                || !abiertos.Add($"{OrigenRequerimiento.DatosClinicos}|{receta.Folio}"))
            {
                continue;
            }

            var faltantes = new List<string>();
            if (receta.Observaciones!.Contains("MedicoRef:NO_PROPORCIONADO"))
            {
                faltantes.Add("personalUuid del médico prescriptor");
            }

            var sinAlergias = receta.Observaciones.Contains("[ALERGIAS:NO_VALIDADAS]");
            if (sinAlergias)
            {
                faltantes.Add("validación de alergias en el expediente");
            }

            nuevos.Add(RequerimientosHelper.Crear(
                OrigenRequerimiento.DatosClinicos,
                modulo,
                null,
                null,
                sinAlergias ? PrioridadRequerimiento.Alta : PrioridadRequerimiento.Normal,
                $"Datos clínicos faltantes en la receta {receta.Folio}: {string.Join(" y ", faltantes)}.",
                receta.Folio,
                Sistema,
                new { folioReferencia = folioOrigen, faltantes }));
            datos++;
        }

        if (nuevos.Count > 0)
        {
            _writeDb.BitacoraIntermodular.AddRange(nuevos);
            await _writeDb.SaveChangesAsync(cancellationToken);
        }

        // CDU-23: el ciclo envía las solicitudes nuevas y reintenta las que quedaron pendientes
        // cuando Almacén estaba simulado o fuera de línea.
        var registrosAlm = await _writeDb.BitacoraIntermodular
            .Where(b => b.ModuloOrigen == "FAR" && b.ModuloDestino == "ALM"
                        && RequerimientosHelper.TiposOperacion.Contains(b.TipoOperacion))
            .ToListAsync(cancellationToken);
        foreach (var registro in registrosAlm)
        {
            var detalle = RequerimientosHelper.Leer(registro);
            if (detalle.Estado != EstadoRequerimiento.Pendiente || detalle.FolioExterno is not null
                || detalle.Origen is not (OrigenRequerimiento.StockMinimo or OrigenRequerimiento.ValePendiente)
                || detalle.ClaveMedicamento is null || detalle.Cantidad is not > 0)
            {
                continue;
            }
            var resurtido = await _almacenClient.SolicitarResurtidoAsync(
                detalle.ClaveMedicamento,
                detalle.Cantidad.Value,
                detalle.FolioRequerimiento,
                detalle.Prioridad == PrioridadRequerimiento.Urgente ? "URGENTE" : "NORMAL",
                cancellationToken);
            if (!resurtido.ModuloDisponible || string.IsNullOrWhiteSpace(resurtido.FolioRequisicion))
            {
                RequerimientosHelper.AgregarNota(registro, detalle, Sistema,
                    "Solicitud automática pendiente de enlace con Almacén; se reintentará en el siguiente ciclo.");
            }
            else if (resurtido.Estado == "RECHAZADA")
            {
                RequerimientosHelper.CambiarEstado(registro, detalle, EstadoRequerimiento.Rechazado,
                    Sistema, "Almacén rechazó la solicitud automática.");
            }
            else
            {
                RequerimientosHelper.CambiarEstado(registro, detalle, EstadoRequerimiento.Enviado,
                    Sistema, $"Solicitud automática enviada a Almacén: {resurtido.FolioRequisicion}.", resurtido.FolioRequisicion);
            }
        }
        await _writeDb.SaveChangesAsync(cancellationToken);

        return new ConsolidacionRequerimientosResponse(stock, vales, datos, nuevos.Select(n => n.ReferenciaId!).ToList());
    }
}

/// <summary>
/// Query interna (CDU-21): bitácora de requerimientos con filtros por módulo destino, estado, prioridad y origen.
/// </summary>
public sealed record ConsultarRequerimientosQuery(
    string? ModuloDestino,
    string? Estado,
    string? Prioridad,
    string? Origen) : IQuery<IReadOnlyList<RequerimientoResponse>>;

public sealed class ConsultarRequerimientosValidator : AbstractValidator<ConsultarRequerimientosQuery>
{
    public ConsultarRequerimientosValidator()
    {
        RuleFor(x => x.ModuloDestino)
            .Must(m => m is null || DestinoRequerimiento.Valores.Contains(ContratoNormalizer.NormalizarModulo(m)))
            .WithMessage("moduloDestino debe ser ALM, CE, HOS, QX o URG.");
        RuleFor(x => x.Estado)
            .Must(e => e is null || EstadoRequerimiento.Valores.Contains(e.Trim().ToUpperInvariant()))
            .WithMessage("estado no es válido.");
        RuleFor(x => x.Prioridad)
            .Must(p => p is null || PrioridadRequerimiento.Valores.Contains(p.Trim().ToUpperInvariant()))
            .WithMessage("prioridad debe ser BAJA, NORMAL, ALTA o URGENTE.");
        RuleFor(x => x.Origen)
            .Must(o => o is null || OrigenRequerimiento.Valores.Contains(o.Trim().ToUpperInvariant()))
            .WithMessage("origen debe ser BAJA_TECNICA, STOCK_MINIMO, VALE_PENDIENTE o DATOS_CLINICOS.");
    }
}

public sealed class ConsultarRequerimientosHandler
    : IRequestHandler<ConsultarRequerimientosQuery, IReadOnlyList<RequerimientoResponse>>
{
    private readonly IReadDbContext _readDb;

    public ConsultarRequerimientosHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<RequerimientoResponse>> Handle(
        ConsultarRequerimientosQuery request,
        CancellationToken cancellationToken)
    {
        var query = _readDb.BitacoraIntermodular
            .Where(b => b.ModuloOrigen == "FAR" && RequerimientosHelper.TiposOperacion.Contains(b.TipoOperacion));

        if (!string.IsNullOrWhiteSpace(request.ModuloDestino))
        {
            var modulo = ContratoNormalizer.NormalizarModulo(request.ModuloDestino);
            query = query.Where(b => b.ModuloDestino == modulo);
        }

        var registros = await query.OrderByDescending(b => b.Fecha).ToListAsync(cancellationToken);
        var estado = request.Estado?.Trim().ToUpperInvariant();
        var prioridad = request.Prioridad?.Trim().ToUpperInvariant();
        var origen = request.Origen?.Trim().ToUpperInvariant();

        return registros
            .Select(r => (Registro: r, Detalle: RequerimientosHelper.Leer(r)))
            .Where(x => estado is null || x.Detalle.Estado == estado)
            .Where(x => prioridad is null || x.Detalle.Prioridad == prioridad)
            .Where(x => origen is null || x.Detalle.Origen == origen)
            .Select(x => RequerimientoMapper.ARespuesta(x.Registro, x.Detalle))
            .ToList();
    }
}

/// <summary>
/// Query interna (CDU-21): un requerimiento con su historial de atención.
/// </summary>
public sealed record ConsultarRequerimientoQuery(string FolioRequerimiento) : IQuery<RequerimientoResponse>;

public sealed class ConsultarRequerimientoValidator : AbstractValidator<ConsultarRequerimientoQuery>
{
    public ConsultarRequerimientoValidator()
    {
        RuleFor(x => x.FolioRequerimiento).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConsultarRequerimientoHandler : IRequestHandler<ConsultarRequerimientoQuery, RequerimientoResponse>
{
    private readonly IReadDbContext _readDb;

    public ConsultarRequerimientoHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<RequerimientoResponse> Handle(ConsultarRequerimientoQuery request, CancellationToken cancellationToken)
    {
        var folio = request.FolioRequerimiento.Trim();
        var registro = await _readDb.BitacoraIntermodular
            .FirstOrDefaultAsync(b => b.ReferenciaId == folio && RequerimientosHelper.TiposOperacion.Contains(b.TipoOperacion), cancellationToken)
            ?? throw new NotFoundException("REQUERIMIENTO_NO_ENCONTRADO", $"No existe un requerimiento con folio '{folio}'.");

        return RequerimientoMapper.ARespuesta(registro, RequerimientosHelper.Leer(registro));
    }
}

/// <summary>
/// Command interno (CDU-21): actualiza el estado de atención de un requerimiento hasta su cumplimiento.
/// </summary>
public sealed record ActualizarEstadoRequerimientoCommand(
    string FolioRequerimiento,
    string Estado,
    string? PersonalUuid,
    string? Observaciones) : ICommand<RequerimientoResponse>;

public sealed class ActualizarEstadoRequerimientoValidator : AbstractValidator<ActualizarEstadoRequerimientoCommand>
{
    public ActualizarEstadoRequerimientoValidator()
    {
        RuleFor(x => x.FolioRequerimiento).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Estado).NotEmpty()
            .Must(e => e is not null && EstadoRequerimiento.Asignables.Contains(e.Trim().ToUpperInvariant()))
            .WithMessage("estado debe ser ENVIADO, EN_PROCESO, ATENDIDO o CANCELADO.");
        RuleFor(x => x.PersonalUuid).MaximumLength(100);
        RuleFor(x => x.Observaciones).MaximumLength(1000);
    }
}

public sealed class ActualizarEstadoRequerimientoHandler
    : IRequestHandler<ActualizarEstadoRequerimientoCommand, RequerimientoResponse>
{
    private readonly IWriteDbContext _writeDb;

    public ActualizarEstadoRequerimientoHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<RequerimientoResponse> Handle(ActualizarEstadoRequerimientoCommand request, CancellationToken cancellationToken)
    {
        var registro = await RequerimientoLookup.ObtenerAsync(_writeDb, request.FolioRequerimiento, cancellationToken);
        var detalle = RequerimientosHelper.Leer(registro);
        var nuevo = request.Estado.Trim().ToUpperInvariant();

        if (detalle.Estado == nuevo)
        {
            return RequerimientoMapper.ARespuesta(registro, detalle, esRepetida: true);
        }

        if (EstadoRequerimiento.Finales.Contains(detalle.Estado))
        {
            throw new BusinessRuleException(
                "REQUERIMIENTO_CERRADO",
                $"El requerimiento '{detalle.FolioRequerimiento}' ya está {detalle.Estado} y no admite cambios.");
        }

        if (!EstadoRequerimiento.PuedeCambiar(detalle.Estado, nuevo))
        {
            throw new BusinessRuleException(
                "TRANSICION_INVALIDA",
                $"No se puede pasar de {detalle.Estado} a {nuevo}.");
        }

        var actualizado = RequerimientosHelper.CambiarEstado(
            registro, detalle, nuevo, request.PersonalUuid?.Trim(), request.Observaciones?.Trim());
        await _writeDb.SaveChangesAsync(cancellationToken);

        return RequerimientoMapper.ARespuesta(registro, actualizado);
    }
}

/// <summary>
/// Command interno (CDU-21): envía a Almacén General un requerimiento de medicamento pendiente.
/// </summary>
public sealed record EnviarRequerimientoAlmacenCommand(
    string FolioRequerimiento,
    string? PersonalUuid) : ICommand<RequerimientoResponse>;

public sealed class EnviarRequerimientoAlmacenValidator : AbstractValidator<EnviarRequerimientoAlmacenCommand>
{
    public EnviarRequerimientoAlmacenValidator()
    {
        RuleFor(x => x.FolioRequerimiento).NotEmpty().MaximumLength(80);
        RuleFor(x => x.PersonalUuid).MaximumLength(100);
    }
}

public sealed class EnviarRequerimientoAlmacenHandler
    : IRequestHandler<EnviarRequerimientoAlmacenCommand, RequerimientoResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;

    public EnviarRequerimientoAlmacenHandler(IWriteDbContext writeDb, IAlmacenClient almacenClient)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
    }

    public async Task<RequerimientoResponse> Handle(EnviarRequerimientoAlmacenCommand request, CancellationToken cancellationToken)
    {
        var registro = await RequerimientoLookup.ObtenerAsync(_writeDb, request.FolioRequerimiento, cancellationToken);
        var detalle = RequerimientosHelper.Leer(registro);
        var personal = request.PersonalUuid?.Trim();

        if (registro.ModuloDestino != "ALM" || detalle.ClaveMedicamento is null || detalle.Cantidad is not > 0)
        {
            throw new BusinessRuleException(
                "REQUERIMIENTO_NO_ENVIABLE",
                $"El requerimiento '{detalle.FolioRequerimiento}' no es una solicitud de medicamento para Almacén.");
        }

        if (detalle.Estado != EstadoRequerimiento.Pendiente)
        {
            if (detalle.FolioExterno is not null)
            {
                // Ya se había enviado: se responde lo que ya existe.
                return RequerimientoMapper.ARespuesta(registro, detalle, esRepetida: true);
            }

            throw new BusinessRuleException(
                "TRANSICION_INVALIDA",
                $"Solo se envía un requerimiento PENDIENTE; el requerimiento está {detalle.Estado}.");
        }

        var resultado = await _almacenClient.SolicitarResurtidoAsync(
            detalle.ClaveMedicamento,
            detalle.Cantidad.Value,
            detalle.FolioRequerimiento,
            detalle.Prioridad == PrioridadRequerimiento.Urgente ? "URGENTE" : PrioridadRequerimiento.Normal,
            cancellationToken);

        DetalleRequerimiento actualizado;
        if (!resultado.ModuloDisponible)
        {
            actualizado = RequerimientosHelper.AgregarNota(
                registro, detalle, personal, "Almacén no disponible; el requerimiento sigue PENDIENTE para reintento.");
        }
        else if (resultado.Estado == "RECHAZADA")
        {
            actualizado = RequerimientosHelper.CambiarEstado(
                registro, detalle, EstadoRequerimiento.Rechazado, personal, "Almacén rechazó la solicitud.");
        }
        else
        {
            actualizado = RequerimientosHelper.CambiarEstado(
                registro, detalle, EstadoRequerimiento.Enviado, personal,
                $"Solicitud registrada en Almacén con folio {resultado.FolioRequisicion}.",
                resultado.FolioRequisicion);
        }

        await _writeDb.SaveChangesAsync(cancellationToken);
        return RequerimientoMapper.ARespuesta(registro, actualizado);
    }
}

internal static class RequerimientoLookup
{
    public static async Task<BitacoraIntermodular> ObtenerAsync(IWriteDbContext writeDb, string folio, CancellationToken cancellationToken)
    {
        var folioLimpio = folio.Trim();
        return await writeDb.BitacoraIntermodular
                   .FirstOrDefaultAsync(b => b.ReferenciaId == folioLimpio && RequerimientosHelper.TiposOperacion.Contains(b.TipoOperacion), cancellationToken)
               ?? throw new NotFoundException("REQUERIMIENTO_NO_ENCONTRADO", $"No existe un requerimiento con folio '{folioLimpio}'.");
    }
}
