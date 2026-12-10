using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Common.Services;

public sealed record AlertaInteraccionDto(
    string ClaveMedicamentoA,
    string NombreMedicamentoA,
    string ClaveMedicamentoB,
    string NombreMedicamentoB,
    string Severidad,
    string Descripcion,
    string? Recomendacion,
    string OrigenComparacion);

public sealed record AlertaDuplicidadDto(
    string ClaveMedicamento,
    string NombreMedicamento,
    string OrigenDuplicidad,
    string? FolioRecetaPrevia);

public sealed record ResultadoAnalisisInteracciones(
    IReadOnlyList<AlertaInteraccionDto> Interacciones,
    IReadOnlyList<AlertaDuplicidadDto> Duplicidades,
    IReadOnlyList<string> MensajesResumen)
{
    public bool TieneAlertas => Interacciones.Count > 0 || Duplicidades.Count > 0;
}

/// <summary>
/// Motor compartido no bloqueante de detección de interacciones medicamentosas y duplicidades (Issue #11).
/// </summary>
public static class InteraccionesClinicasHelper
{
    public static async Task<ResultadoAnalisisInteracciones> AnalizarAsync(
        IWriteDbContext writeDb,
        string pacienteUuid,
        IReadOnlyList<long> medicamentoIdsOrdenados,
        long? recetaIdExcluir = null,
        CancellationToken cancellationToken = default)
    {
        if (medicamentoIdsOrdenados.Count == 0)
        {
            return new ResultadoAnalisisInteracciones([], [], []);
        }

        var ahora = DateTimeOffset.UtcNow;
        var ventana24h = ahora.AddHours(-24);

        var recetasRecientes = await writeDb.Recetas
            .Include(r => r.Detalles)
            .Where(r => r.PacienteReferencia == pacienteUuid
                        && r.FechaPrescripcion >= ventana24h
                        && r.Estado != EstadoReceta.Rechazada
                        && r.Estado != EstadoReceta.Cancelada
                        && (!recetaIdExcluir.HasValue || r.RecetaId != recetaIdExcluir.Value))
            .ToListAsync(cancellationToken);

        var folioPorMedicamentoPrevio = new Dictionary<long, string>();
        foreach (var recPrev in recetasRecientes)
        {
            foreach (var det in recPrev.Detalles)
            {
                folioPorMedicamentoPrevio.TryAdd(det.MedicamentoId, recPrev.Folio);
            }
        }

        var todosIds = medicamentoIdsOrdenados
            .Concat(folioPorMedicamentoPrevio.Keys)
            .Distinct()
            .ToList();

        var catalogo = await writeDb.Medicamentos
            .Where(m => todosIds.Contains(m.MedicamentoId))
            .ToDictionaryAsync(m => m.MedicamentoId, cancellationToken);

        var duplicidades = new List<AlertaDuplicidadDto>();

        // 1. Duplicidad dentro de las mismas partidas de la orden actual
        foreach (var grupo in medicamentoIdsOrdenados.GroupBy(id => id).Where(g => g.Count() > 1))
        {
            var med = catalogo.GetValueOrDefault(grupo.Key);
            duplicidades.Add(new AlertaDuplicidadDto(
                ClaveMedicamento: med?.ClaveInstitucional ?? grupo.Key.ToString(),
                NombreMedicamento: med?.DenominacionGenerica ?? "Medicamento",
                OrigenDuplicidad: "MISMA_RECETA",
                FolioRecetaPrevia: null));
        }

        // 2. Duplicidad frente a recetas activas del mismo paciente en las últimas 24 horas
        foreach (var idActual in medicamentoIdsOrdenados.Distinct())
        {
            if (folioPorMedicamentoPrevio.TryGetValue(idActual, out var folioPrevio))
            {
                var med = catalogo.GetValueOrDefault(idActual);
                duplicidades.Add(new AlertaDuplicidadDto(
                    ClaveMedicamento: med?.ClaveInstitucional ?? idActual.ToString(),
                    NombreMedicamento: med?.DenominacionGenerica ?? "Medicamento",
                    OrigenDuplicidad: "TRATAMIENTO_ACTIVO_24H",
                    FolioRecetaPrevia: folioPrevio));
            }
        }

        // 3. Reglas activas de interacción medicamento-medicamento (validacion_clinica.reglas_interacciones)
        var reglasActivas = await writeDb.ReglasInteracciones
            .Where(r => r.Activa && (todosIds.Contains(r.MedicamentoId) || todosIds.Contains(r.MedicamentoInteractuanteId)))
            .ToListAsync(cancellationToken);

        var interacciones = new List<AlertaInteraccionDto>();
        var paresEvaluados = new HashSet<(long, long)>();
        var idsActualesUnicos = medicamentoIdsOrdenados.Distinct().ToList();

        foreach (var regla in reglasActivas)
        {
            var menor = Math.Min(regla.MedicamentoId, regla.MedicamentoInteractuanteId);
            var mayor = Math.Max(regla.MedicamentoId, regla.MedicamentoInteractuanteId);
            if (!paresEvaluados.Add((menor, mayor)))
            {
                continue;
            }

            var aEnActual = idsActualesUnicos.Contains(regla.MedicamentoId);
            var bEnActual = idsActualesUnicos.Contains(regla.MedicamentoInteractuanteId);
            var aEnPrevio = folioPorMedicamentoPrevio.ContainsKey(regla.MedicamentoId);
            var bEnPrevio = folioPorMedicamentoPrevio.ContainsKey(regla.MedicamentoInteractuanteId);

            string? origen = null;
            if (aEnActual && bEnActual)
            {
                origen = "MISMA_RECETA";
            }
            else if ((aEnActual && bEnPrevio) || (bEnActual && aEnPrevio))
            {
                origen = "CON_RECETA_ACTIVA_24H";
            }

            if (origen is null)
            {
                continue;
            }

            catalogo.TryGetValue(regla.MedicamentoId, out var medA);
            catalogo.TryGetValue(regla.MedicamentoInteractuanteId, out var medB);

            interacciones.Add(new AlertaInteraccionDto(
                ClaveMedicamentoA: medA?.ClaveInstitucional ?? regla.MedicamentoId.ToString(),
                NombreMedicamentoA: medA?.DenominacionGenerica ?? "Medicamento A",
                ClaveMedicamentoB: medB?.ClaveInstitucional ?? regla.MedicamentoInteractuanteId.ToString(),
                NombreMedicamentoB: medB?.DenominacionGenerica ?? "Medicamento B",
                Severidad: regla.NivelSeveridad,
                Descripcion: regla.Descripcion,
                Recomendacion: regla.Recomendacion,
                OrigenComparacion: origen));
        }

        var mensajes = new List<string>();
        foreach (var dup in duplicidades)
        {
            mensajes.Add(dup.FolioRecetaPrevia is not null
                ? $"Posible duplicidad terapéutica con {dup.NombreMedicamento} ({dup.ClaveMedicamento}), ya prescrito en {dup.FolioRecetaPrevia} (<24h)."
                : $"Duplicidad en partidas para {dup.NombreMedicamento} ({dup.ClaveMedicamento}) dentro de la misma receta.");
        }

        foreach (var inter in interacciones)
        {
            mensajes.Add($"Alerta de interacción [{inter.Severidad}] entre {inter.NombreMedicamentoA} y {inter.NombreMedicamentoB}: {inter.Descripcion}");
        }

        return new ResultadoAnalisisInteracciones(interacciones, duplicidades, mensajes);
    }
}
