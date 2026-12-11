using System.Net;
using Farmacia.Web.Seguridad;
using Farmacia.Web.Servicios;

namespace Farmacia.Web.Tests;

public sealed class ServiciosTests
{
    [Fact]
    public void LeerErrores_FormatoDelContrato_RegresaCadaDetalle()
    {
        var errores = FarmaciaApiClient.LeerErrores(
            """{"errors":[{"code":"A","detail":"Primero"},{"code":"B","detail":"Segundo"}]}""", HttpStatusCode.Conflict);

        Assert.Equal(["Primero", "Segundo"], errores);
    }

    [Fact]
    public void LeerErrores_ValidacionDeAspNet_RegresaLosMensajesDeCadaCampo()
    {
        var errores = FarmaciaApiClient.LeerErrores(
            """{"title":"One or more validation errors occurred.","status":400,"errors":{"Data.Type":["The Type field is required."]}}""",
            HttpStatusCode.BadRequest);

        Assert.Equal(["The Type field is required."], errores);
    }

    [Theory]
    [InlineData("", HttpStatusCode.Forbidden, "Tu rol no tiene permiso para esta operación.")]
    [InlineData("<html>Not found</html>", HttpStatusCode.NotFound, "No se encontró el registro.")]
    [InlineData("{}", HttpStatusCode.InternalServerError, "La API de Farmacia respondió con un error (500).")]
    public void LeerErrores_SinDetalle_UsaUnMensajeSegunElCodigo(string cuerpo, HttpStatusCode codigo, string esperado)
    {
        Assert.Equal([esperado], FarmaciaApiClient.LeerErrores(cuerpo, codigo));
    }

    [Fact]
    public void Ruta_OmiteLosFiltrosVaciosYEscapaLosValores()
    {
        var ruta = FarmaciaApiClient.Ruta("api/custodias", ("almacen", "Subalmacén Urgencias"), ("estado", null), ("color", " "));

        Assert.Equal("api/custodias?almacen=Subalmac%C3%A9n%20Urgencias", ruta);
    }

    [Fact]
    public void HashContrasena_VerificaSoloLaContrasenaCorrecta()
    {
        var hash = HashContrasena.Generar("Secreta-123");

        Assert.StartsWith("PBKDF2$", hash);
        Assert.True(HashContrasena.Verificar("Secreta-123", hash));
        Assert.False(HashContrasena.Verificar("secreta-123", hash));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("texto-plano")]
    [InlineData("PBKDF2$x$sal$hash")]
    [InlineData("PBKDF2$1000$no-es-base64$tampoco")]
    public void HashContrasena_HashMalFormado_NoValida(string? hash)
    {
        Assert.False(HashContrasena.Verificar("lo-que-sea", hash));
    }

    [Theory]
    [InlineData("EXCURSION_TERMICA", "Excursión térmica")]
    [InlineData("REQUIERE_REVISION", "Requiere revisión")]
    [InlineData("VERDE", "Verde")]
    [InlineData(null, "—")]
    public void Formato_Texto_VuelveLegiblesLosCatalogos(string? valor, string esperado)
    {
        Assert.Equal(esperado, Formato.Texto(valor));
    }

    [Fact]
    public void Formato_Legible_DejaElTextoLibreComoEsta()
    {
        Assert.Equal("Empaque roto en tránsito", Formato.Legible("Empaque roto en tránsito"));
        Assert.Equal("Excursión térmica", Formato.Legible("EXCURSION_TERMICA"));
    }
}
