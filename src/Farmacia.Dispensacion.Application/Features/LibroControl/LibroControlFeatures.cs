using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Application.Common.Services;
using Farmacia.Dispensacion.Application.Features.Despachos;
using Farmacia.Dispensacion.Domain.Entities.Controlados;
using Farmacia.Dispensacion.Domain.Enums;
using Farmacia.Dispensacion.Domain.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Features.LibroControl;

/// <summary>
/// Command interno (CDU-13): asiento inmutable en el Libro Oficial de Narcóticos con saldo continuo.
/// </summary>
public sealed record RegistrarAsientoLibroCommand(
    string ClaveMedicamento,
    string NumeroLote,
    string TipoRegistro,
    int Cantidad,
    string? Sentido,
    string? FolioReceta,
    string? CedulaMedico,
    string PersonalUuid,
    string? Almacen,
    string? Observaciones) : ICommand<AsientoLibroResponse>;

public sealed record AsientoLibroResponse(
    string FolioAsiento,
    string ClaveMedicamento,
    string NumeroLote,
    string Almacen,
    string TipoRegistro,
    int Cantidad,
    int SaldoAnterior,
    int SaldoResultante,
    string? FolioReceta,
    string? CedulaMedico,
    string Responsable,
    string FechaRegistro);

public sealed class RegistrarAsientoLibroValidator : AbstractValidator<RegistrarAsientoLibroCommand>
{
    public RegistrarAsientoLibroValidator()
    {
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("claveMedicamento no tiene el formato institucional.");
        RuleFor(x => x.NumeroLote).NotEmpty().MaximumLength(80);
        RuleFor(x => x.TipoRegistro).NotEmpty()
            .Must(t => t is not null && TipoRegistroControl.Valores.Contains(t.Trim().ToUpperInvariant()))
            .WithMessage("tipoRegistro debe ser ENTRADA, SALIDA, AJUSTE o DEVOLUCION.");
        RuleFor(x => x.Cantidad).GreaterThan(0);
        RuleFor(x => x.Sentido)
            .Must(s => s is not null && s.Trim().ToUpperInvariant() is SentidoAjuste.Positivo or SentidoAjuste.Negativo)
            .When(x => x.TipoRegistro?.Trim().ToUpperInvariant() == TipoRegistroControl.Ajuste)
            .WithMessage("sentido (POSITIVO o NEGATIVO) es obligatorio en un AJUSTE.");
        RuleFor(x => x.FolioReceta).NotEmpty()
            .When(x => x.TipoRegistro?.Trim().ToUpperInvariant() == TipoRegistroControl.Salida)
            .WithMessage("folioReceta es obligatorio en una SALIDA.");
        RuleFor(x => x.CedulaMedico).NotEmpty()
            .When(x => x.TipoRegistro?.Trim().ToUpperInvariant() == TipoRegistroControl.Salida)
            .WithMessage("cedulaMedico es obligatoria en una SALIDA.");
        RuleFor(x => x.FolioReceta).MaximumLength(100);
        RuleFor(x => x.CedulaMedico).MaximumLength(50);
        RuleFor(x => x.PersonalUuid).NotEmpty().MaximumLength(100)
            .WithMessage("personalUuid del responsable sanitario es obligatorio.");
        RuleFor(x => x.Almacen).MaximumLength(100);
        RuleFor(x => x.Observaciones).MaximumLength(2000);
    }
}

public sealed class RegistrarAsientoLibroHandler : IRequestHandler<RegistrarAsientoLibroCommand, AsientoLibroResponse>
{
    private readonly IWriteDbContext _writeDb;

    public RegistrarAsientoLibroHandler(IWriteDbContext writeDb)
    {
        _writeDb = writeDb;
    }

