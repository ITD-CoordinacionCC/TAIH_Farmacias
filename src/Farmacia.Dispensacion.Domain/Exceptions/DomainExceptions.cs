namespace Farmacia.Dispensacion.Domain.Exceptions;

/// <summary>
/// Excepción base del dominio farmacéutico con código estructurado para errores de API.
/// </summary>
public abstract class DomainException : Exception
{
    public string Code { get; }
    public int StatusCode { get; }

    protected DomainException(string code, string message, int statusCode) : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }
}

public sealed class NotFoundException : DomainException
{
    public NotFoundException(string code, string message) : base(code, message, 404)
    {
    }
}

public sealed class BusinessRuleException : DomainException
{
    public BusinessRuleException(string code, string message, int statusCode = 409)
        : base(code, message, statusCode)
    {
    }
}

public sealed class ConcurrencyConflictException : DomainException
{
    public ConcurrencyConflictException(string code, string message) : base(code, message, 409)
    {
    }
}

public sealed class ForbiddenAccessException : DomainException
{
    public ForbiddenAccessException(string message = "El rol autenticado no tiene permiso para ejecutar esta operación.")
        : base("ACCESO_DENEGADO", message, 403)
    {
    }
}
