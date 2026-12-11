using System.Text.Json;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Application.Features.CasosAsignados;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Farmacia.Dispensacion.Application.Features.RecepcionLotes;

public sealed record PartidaRecepcionItem(
    string? PartidaSalidaId,
    string ClaveMedicamento,
    string NumeroLote,
    DateOnly FechaCaducidad,
    DateOnly? FechaFabricacion,
    int Cantidad,
    bool EmpaqueIntegro,
    bool RegistroSanitarioVigente,
    decimal? TemperaturaArriboC);

/// <summary>
/// Command interno (CDU-26): recepción técnica de los lotes remitidos por Almacén en una salida.
/// </summary>
public sealed record RecibirLotesCommand(
    string FolioSolicitud,
    string FolioSalida,
    string? PersonalUuid,
    IReadOnlyList<PartidaRecepcionItem> Partidas) : ICommand<RecepcionLotesResponse>;

public sealed record PartidaRecepcionResultado(
    string ClaveMedicamento,
    string NumeroLote,
    int Cantidad,
    string Estado,
    string? MotivoRechazo);

public sealed record RecepcionLotesResponse(
    string FolioRecepcion,
    string FolioSolicitud,
    string FolioSalida,
    string Estado,
    string? FolioActaRechazo,
    string AcuseAlmacen,
    string FechaRecepcion,
    IReadOnlyList<PartidaRecepcionResultado> Partidas,
    bool EsRepetida = false);

public sealed class RecibirLotesValidator : AbstractValidator<RecibirLotesCommand>
{
    public RecibirLotesValidator()
    {
        RuleFor(x => x.FolioSolicitud).NotEmpty().MaximumLength(50);
        RuleFor(x => x.FolioSalida).NotEmpty().MaximumLength(50);
        RuleFor(x => x.PersonalUuid).MaximumLength(100);
        RuleFor(x => x.Partidas).NotEmpty();
        RuleFor(x => x.Partidas)
            .Must(p => p is null || p.Where(x => !string.IsNullOrWhiteSpace(x.PartidaSalidaId))
                .GroupBy(x => x.PartidaSalidaId!.Trim().ToLowerInvariant())
                .All(g => g.Count() == 1))
            .WithMessage("Cada partidaSalidaId solo puede aparecer una vez.");

        RuleForEach(x => x.Partidas).ChildRules(p =>
        {
            p.RuleFor(x => x.PartidaSalidaId)
                .Must(id => id is null || Guid.TryParse(id, out _))
                .WithMessage("partidaSalidaId debe ser un UUID.");
            p.RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
                .WithMessage("claveMedicamento no tiene el formato institucional.");
            p.RuleFor(x => x.NumeroLote).NotEmpty().MaximumLength(80);
            p.RuleFor(x => x.Cantidad).GreaterThan(0);
            p.RuleFor(x => x.FechaCaducidad).NotEmpty();
            p.RuleFor(x => x)
                .Must(x => x.FechaFabricacion is null || x.FechaFabricacion <= x.FechaCaducidad)
                .WithMessage("fechaFabricacion no puede ser posterior a fechaCaducidad.");
            p.RuleFor(x => x.TemperaturaArriboC).InclusiveBetween(-80m, 80m).When(x => x.TemperaturaArriboC.HasValue);
        });
    }
}

public sealed class RecibirLotesHandler : IRequestHandler<RecibirLotesCommand, RecepcionLotesResponse>
{
    private readonly IWriteDbContext _writeDb;
    private readonly IAlmacenClient _almacenClient;
    private readonly IMemoryCache _cache;

    public RecibirLotesHandler(IWriteDbContext writeDb, IAlmacenClient almacenClient, IMemoryCache cache)
    {
        _writeDb = writeDb;
        _almacenClient = almacenClient;
        _cache = cache;
    }