    public async Task<AsientoLibroResponse> Handle(RegistrarAsientoLibroCommand request, CancellationToken cancellationToken)
    {
        var tipo = request.TipoRegistro.Trim().ToUpperInvariant();
        var (medicamento, lote) = await LoteLookupHelper.ObtenerAsync(
            _writeDb, request.ClaveMedicamento, request.NumeroLote, cancellationToken);

        if (string.IsNullOrWhiteSpace(medicamento.FraccionControlada))
        {
            throw new BusinessRuleException(
                "MEDICAMENTO_NO_CONTROLADO",
                $"El medicamento '{medicamento.ClaveInstitucional}' no es estupefaciente ni psicotrópico controlado.");
        }

        var nombreAlmacen = request.Almacen?.Trim().ToUpperInvariant();
        var almacen = string.IsNullOrWhiteSpace(nombreAlmacen)
            ? await _writeDb.Almacenes.OrderBy(a => a.AlmacenId).FirstOrDefaultAsync(cancellationToken)
            : await _writeDb.Almacenes.FirstOrDefaultAsync(a => a.Nombre.ToUpper() == nombreAlmacen, cancellationToken);

        if (almacen is null)
        {
            throw new NotFoundException("ALMACEN_NO_ENCONTRADO", $"No existe el almacén '{request.Almacen?.Trim()}'.");
        }

        var entra = tipo is TipoRegistroControl.Entrada or TipoRegistroControl.Devolucion
                    || (tipo == TipoRegistroControl.Ajuste && request.Sentido?.Trim().ToUpperInvariant() == SentidoAjuste.Positivo);

        var folio = ContratoNormalizer.GenerarFolio("LIB");
        var responsable = request.PersonalUuid.Trim();
        var cedula = string.IsNullOrWhiteSpace(request.CedulaMedico) ? null : request.CedulaMedico.Trim();
        var folioReceta = string.IsNullOrWhiteSpace(request.FolioReceta) ? null : request.FolioReceta.Trim();
        var ahora = DateTimeOffset.UtcNow;
        var saldoAnterior = 0;
        var saldoResultante = 0;

        await _writeDb.ExecuteInTransactionAsync(async ct =>
        {
            // Saldo continuo por medicamento, lote y almacén: el último asiento manda.
            saldoAnterior = await _writeDb.LibroControl
                .Where(r => r.MedicamentoId == medicamento.MedicamentoId && r.LoteId == lote.LoteId && r.AlmacenId == almacen.AlmacenId)
                .OrderByDescending(r => r.RegistroId)
                .Select(r => r.SaldoResultante)
                .FirstOrDefaultAsync(ct);

            saldoResultante = entra ? saldoAnterior + request.Cantidad : saldoAnterior - request.Cantidad;
            if (saldoResultante < 0)
            {
                throw new BusinessRuleException(
                    "SALDO_INSUFICIENTE",
                    $"El saldo del lote '{lote.NumeroLote}' en el libro es {saldoAnterior}; no alcanza para {tipo} de {request.Cantidad}.");
            }

            var observaciones = ContratoNormalizer.ConstruirMarcaFolio(folio)
                                + (cedula is null ? string.Empty : $"[MEDICO:{cedula}]")
                                + (tipo == TipoRegistroControl.Ajuste ? $"[SENTIDO:{request.Sentido!.Trim().ToUpperInvariant()}]" : string.Empty)
                                + (string.IsNullOrWhiteSpace(request.Observaciones) ? string.Empty : $" {request.Observaciones.Trim()}");

            _writeDb.LibroControl.Add(new LibroControlRegistro
            {
                MedicamentoId = medicamento.MedicamentoId,
                LoteId = lote.LoteId,
                AlmacenId = almacen.AlmacenId,
                TipoRegistro = tipo,
                Cantidad = request.Cantidad,
                SaldoResultante = saldoResultante,
                DocumentoReferencia = folioReceta,
                ResponsableReferencia = responsable,
                FechaRegistro = ahora,
                Observaciones = observaciones
            });

            // Pista de auditoría para Seguridad Informática: pendiente hasta que exista SEG-1.
            _writeDb.BitacoraIntermodular.Add(BitacoraHelper.Crear(
                "FAR",
                "SEG",
                TipoOperacionBitacora.AuditoriaLibroControl,
                folio,
                new
                {
                    folioAsiento = folio,
                    claveMedicamento = medicamento.ClaveInstitucional,
                    numeroLote = lote.NumeroLote,
                    almacen = almacen.Nombre,
                    tipoRegistro = tipo,
                    cantidad = request.Cantidad,
                    saldoAnterior,
                    saldoResultante,
                    folioReceta,
                    cedulaMedico = cedula,
                    responsable,
                    fecha = ContratoNormalizer.FormatearFechaHora(ahora)
                },
                observaciones: "PENDIENTE: SEG-1 (propuesta de FAR) sin endpoint publicado."));

            await _writeDb.SaveChangesAsync(ct);
        }, cancellationToken);

        return new AsientoLibroResponse(
            folio,
            medicamento.ClaveInstitucional,
            lote.NumeroLote,
            almacen.Nombre,
            tipo,
            request.Cantidad,
            saldoAnterior,
            saldoResultante,
            folioReceta,
            cedula,
            responsable,
            ContratoNormalizer.FormatearFechaHora(ahora));
    }
}

