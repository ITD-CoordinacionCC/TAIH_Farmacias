using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Farmacia.Dispensacion.Application.Common.Interfaces;
using Farmacia.Dispensacion.Domain.Entities.Inventario;
using Farmacia.Dispensacion.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Farmacia.Dispensacion.Application.Common.Services;

public sealed record PartidaPrescripcion(
    long MedicamentoId,
    string? Dosis,
    string? ViaAdministracion,
    int? FrecuenciaHoras);

public sealed record AlertaPrescripcionDto(
    string ClaveMedicamento,
    string NombreMedicamento,
    string Tipo,
    string Severidad,
    string Mensaje,
    string? MedicamentoSimilar = null,
    string? MedidaPrevencion = null);

public sealed record ResultadoValidacionPrescripcion(
    IReadOnlyList<AlertaPrescripcionDto> Alertas,
    bool DosisValidada,
    bool ViaValidada,
    bool AlertasLasaDetectadas)
{
    /// <summary>Dosis excedida o vía incorrecta: la prescripción requiere revisión del farmacéutico.</summary>
    public bool RequiereRevision => Alertas.Any(a => a.Tipo is TipoAlertaPrescripcion.DosisExcedida or TipoAlertaPrescripcion.ViaNoAutorizada);

    /// <summary>
    /// Mensajes para las observaciones clínicas de FAR-3 y FAR-6: dosis excedida, vía incorrecta y LASA.
    /// El alto riesgo queda en la evaluación clínica y en la validación de CDU-11, no en cada despacho.
    /// </summary>
    public IReadOnlyList<string> MensajesFlujo => Alertas
        .Where(a => a.Tipo is TipoAlertaPrescripcion.DosisExcedida or TipoAlertaPrescripcion.ViaNoAutorizada or TipoAlertaPrescripcion.Lasa)
        .Select(a => a.Mensaje)
        .Distinct()
        .ToList();
}

/// <summary>
/// Motor de validación de prescripción (CDU-11): dosis máxima por grupo etario, coherencia de vía con la presentación,
/// medicamentos de alto riesgo y alertas LASA.
/// </summary>
public static partial class ValidacionPrescripcionHelper
{
    public static async Task<ResultadoValidacionPrescripcion> ValidarAsync(
        IWriteDbContext writeDb,
        IReadOnlyList<PartidaPrescripcion> partidas,
        string? grupoEtario,
        CancellationToken cancellationToken = default)
    {
        if (partidas.Count == 0)
        {
            return new ResultadoValidacionPrescripcion([], false, true, false);
        }

        var grupo = string.IsNullOrWhiteSpace(grupoEtario) ? GrupoEtario.Adulto : grupoEtario.Trim().ToUpperInvariant();
        var ids = partidas.Select(p => p.MedicamentoId).Distinct().ToList();

        var catalogo = await writeDb.Medicamentos
            .Where(m => ids.Contains(m.MedicamentoId))
            .ToDictionaryAsync(m => m.MedicamentoId, cancellationToken);

        var reglasDosis = await writeDb.ReglasDosisMaximas
            .Where(r => r.Activa && ids.Contains(r.MedicamentoId) && r.GrupoEtario == grupo)
            .ToListAsync(cancellationToken);

        var reglasLasa = await writeDb.AlertasLasa
            .Where(a => a.Activa && (ids.Contains(a.MedicamentoId) || ids.Contains(a.MedicamentoSimilarId)))
            .ToListAsync(cancellationToken);

        var idsSimilares = reglasLasa.SelectMany(a => new[] { a.MedicamentoId, a.MedicamentoSimilarId }).Distinct().ToList();
        var nombresSimilares = await writeDb.Medicamentos
            .Where(m => idsSimilares.Contains(m.MedicamentoId))
            .ToDictionaryAsync(m => m.MedicamentoId, m => $"{m.DenominacionGenerica} ({m.ClaveInstitucional})", cancellationToken);

        var alertas = new List<AlertaPrescripcionDto>();
        var dosisValidada = true;
        var viaValidada = true;

        foreach (var partida in partidas)
        {
            if (!catalogo.TryGetValue(partida.MedicamentoId, out var med))
            {
                continue;
            }

            // 1. Coherencia de la vía con la presentación del catálogo.
            if (!string.IsNullOrWhiteSpace(partida.ViaAdministracion) && med.ViasAdministracion.Count > 0)
            {
                var via = NormalizarVia(partida.ViaAdministracion);
                if (!med.ViasAdministracion.Select(NormalizarVia).Contains(via))
                {
                    viaValidada = false;
                    alertas.Add(Alerta(med, TipoAlertaPrescripcion.ViaNoAutorizada, SeveridadAlertaPrescripcion.Critica,
                        $"La vía {via} no corresponde a {med.DenominacionGenerica} ({med.Presentacion}); vías autorizadas: {string.Join(", ", med.ViasAdministracion)}."));
                }
            }

            // 2. Dosis máxima por toma y por día según el grupo etario.
            var reglas = reglasDosis.Where(r => r.MedicamentoId == med.MedicamentoId).ToList();
            var dosis = LeerDosis(partida.Dosis);
            var verificada = false;

            foreach (var regla in reglas)
            {
                if (dosis is null || ConvertirUnidad(dosis.Value.Cantidad, dosis.Value.Unidad, regla.UnidadMedida) is not { } porToma)
                {
                    continue;
                }

                var esDiaria = NormalizarVia(regla.PeriodoReferencia ?? PeriodoDosis.Dosis) is PeriodoDosis.Dia or "DIARIA" or "24H";
                if (esDiaria && partida.FrecuenciaHoras is not > 0)
                {
                    continue;
                }

                var prescrita = esDiaria ? porToma * 24m / partida.FrecuenciaHoras!.Value : porToma;
                verificada = true;

                if (prescrita > regla.DosisMaxima)
                {
                    alertas.Add(Alerta(med, TipoAlertaPrescripcion.DosisExcedida, SeveridadAlertaPrescripcion.Critica,
                        $"Dosis de {med.DenominacionGenerica} excedida: {Formatear(prescrita)} {regla.UnidadMedida} por {(esDiaria ? "día" : "toma")} " +
                        $"supera el máximo de {Formatear(regla.DosisMaxima)} {regla.UnidadMedida} ({grupo})."));
                    dosisValidada = false;
                }
            }

            if (!verificada)
            {
                dosisValidada = false;
                alertas.Add(Alerta(med, TipoAlertaPrescripcion.DosisNoVerificable, SeveridadAlertaPrescripcion.Informativa,
                    $"Sin regla de dosis máxima aplicable para {med.DenominacionGenerica} ({grupo}) con la dosis '{partida.Dosis}'."));
            }

            // 3. Alertas visuales críticas: alto riesgo y LASA.
            if (med.AltoRiesgo)
            {
                alertas.Add(Alerta(med, TipoAlertaPrescripcion.AltoRiesgo, SeveridadAlertaPrescripcion.Critica,
                    $"{med.DenominacionGenerica} es un medicamento de alto riesgo: requiere doble verificación antes de dispensar."));
            }

            foreach (var lasa in reglasLasa.Where(a => a.MedicamentoId == med.MedicamentoId || a.MedicamentoSimilarId == med.MedicamentoId))
            {
                var similarId = lasa.MedicamentoId == med.MedicamentoId ? lasa.MedicamentoSimilarId : lasa.MedicamentoId;
                var similar = nombresSimilares.GetValueOrDefault(similarId, "otro medicamento");
                alertas.Add(Alerta(med, TipoAlertaPrescripcion.Lasa, SeveridadAlertaPrescripcion.Critica,
                    $"Alerta LASA ({lasa.TipoSimilitud}): {med.DenominacionGenerica} se confunde con {similar}. {lasa.MedidaPrevencion}".Trim(),
                    similar,
                    lasa.MedidaPrevencion));
            }
        }

        return new ResultadoValidacionPrescripcion(
            alertas,
            dosisValidada,
            viaValidada,
            alertas.Any(a => a.Tipo == TipoAlertaPrescripcion.Lasa));
    }