    public async Task<RecepcionLotesResponse> Handle(RecibirLotesCommand request, CancellationToken cancellationToken)
    {
        var folioSolicitud = request.FolioSolicitud.Trim();
        var folioSalida = request.FolioSalida.Trim();

        // Una salida de Almacén se recibe una sola vez; si se repite se devuelve el resultado previo.
        var previa = await _writeDb.BitacoraIntermodular
            .FirstOrDefaultAsync(b => b.TipoOperacion == TipoOperacionBitacora.RecepcionLotes && b.ReferenciaId == folioSalida,
                cancellationToken);

        if (previa is not null)
        {
            var resumenPrevio = RecepcionSerializer.Leer(previa.Detalle);
            if (resumenPrevio.AcuseAlmacen == EstadoAcuseAlmacen.Pendiente && resumenPrevio.LineasAcuse.Count > 0)
            {
                // Reintento del acuse que quedó PENDIENTE porque Almacén no respondió.
                resumenPrevio = await EnviarAcuseAsync(previa, resumenPrevio, cancellationToken);
            }

            return resumenPrevio.ARespuesta(esRepetida: true);
        }

        var remision = await _almacenClient.ObtenerComprobanteAsync(folioSolicitud, folioSalida, cancellationToken);
        if (remision.Disponibilidad == DisponibilidadRemision.NoEncontrado)
        {
            throw new NotFoundException(
                "REMISION_NO_ENCONTRADA",
                $"Almacén no reconoce la salida '{folioSalida}' de la solicitud '{folioSolicitud}' para Farmacia.");
        }

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var claves = request.Partidas.Select(p => ContratoNormalizer.NormalizarClave(p.ClaveMedicamento)).Distinct().ToList();
        var medicamentos = await _writeDb.Medicamentos
            .Where(m => claves.Contains(m.ClaveInstitucional) && m.Activo)
            .ToDictionaryAsync(m => m.ClaveInstitucional, cancellationToken);

        var evaluadas = new List<PartidaEvaluada>();
        foreach (var partida in request.Partidas)
        {
            evaluadas.Add(await EvaluarAsync(partida, medicamentos, remision, hoy, cancellationToken));
        }

        var folioRecepcion = ContratoNormalizer.GenerarFolio("RCP");
        var rechazadas = evaluadas.Where(e => e.Motivos.Count > 0).ToList();
        var aceptadas = evaluadas.Where(e => e.Motivos.Count == 0).ToList();
        var folioActa = rechazadas.Count > 0 ? ContratoNormalizer.GenerarFolio("RCH") : null;
        var estado = rechazadas.Count == 0
            ? EstadoRecepcion.Aceptada
            : aceptadas.Count == 0 ? EstadoRecepcion.Rechazada : EstadoRecepcion.AceptadaParcial;
        var ahora = DateTimeOffset.UtcNow;

        var resumen = new ResumenRecepcion(
            folioRecepcion,
            folioSolicitud,
            folioSalida,
            estado,
            folioActa,
            EstadoAcuseAlmacen.NoAplica,
            ContratoNormalizer.FormatearFechaHora(ahora),
            request.PersonalUuid?.Trim(),
            evaluadas.Select(e => e.Resultado).ToList(),
            evaluadas
                .Where(e => e.PartidaSalidaId is not null)
                .Select(e => new PartidaAcuseAlmacen(
                    e.PartidaSalidaId!,
                    e.Motivos.Count == 0 ? e.Partida.Cantidad : 0,
                    e.Motivos.Count == 0 ? 0 : e.CantidadRemitida,
                    e.Motivos.Count == 0 ? null : $"Rechazo técnico: {string.Join(", ", e.Motivos)}"))
                .ToList());

        if (resumen.LineasAcuse.Count > 0)
        {
            resumen = resumen with { AcuseAlmacen = EstadoAcuseAlmacen.Pendiente };
        }

        BitacoraIntermodular registroRecepcion = null!;
        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            await IngresarAceptadasAsync(aceptadas, folioRecepcion, folioSalida, folioSolicitud, ahora, ct);

            registroRecepcion = BitacoraHelper.Crear(
                "ALM", "FAR", TipoOperacionBitacora.RecepcionLotes, folioSalida, null,
                observaciones: ContratoNormalizer.ConstruirMarcaFolio(folioRecepcion));
            registroRecepcion.Detalle = RecepcionSerializer.Escribir(resumen);
            _writeDb.BitacoraIntermodular.Add(registroRecepcion);

            if (folioActa is not null)
            {
                _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                    "ALM",
                    "FAR",
                    TipoOperacionBitacora.ActaRechazoTecnico,
                    folioActa,
                    new
                    {
                        folioActa,
                        folioRecepcion,
                        folioSolicitud,
                        folioSalida,
                        responsable = request.PersonalUuid,
                        fecha = resumen.FechaRecepcion,
                        partidas = rechazadas.Select(r => new
                        {
                            r.Resultado.ClaveMedicamento,
                            r.Resultado.NumeroLote,
                            r.Resultado.Cantidad,
                            r.Partida.FechaCaducidad,
                            r.Partida.TemperaturaArriboC,
                            motivos = r.Motivos
                        })
                    },
                    observaciones: ContratoNormalizer.ConstruirMarcaFolio(folioActa),
                    acuse: true));
            }

            if (aceptadas.Count > 0)
            {
                await ConsultarSeguimientoResurtidoHandler.AplicarRecepcionFisicaAsync(
                    _writeDb, folioSolicitud, folioRecepcion, request.PersonalUuid, ct);
            }

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        foreach (var clave in aceptadas.Select(a => a.Resultado.ClaveMedicamento).Distinct())
        {
            _cache.Remove($"existencias:{clave}");
        }

        if (resumen.LineasAcuse.Count > 0)
        {
            resumen = await EnviarAcuseAsync(registroRecepcion, resumen, cancellationToken);
        }

        return resumen.ARespuesta(esRepetida: false);
    }

    private async Task<PartidaEvaluada> EvaluarAsync(
        PartidaRecepcionItem partida,
        IReadOnlyDictionary<string, Medicamento> medicamentos,
        ComprobanteSalidaAlmacenResult remision,
        DateOnly hoy,
        CancellationToken cancellationToken)
    {
        var clave = ContratoNormalizer.NormalizarClave(partida.ClaveMedicamento);
        var numeroLote = partida.NumeroLote.Trim();
        var motivos = new List<string>();
        var partidaSalidaId = string.IsNullOrWhiteSpace(partida.PartidaSalidaId) ? null : partida.PartidaSalidaId.Trim();
        var cantidadRemitida = (decimal)partida.Cantidad;

        // 1. Verificación contra la remisión de Almacén (solo si Almacén la proporcionó).
        if (remision.Disponibilidad == DisponibilidadRemision.Disponible)
        {
            var linea = partidaSalidaId is not null
                ? remision.Partidas.FirstOrDefault(r => string.Equals(r.PartidaSalidaId, partidaSalidaId, StringComparison.OrdinalIgnoreCase))
                : remision.Partidas.FirstOrDefault(r =>
                    ContratoNormalizer.NormalizarClave(r.Clave) == clave
                    && string.Equals(r.Lote?.Trim(), numeroLote, StringComparison.OrdinalIgnoreCase));

            if (linea is null)
            {
                motivos.Add("NO_COINCIDE_REMISION");
            }
            else
            {
                partidaSalidaId ??= linea.PartidaSalidaId;
                cantidadRemitida = linea.Cantidad;

                if (ContratoNormalizer.NormalizarClave(linea.Clave) != clave)
                {
                    motivos.Add("CLAVE_NO_COINCIDE_REMISION");
                }

                if (linea.Lote is not null && !string.Equals(linea.Lote.Trim(), numeroLote, StringComparison.OrdinalIgnoreCase))
                {
                    motivos.Add("LOTE_NO_COINCIDE_REMISION");
                }

                if (linea.Cantidad != partida.Cantidad)
                {
                    motivos.Add("CANTIDAD_NO_COINCIDE_REMISION");
                }
            }
        }

        // 2. Verificación física del lote.
        medicamentos.TryGetValue(clave, out var medicamento);
        Lote? loteExistente = null;
        if (medicamento is null)
        {
            motivos.Add("MEDICAMENTO_NO_ENCONTRADO");
        }
        else
        {
            loteExistente = await _writeDb.Lotes.FirstOrDefaultAsync(
                l => l.MedicamentoId == medicamento.MedicamentoId && l.NumeroLote == numeroLote,
                cancellationToken);

            if (loteExistente is not null && loteExistente.Estado is EstadoLote.Bloqueado or EstadoLote.Retirado)
            {
                motivos.Add("LOTE_BLOQUEADO");
            }

            if (loteExistente is not null && loteExistente.FechaCaducidad != partida.FechaCaducidad)
            {
                motivos.Add("CADUCIDAD_NO_COINCIDE");
            }

            if (medicamento.RequiereRedFria)
            {
                if (partida.TemperaturaArriboC is null)
                {
                    motivos.Add("TEMPERATURA_NO_REGISTRADA");
                }
                else if (!RedFria.EnRango(partida.TemperaturaArriboC.Value))
                {
                    motivos.Add("EXCURSION_TERMICA");
                }
            }
        }

        if (partida.FechaCaducidad <= hoy)
        {
            motivos.Add("CADUCADO");
        }

        if (!partida.EmpaqueIntegro)
        {
            motivos.Add("EMPAQUE_DANADO");
        }

        if (!partida.RegistroSanitarioVigente)
        {
            motivos.Add("REGISTRO_SANITARIO_NO_VIGENTE");
        }

        var resultado = new PartidaRecepcionResultado(
            clave,
            numeroLote,
            partida.Cantidad,
            motivos.Count == 0 ? EstadoRecepcion.Aceptada : EstadoRecepcion.Rechazada,
            motivos.Count == 0 ? null : string.Join(", ", motivos));

        return new PartidaEvaluada(partida, medicamento, loteExistente, partidaSalidaId, cantidadRemitida, motivos, resultado);
    }

    private async Task IngresarAceptadasAsync(
        IReadOnlyList<PartidaEvaluada> aceptadas,
        string folioRecepcion,
        string folioSalida,
        string folioSolicitud,
        DateTimeOffset ahora,
        CancellationToken ct)
    {
        if (aceptadas.Count == 0)
        {
            return;
        }

        var almacenCentralId = await _writeDb.Almacenes
            .OrderBy(a => a.AlmacenId)
            .Select(a => a.AlmacenId)
            .FirstOrDefaultAsync(ct);

        if (almacenCentralId == 0)
        {
            throw new BusinessRuleException("ALMACEN_NO_CONFIGURADO", "No hay un almacén de Farmacia configurado para recibir lotes.");
        }

        foreach (var aceptada in aceptadas)
        {
            var partida = aceptada.Partida;
            var temperatura = partida.TemperaturaArriboC is { } t ? decimal.Round(t, 2) : (decimal?)null;
            var lote = aceptada.LoteExistente;

            if (lote is null)
            {
                lote = new Lote
                {
                    MedicamentoId = aceptada.Medicamento!.MedicamentoId,
                    NumeroLote = aceptada.Resultado.NumeroLote,
                    FechaFabricacion = partida.FechaFabricacion,
                    FechaCaducidad = partida.FechaCaducidad,
                    Estado = EstadoLote.Activo,
                    TemperaturaArriboC = temperatura,
                    FechaRegistro = ahora
                };
                _writeDb.Lotes.Add(lote);
                await _writeDb.SaveChangesAsync(ct);
            }
            else
            {
                lote.Estado = EstadoLote.Activo;
                lote.TemperaturaArriboC = temperatura ?? lote.TemperaturaArriboC;
            }

            var existencia = await _writeDb.Existencias
                .FirstOrDefaultAsync(e => e.LoteId == lote.LoteId && e.AlmacenId == almacenCentralId, ct);

            if (existencia is null)
            {
                _writeDb.Existencias.Add(new Existencia
                {
                    LoteId = lote.LoteId,
                    AlmacenId = almacenCentralId,
                    CantidadExistente = partida.Cantidad,
                    CantidadReservada = 0,
                    CantidadMinima = 0,
                    UbicacionFisica = aceptada.Medicamento!.RequiereRedFria ? "Red Fría - Recepción" : "Recepción Almacén",
                    FechaActualizacion = ahora
                });
            }
            else
            {
                existencia.CantidadExistente += partida.Cantidad;
                existencia.FechaActualizacion = ahora;
            }

            _writeDb.MovimientosInventario.Add(new MovimientoInventario
            {
                LoteId = lote.LoteId,
                AlmacenId = almacenCentralId,
                TipoMovimiento = TipoMovimientoInventario.Entrada,
                Cantidad = partida.Cantidad,
                Motivo = "Recepción técnica desde Almacén",
                Referencia = folioRecepcion,
                Observaciones = $"Salida {folioSalida} / Solicitud {folioSolicitud}",
                FechaMovimiento = ahora
            });
        }
    }

    private async Task<ResumenRecepcion> EnviarAcuseAsync(
        BitacoraIntermodular registro,
        ResumenRecepcion resumen,
        CancellationToken cancellationToken)
    {
        var acuse = await _almacenClient.ConfirmarAcuseAsync(resumen.FolioSalida, resumen.LineasAcuse, cancellationToken);
        var actualizado = resumen with { AcuseAlmacen = acuse.Estado };

        registro.Detalle = RecepcionSerializer.Escribir(actualizado);
        registro.Acuse = acuse.Estado == EstadoAcuseAlmacen.Enviado;
        registro.FechaAcuse = registro.Acuse ? DateTimeOffset.UtcNow : null;
        await _writeDb.SaveChangesAsync(cancellationToken);

        return actualizado;
    }

    private sealed record PartidaEvaluada(
        PartidaRecepcionItem Partida,
        Medicamento? Medicamento,
        Lote? LoteExistente,
        string? PartidaSalidaId,
        decimal CantidadRemitida,
        IReadOnlyList<string> Motivos,
        PartidaRecepcionResultado Resultado);
}