public sealed record AsientoLibroItem(
    string FolioAsiento,
    string NumeroLote,
    string Almacen,
    string TipoRegistro,
    int Cantidad,
    int SaldoResultante,
    string? FolioReceta,
    string? CedulaMedico,
    string Responsable,
    string FechaRegistro);

/// <summary>
/// Query interna (CDU-13): asientos del Libro Oficial de Narcóticos de un medicamento controlado (réplica de lectura).
/// </summary>
public sealed record ConsultarLibroControlQuery(string ClaveMedicamento, string? NumeroLote) : IQuery<IReadOnlyList<AsientoLibroItem>>;

public sealed class ConsultarLibroControlValidator : AbstractValidator<ConsultarLibroControlQuery>
{
    public ConsultarLibroControlValidator()
    {
        RuleFor(x => x.ClaveMedicamento).NotEmpty().Must(ContratoNormalizer.EsClaveValida)
            .WithMessage("claveMedicamento no tiene el formato institucional.");
        RuleFor(x => x.NumeroLote).MaximumLength(80);
    }
}

public sealed class ConsultarLibroControlHandler
    : IRequestHandler<ConsultarLibroControlQuery, IReadOnlyList<AsientoLibroItem>>
{
    private readonly IReadDbContext _readDb;

    public ConsultarLibroControlHandler(IReadDbContext readDb)
    {
        _readDb = readDb;
    }

    public async Task<IReadOnlyList<AsientoLibroItem>> Handle(
        ConsultarLibroControlQuery request,
        CancellationToken cancellationToken)
    {
        var clave = ContratoNormalizer.NormalizarClave(request.ClaveMedicamento);
        var numeroLote = string.IsNullOrWhiteSpace(request.NumeroLote) ? null : request.NumeroLote.Trim();

        var query =
            from r in _readDb.LibroControl
            join m in _readDb.Medicamentos on r.MedicamentoId equals m.MedicamentoId
            join l in _readDb.Lotes on r.LoteId equals l.LoteId
            join a in _readDb.Almacenes on r.AlmacenId equals a.AlmacenId
            where m.ClaveInstitucional == clave && (numeroLote == null || l.NumeroLote == numeroLote)
            orderby r.RegistroId
            select new
            {
                r.Observaciones,
                l.NumeroLote,
                Almacen = a.Nombre,
                r.TipoRegistro,
                r.Cantidad,
                r.SaldoResultante,
                r.DocumentoReferencia,
                r.ResponsableReferencia,
                r.FechaRegistro
            };

        var asientos = await query.ToListAsync(cancellationToken);

        return asientos
            .Select(r => new AsientoLibroItem(
                ContratoNormalizer.ExtraerFolioDeObservaciones(r.Observaciones) ?? string.Empty,
                r.NumeroLote,
                r.Almacen,
                r.TipoRegistro,
                r.Cantidad,
                r.SaldoResultante,
                r.DocumentoReferencia,
                CrearDespachoHospitalarioHandler.ExtraerMarca(r.Observaciones, "[MEDICO:"),
                r.ResponsableReferencia,
                ContratoNormalizer.FormatearFechaHora(r.FechaRegistro)))
            .ToList();
    }
}
