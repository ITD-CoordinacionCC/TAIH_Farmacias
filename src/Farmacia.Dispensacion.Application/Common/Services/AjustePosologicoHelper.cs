using System.Text.RegularExpressions;
using Farmacia.Dispensacion.Domain.Enums;

namespace Farmacia.Dispensacion.Application.Common.Services;

public sealed record LaboratoriosClinicos(
    decimal? Tfg,
    decimal? CreatininaSerica,
    decimal? Alt,
    decimal? Ast,
    decimal? BilirrubinaTotal,
    string? ChildPugh);

public sealed record SugerenciaAjusteDto(
    string ClaveMedicamento,
    string NombreMedicamento,
    string Tipo,
    string Recomendacion,
    decimal? DosisActualDiariaMg,
    decimal? DosisSugeridaDiariaMg,
    int? PorcentajeReduccion,
    bool Contraindicado);

public sealed record MedicamentoRecetado(
    string ClaveMedicamento,
    string NombreMedicamento,
    string Dosis,
    string? Frecuencia);

/// <summary>
/// Motor de ajuste posológico por disfunción renal o hepática (CDU-12).
/// Hospitalin.sql no tiene tabla para estas reglas: el catálogo vive aquí hasta que CDU-30 lo administre en la base.
/// </summary>
public static partial class AjustePosologicoHelper
{
    /// <summary>Límite superior normal de ALT/AST (U/L) para considerar elevación significativa (3 veces).</summary>
    private const decimal LimiteTransaminasas = 40m;

    private sealed record ReglaAjuste(
        string Clave,
        string Tipo,
        decimal? TfgMenorA,
        string? FuncionHepaticaMinima,
        decimal? DosisMaximaDiariaMg,
        int? PorcentajeReduccion,
        bool Contraindicado,
        string Recomendacion);

    // Ordenadas de la más estricta a la menos estricta dentro de cada medicamento y tipo.
    private static readonly IReadOnlyList<ReglaAjuste> Catalogo =
    [
        new("010000104200", TipoAjustePosologico.Renal, 30m, null, null, null, true,
            "Suspender metformina: TFG < 30 mL/min/1.73 m² (riesgo de acidosis láctica)."),
        new("010000104200", TipoAjustePosologico.Renal, 45m, null, 1000m, null, false,
            "Reducir metformina a un máximo de 1 g al día y vigilar la función renal (TFG 30-44)."),
        new("010000010400", TipoAjustePosologico.Hepatico, null, FuncionOrganica.DisfuncionGrave, null, null, true,
            "Evitar paracetamol en insuficiencia hepática grave."),
        new("010000010400", TipoAjustePosologico.Hepatico, null, FuncionOrganica.DisfuncionModerada, 2000m, null, false,
            "Limitar paracetamol a un máximo de 2 g al día por disfunción hepática."),
        new("010000210200", TipoAjustePosologico.Renal, 30m, null, null, 50, false,
            "Reducir morfina 50 % y espaciar a cada 6-8 h; vigilar sedación y depresión respiratoria (TFG < 30)."),
        new("010000210200", TipoAjustePosologico.Hepatico, null, FuncionOrganica.DisfuncionModerada, null, 50, false,
            "Reducir morfina 50 % por disfunción hepática; titular según respuesta."),
        new("010000415000", TipoAjustePosologico.Renal, 30m, null, null, 25, false,
            "Reducir insulina 25 % y vigilar glucemia por riesgo de hipoglucemia (TFG < 30)."),
        new("010000412200", TipoAjustePosologico.Renal, 30m, null, null, null, true,
            "Evitar medio de contraste yodado sin protocolo de nefroprotección (TFG < 30)."),
    ];

    /// <summary>
    /// TFG reportada o, si solo hay creatinina, una estimación por rangos (aproximación sin edad ni sexo).
    /// </summary>
    public static decimal? TfgEfectiva(LaboratoriosClinicos labs) => labs.Tfg ?? labs.CreatininaSerica switch
    {
        null => null,
        >= 3.0m => 25m,
        >= 2.0m => 40m,
        >= 1.5m => 55m,
        _ => 90m
    };

