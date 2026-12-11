using System.Globalization;

namespace Farmacia.Web.Servicios;

/// <summary>Cómo se muestran en pantalla los valores que regresa la API.</summary>
public static class Formato
{
    private static readonly CultureInfo Mexico = CultureInfo.GetCultureInfo("es-MX");

    // Los catálogos van sin acentos (regla del contrato); en pantalla se muestran con ellos.
    private static readonly Dictionary<string, string> ConAcento = new(StringComparer.Ordinal)
    {
        ["revision"] = "revisión", ["termica"] = "térmica", ["excursion"] = "excursión", ["decision"] = "decisión",
        ["evaluacion"] = "evaluación", ["via"] = "vía", ["dano"] = "daño", ["fisico"] = "físico", ["perdida"] = "pérdida",
        ["fria"] = "fría", ["pediatrico"] = "pediátrico", ["geriatrico"] = "geriátrico", ["critica"] = "crítica",
        ["disfuncion"] = "disfunción", ["hepatico"] = "hepático", ["boveda"] = "bóveda", ["clinicos"] = "clínicos",
        ["minimo"] = "mínimo", ["peticion"] = "petición", ["desviacion"] = "desviación", ["fotoproteccion"] = "fotoprotección",
        ["tecnica"] = "técnica", ["informacion"] = "información", ["validacion"] = "validación", ["urgencias"] = "urgencias",
        ["hospitalizacion"] = "hospitalización", ["quirofano"] = "quirófano", ["quirurgico"] = "quirúrgico",
        ["danado"] = "dañado", ["integro"] = "íntegro", ["conciliacion"] = "conciliación", ["interaccion"] = "interacción",
        ["medica"] = "médica", ["autorizacion"] = "autorización", ["transito"] = "tránsito", ["unica"] = "única", ["administracion"] = "administración", ["automatico"] = "automático"
    };

    /// <summary><c>EXCURSION_TERMICA</c> → <c>Excursión térmica</c>.</summary>
    public static string Texto(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return "—";
        }

        var palabras = valor.Replace('_', ' ').ToLower(Mexico)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => ConAcento.GetValueOrDefault(p, p));
        var texto = string.Join(' ', palabras);
        return char.ToUpper(texto[0], Mexico) + texto[1..];
    }

    /// <summary>Si el valor es un código de catálogo (<c>EXCURSION_TERMICA</c>) lo vuelve legible; si es texto libre, lo deja igual.</summary>
    public static string Legible(string? valor) =>
        valor is not null && valor.Length > 0 && valor.All(c => char.IsUpper(c) || c == '_' || char.IsDigit(c)) ? Texto(valor) : valor ?? "—";

    public static string Fecha(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return "—";
        }

        if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
        {
            return iso.Length <= 10 ? fecha.ToString("dd/MM/yyyy", Mexico) : fecha.ToString("dd/MM/yyyy HH:mm", Mexico);
        }

        return iso;
    }

    public static string Numero(decimal? valor, string unidad = "") =>
        valor is null ? "—" : $"{valor.Value.ToString("0.##", Mexico)}{unidad}";

    /// <summary>Clase de Bootstrap para la etiqueta de un estado o color.</summary>
    public static string ClaseEtiqueta(string? valor) => valor switch
    {
        "VERDE" or "CONFORME" or "EN_RANGO" or "ACEPTADA" or "ACEPTADO" or "APROBADA" or "ACTIVO" or "CONFIRMADA"
            or "ATENDIDO" or "LIBERADO" or "SIN_AJUSTE" or "AUTORIZADO" or "ENTREGADA" or "DESPACHADO"
            or "CANJEADO" or "LISTA_PARA_RECOGER" or "LISTO_PARA_ENTREGA" or "CONCILIADA_REINGRESO" or "ENTREGADO" or "SURTIDA" => "text-bg-success",
        "AMARILLO" or "DESVIACION" or "PENDIENTE" or "PENDIENTE_DECISION" or "EN_PROCESO" or "EN_EVALUACION" or "SOSPECHA"
            or "REQUIERE_REVISION" or "ACEPTADA_PARCIAL" or "INFORMATIVA" or "ENVIADO" or "MODERADA"
            or "PARCIAL_CON_VALE" or "PARCIAL" or "PREPARANDO" or "OBSERVADO" or "CONCILIADA_MERMA"
            or "EN_PREPARACION" or "SOLICITADO" or "PENDIENTE_AUTORIZACION_MEDICA" or "EN_TRANSITO" => "text-bg-warning",
        "ROJO" or "CADUCADO" or "EXCURSION_TERMICA" or "NO_CONFORME" or "RECHAZADA" or "RECHAZADO" or "BLOQUEADO"
            or "RETIRADO" or "CRITICA" or "CANCELADO" or "CANCELADA" or "GRAVE" or "MORTAL" or "SERIA"
            or "VENCIDO" or "VENCIDA" or "CONTRAINDICADA" or "BLOQUEADO_NEFROTOXICIDAD" => "text-bg-danger",
        _ => "text-bg-secondary"
    };
}
