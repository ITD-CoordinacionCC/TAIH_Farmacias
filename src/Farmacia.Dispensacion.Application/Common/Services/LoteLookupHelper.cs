using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Application.Common.Models;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Common.Services;

/// <summary>
/// Localiza un lote por clave institucional y número de lote (los módulos nunca envían IDs de BD).
/// </summary>
public static class LoteLookupHelper
{
    public static async Task<(Medicamento Medicamento, Lote Lote)> ObtenerAsync(
        IWriteDbContext writeDb,
        string claveMedicamento,
        string numeroLote,
        CancellationToken cancellationToken)
    {
        var clave = ContratoNormalizer.NormalizarClave(claveMedicamento);
        var numero = numeroLote.Trim();

        var medicamento = await writeDb.Medicamentos
            .FirstOrDefaultAsync(m => m.ClaveInstitucional == clave, cancellationToken)
            ?? throw new NotFoundException("MEDICAMENTO_NO_ENCONTRADO", $"No existe medicamento con clave '{clave}'.");

        var lote = await writeDb.Lotes
            .FirstOrDefaultAsync(l => l.MedicamentoId == medicamento.MedicamentoId && l.NumeroLote == numero, cancellationToken)
            ?? throw new NotFoundException("LOTE_NO_ENCONTRADO", $"No existe el lote '{numero}' del medicamento '{clave}'.");

        return (medicamento, lote);
    }
}