    public static string ClasificarRenal(LaboratoriosClinicos labs) => TfgEfectiva(labs) switch
    {
        null => FuncionOrganica.SinDatos,
        < 30m => FuncionOrganica.DisfuncionGrave,
        < 60m => FuncionOrganica.DisfuncionModerada,
        _ => FuncionOrganica.Normal
    };

    public static string ClasificarHepatica(LaboratoriosClinicos labs)
    {
        var childPugh = labs.ChildPugh?.Trim().ToUpperInvariant();
        if (childPugh is "C") return FuncionOrganica.DisfuncionGrave;
        if (childPugh is "B") return FuncionOrganica.DisfuncionModerada;
        if (labs.BilirrubinaTotal > 3m) return FuncionOrganica.DisfuncionGrave;
        if (labs.BilirrubinaTotal > 2m || labs.Alt > 3 * LimiteTransaminasas || labs.Ast > 3 * LimiteTransaminasas)
        {
            return FuncionOrganica.DisfuncionModerada;
        }

        return childPugh is "A" || labs.Alt is not null || labs.Ast is not null || labs.BilirrubinaTotal is not null
            ? FuncionOrganica.Normal
            : FuncionOrganica.SinDatos;
    }

    public static IReadOnlyList<SugerenciaAjusteDto> Sugerir(
        IReadOnlyList<MedicamentoRecetado> medicamentos,
        LaboratoriosClinicos labs)
    {
        var tfg = TfgEfectiva(labs);
        var hepatica = ClasificarHepatica(labs);
        var sugerencias = new List<SugerenciaAjusteDto>();

        foreach (var med in medicamentos)
        {
            var actualDiaria = DosisDiariaMg(med.Dosis, med.Frecuencia);

            foreach (var tipo in new[] { TipoAjustePosologico.Renal, TipoAjustePosologico.Hepatico })
            {
                var regla = Catalogo.FirstOrDefault(r => r.Clave == med.ClaveMedicamento && r.Tipo == tipo && Aplica(r, tfg, hepatica));
                if (regla is null)
                {
                    continue;
                }

                decimal? sugerida = regla.Contraindicado
                    ? 0m
                    : regla.PorcentajeReduccion is { } pct && actualDiaria is { } a
                        ? decimal.Round(a * (100 - pct) / 100m, 2)
                        : regla.DosisMaximaDiariaMg;

                // Si la dosis actual ya está dentro del máximo ajustado, no hace falta sugerir nada.
                if (!regla.Contraindicado && regla.PorcentajeReduccion is null
                    && actualDiaria is { } actual && actual <= regla.DosisMaximaDiariaMg)
                {
                    continue;
                }

                sugerencias.Add(new SugerenciaAjusteDto(
                    med.ClaveMedicamento,
                    med.NombreMedicamento,
                    tipo,
                    regla.Recomendacion,
                    actualDiaria,
                    sugerida,
                    regla.PorcentajeReduccion,
                    regla.Contraindicado));
            }
        }

        return sugerencias;
    }

    private static bool Aplica(ReglaAjuste regla, decimal? tfg, string funcionHepatica) => regla.Tipo switch
    {
        TipoAjustePosologico.Renal => tfg is { } t && regla.TfgMenorA is { } limite && t < limite,
        _ => regla.FuncionHepaticaMinima switch
        {
            FuncionOrganica.DisfuncionGrave => funcionHepatica == FuncionOrganica.DisfuncionGrave,
            FuncionOrganica.DisfuncionModerada => funcionHepatica is FuncionOrganica.DisfuncionModerada or FuncionOrganica.DisfuncionGrave,
            _ => false
        }
    };

    /// <summary>Dosis diaria en mg a partir de la dosis por toma y la frecuencia guardada en la receta ("Cada 12 h").</summary>
    internal static decimal? DosisDiariaMg(string? dosis, string? frecuencia)
    {
        if (ValidacionPrescripcionHelper.LeerDosis(dosis) is not { } leida
            || ValidacionPrescripcionHelper.ConvertirUnidad(leida.Cantidad, leida.Unidad, "mg") is not { } porToma)
        {
            return null;
        }

        var horas = frecuencia is null ? null : HorasRegex().Match(frecuencia) is { Success: true } m ? int.Parse(m.Value) : (int?)null;
        return horas is > 0 ? decimal.Round(porToma * 24m / horas.Value, 2) : null;
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex HorasRegex();
}