/// <summary>
/// Query interna (CDU-26): consulta una recepción técnica y su acta de rechazo por folio FAR-RCP-*.
/// </summary>
public sealed record ConsultarRecepcionLotesQuery(string FolioRecepcion) : IQuery<RecepcionLotesResponse>;

public sealed class ConsultarRecepcionLotesValidator : AbstractValidator<ConsultarRecepcionLotesQuery>
{
    public ConsultarRecepcionLotesValidator()
    {
        RuleFor(x => x.FolioRecepcion).NotEmpty().MaximumLength(80);
    }
}

public sealed class ConsultarRecepcionLotesHandler : IRequestHandler<ConsultarRecepcionLotesQuery, RecepcionLotesResponse>
{
    private readonly IReadDbContext _readDb;

    public ConsultarRecepcionLotesHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<RecepcionLotesResponse> Handle(ConsultarRecepcionLotesQuery request, CancellationToken cancellationToken)
    {
        var folio = request.FolioRecepcion.Trim();
        var marca = ContratoNormalizer.ConstruirMarcaFolio(folio);

        var registro = await _readDb.BitacoraIntermodular
            .FirstOrDefaultAsync(b => b.TipoOperacion == TipoOperacionBitacora.RecepcionLotes
                                      && b.Observaciones != null && b.Observaciones.Contains(marca), cancellationToken)
            ?? throw new NotFoundException("RECEPCION_NO_ENCONTRADA", $"No existe una recepción con folio '{folio}'.");

        return RecepcionSerializer.Leer(registro.Detalle).ARespuesta(esRepetida: false);
    }
}

internal sealed record ResumenRecepcion(
    string FolioRecepcion,
    string FolioSolicitud,
    string FolioSalida,
    string Estado,
    string? FolioActaRechazo,
    string AcuseAlmacen,
    string FechaRecepcion,
    string? Responsable,
    IReadOnlyList<PartidaRecepcionResultado> Partidas,
    IReadOnlyList<PartidaAcuseAlmacen> LineasAcuse)
{
    public RecepcionLotesResponse ARespuesta(bool esRepetida) => new(
        FolioRecepcion, FolioSolicitud, FolioSalida, Estado, FolioActaRechazo, AcuseAlmacen, FechaRecepcion, Partidas, esRepetida);
}

internal static class RecepcionSerializer
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static string Escribir(ResumenRecepcion resumen) => JsonSerializer.Serialize(resumen, JsonOpts);

    public static ResumenRecepcion Leer(string? detalle) =>
        (string.IsNullOrWhiteSpace(detalle) ? null : JsonSerializer.Deserialize<ResumenRecepcion>(detalle, JsonOpts))
        ?? throw new BusinessRuleException("RECEPCION_ILEGIBLE", "El registro de la recepción no tiene un detalle válido.", 500);
}
