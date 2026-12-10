namespace Farmacia.Dispensacion.Application.Common.Models;

/// <summary>
/// Envoltorio oficial de petición/respuesta según Sección 3 de CONTRATO-HOSPITAL.md.
/// </summary>
public sealed record ContratoEnvelope<T>(ContratoData<T> Data);

public sealed record ContratoData<T>(string Type, T Attributes);

public sealed record ContratoErrorResponse(IReadOnlyList<ContratoErrorItem> Errors);

public sealed record ContratoErrorItem(
    string Code,
    string Title,
    string Detail,
    int Status);

public static class ContratoHelper
{
    public static ContratoEnvelope<T> Envolver<T>(string type, T attributes) =>
        new(new ContratoData<T>(type, attributes));
}