    private static AlertaPrescripcionDto Alerta(
        Medicamento med,
        string tipo,
        string severidad,
        string mensaje,
        string? similar = null,
        string? medida = null) =>
        new(med.ClaveInstitucional, med.DenominacionGenerica, tipo, severidad, mensaje, similar, medida);

    /// <summary>Mayúsculas, sin acentos y con abreviaturas comunes (IV, IM, SC, VO) expandidas.</summary>
    internal static string NormalizarVia(string valor)
    {
        var sinAcentos = new string(valor.Trim().ToUpperInvariant()
            .Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .ToArray());

        return sinAcentos switch
        {
            "IV" or "EV" or "ENDOVENOSA" => "INTRAVENOSA",
            "IM" => "INTRAMUSCULAR",
            "SC" or "SUBCUTANEO" => "SUBCUTANEA",
            "VO" or "VIA ORAL" => "ORAL",
            _ => sinAcentos
        };
    }

    internal static (decimal Cantidad, string Unidad)? LeerDosis(string? dosis)
    {
        if (string.IsNullOrWhiteSpace(dosis))
        {
            return null;
        }

        var m = DosisRegex().Match(dosis);
        if (!m.Success)
        {
            return null;
        }

        var cantidad = decimal.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        return (cantidad, m.Groups[2].Value);
    }

    /// <summary>Convierte entre g, mg y mcg; otras unidades (UI, mL) solo se comparan si coinciden.</summary>
    internal static decimal? ConvertirUnidad(decimal cantidad, string unidadOrigen, string unidadDestino)
    {
        static string Normalizar(string u) => u.Trim().ToLowerInvariant() switch
        {
            "µg" or "ug" or "mcg" => "mcg",
            "mg" => "mg",
            "g" or "gr" => "g",
            "ui" or "u" => "ui",
            "ml" => "ml",
            var otro => otro
        };

        var origen = Normalizar(unidadOrigen);
        var destino = Normalizar(unidadDestino);
        if (origen == destino)
        {
            return cantidad;
        }

        var factorMg = new Dictionary<string, decimal> { ["g"] = 1000m, ["mg"] = 1m, ["mcg"] = 0.001m };
        return factorMg.TryGetValue(origen, out var fo) && factorMg.TryGetValue(destino, out var fd)
            ? cantidad * fo / fd
            : null;
    }

    private static string Formatear(decimal valor) => valor.ToString("0.##", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\s*(\d+(?:[.,]\d+)?)\s*([a-zA-Zµ]+)", RegexOptions.CultureInvariant)]
    private static partial Regex DosisRegex();
}
