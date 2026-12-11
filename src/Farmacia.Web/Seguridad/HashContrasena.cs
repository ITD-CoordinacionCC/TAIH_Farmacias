using System.Security.Cryptography;

namespace Farmacia.Web.Seguridad;

/// <summary>
/// Hash de contraseñas con PBKDF2-SHA256. Formato: <c>PBKDF2$iteraciones$salBase64$hashBase64</c>.
/// </summary>
public static class HashContrasena
{
    private const string Prefijo = "PBKDF2";
    private const int IteracionesPorDefecto = 210_000;
    private const int BytesSal = 16;
    private const int BytesHash = 32;

    public static string Generar(string contrasena)
    {
        var sal = RandomNumberGenerator.GetBytes(BytesSal);
        var hash = Rfc2898DeriveBytes.Pbkdf2(contrasena, sal, IteracionesPorDefecto, HashAlgorithmName.SHA256, BytesHash);
        return $"{Prefijo}${IteracionesPorDefecto}${Convert.ToBase64String(sal)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verificar(string contrasena, string? hashGuardado)
    {
        if (string.IsNullOrWhiteSpace(hashGuardado))
        {
            return false;
        }

        var partes = hashGuardado.Split('$');
        if (partes.Length != 4 || partes[0] != Prefijo || !int.TryParse(partes[1], out var iteraciones) || iteraciones <= 0)
        {
            return false;
        }

        try
        {
            var sal = Convert.FromBase64String(partes[2]);
            var esperado = Convert.FromBase64String(partes[3]);
            var calculado = Rfc2898DeriveBytes.Pbkdf2(contrasena, sal, iteraciones, HashAlgorithmName.SHA256, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(calculado, esperado);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
