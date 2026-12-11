namespace Farmacia.Dispensacion.Api.Swagger;

/// <summary>Texto que Swagger muestra arriba de la lista de endpoints.</summary>
public static class DocumentacionSwagger
{
    public const string Descripcion = """
        Servicio de Farmacias de Hospitalin TAI. Cada endpoint trae un ejemplo ya lleno: solo pulsa **Execute**.

        **Cómo probar**

        1. En `POST /api/auth/token` pulsa **Execute**. El ejemplo pide un token de `FAR_FARMACEUTICO`; cambia `rol` según el endpoint.
        2. Copia el `accessToken` de la respuesta, pulsa **Authorize** (arriba a la derecha), pégalo y acepta.
        3. Prueba cualquier endpoint. Cada uno dice qué **rol del token** necesita; si responde 403, pide otro token con ese rol.
        4. Las rutas con folio (`{folioReceta}`, `{folioVale}`, `{folioDespacho}`…) se llenan solas con el último folio que regresó la API.
           Después de crear algo, **recarga la página** para que aparezca. El token se conserva al recargar.

        **Roles:** `FAR_AUXILIAR`, `FAR_FARMACEUTICO`, `FAR_RESPONSABLE_SANITARIO`, `FAR_SUPERVISOR` y `SERVICIO` (otros módulos, endpoints FAR-1 a FAR-12).

        **Flujo sugerido:** recibir una receta (`POST /api/recetas`) → entregarla (`POST /api/recetas/{folioReceta}/entregar`).
        Para ver un vale, pide insulina glargina (`010000415000`), que no tiene existencia.
        """;
}
