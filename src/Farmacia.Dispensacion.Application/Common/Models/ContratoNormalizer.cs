using System.Globalization;
using System.Text.RegularExpressions;

namespace Farmacia.Dispensacion.Application.Common.Models;

/// <summary>
/// Utilidades compartidas de normalización y trazabilidad según CONTRATO-HOSPITAL.md e INTEGRACION-FARMACIA.md.
/// </summary>
public static partial class ContratoNormalizer
{
    private static readonly HashSet<string> ModulosPermitidos =
    [
        "CE", "URG", "HOS", "QX", "IMG", "BS", "FAR", "TS", "ALM", "SEG", "EXP", "OTRO"
    ];

    /// <summary>
    /// Normaliza claves institucionales removiendo puntos, guiones o espacios (ej. 010.000.0242.00 -> 010000024200).
    /// </summary>
    public static string NormalizarClave(string? clave)
    {
        if (string.IsNullOrWhiteSpace(clave))
        {
            return string.Empty;
        }

        return clave.Trim()
            .Replace(".", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace(" ", string.Empty, StringComparison.Ordinal);
    }

    public static bool EsClaveValida(string? clave)
    {
        var normalizada = NormalizarClave(clave);
        return ClaveRegex().IsMatch(normalizada);
    }

    /// <summary>
    /// Acepta tanto siglas oficiales (CE, QX, URG) como nombres completos de módulo para facilitar integración ciega.
    /// </summary>
    public static string NormalizarModulo(string? modulo)
    {
        if (string.IsNullOrWhiteSpace(modulo))
        {
            return string.Empty;
        }

        var limpio = modulo.Trim().ToUpperInvariant()
            .Replace("Á", "A", StringComparison.Ordinal)
            .Replace("É", "E", StringComparison.Ordinal)
            .Replace("Í", "I", StringComparison.Ordinal)
            .Replace("Ó", "O", StringComparison.Ordinal)
            .Replace("Ú", "U", StringComparison.Ordinal)
            .Replace(" ", "_", StringComparison.Ordinal)
            .Replace("-", "_", StringComparison.Ordinal);

        return limpio switch
        {
            "CE" or "CONSULTA_EXTERNA" or "CONSULTAEXTERNA" => "CE",
            "URG" or "URGENCIAS" => "URG",
            // Piso Hospitalario se identifica como PH; el contrato y Seguridad usan HOS. Se aceptan los dos.
            "HOS" or "PH" or "HOSPITALIZACION" or "PISO" or "PISO_HOSPITALARIO" => "HOS",
            "QX" or "QUIROFANO" => "QX",
            "IMG" or "IMAGENOLOGIA" => "IMG",
            "BS" or "BANCO_SANGRE" or "BANCO_DE_SANGRE" or "BANCOSANGRE" => "BS",
            "FAR" or "FARMACIA" or "SERVICIO_DE_FARMACIAS" or "FARMACIAS" => "FAR",
            "TS" or "TRABAJO_SOCIAL" => "TS",
            "ALM" or "ALMACEN" => "ALM",
            "SEG" or "SEGURIDAD" or "SEGURIDAD_INFORMATICA" => "SEG",
            "EXP" or "EXPEDIENTE" or "EXPEDIENTE_CLINICO" => "EXP",
            _ => limpio
        };
    }

    public static bool EsModuloValido(string? modulo)
    {
        var norm = NormalizarModulo(modulo);
        return ModulosPermitidos.Contains(norm);
    }

    public static string ConstruirMarcaReferencia(string moduloNormalizado, string folioReferencia) =>
        $"[REF:{moduloNormalizado}:{folioReferencia.Trim()}]";

    public static string ConstruirMarcaFolio(string folio) =>
        $"[FOLIO:{folio.Trim()}]";

    public static string? ExtraerFolioDeObservaciones(string? observaciones)
    {
        if (string.IsNullOrWhiteSpace(observaciones))
        {
            return null;
        }

        const string prefijo = "[FOLIO:";
        var inicio = observaciones.IndexOf(prefijo, StringComparison.Ordinal);
        if (inicio < 0)
        {
            return null;
        }

        var fin = observaciones.IndexOf(']', inicio + prefijo.Length);
        return fin > inicio
            ? observaciones.Substring(inicio + prefijo.Length, fin - inicio - prefijo.Length)
            : null;
    }

    public static string GenerarFolio(string subprefijo)
    {
        var fecha = DateTime.Now.ToString("yyMMdd", CultureInfo.InvariantCulture);
        var sufijo = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        return $"FAR-{subprefijo}-{fecha}-{sufijo}";
    }

    public static string FormatearFechaHora(DateTimeOffset fecha) =>
        fecha.ToLocalTime().ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

    [GeneratedRegex("^[0-9]{12,14}$")]
    private static partial Regex ClaveRegex();
}
