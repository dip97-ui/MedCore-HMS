namespace MedCore.Domain.Exceptions;

/// <summary>
/// Raised when a business rule is violated. The API layer maps it to a 4xx
/// response with a stable machine-readable code, so callers can branch on the
/// code instead of parsing prose.
/// </summary>
public class DomainException : Exception
{
    public DomainException(string code, string message, int statusCode = 400) : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }

    public string Code { get; }

    public int StatusCode { get; }

    public static DomainException NotFound(string what, object key) =>
        new("NOT_FOUND", $"{what} '{key}' was not found.", 404);

    public static DomainException Forbidden(string message = "You are not allowed to perform this action.") =>
        new("FORBIDDEN", message, 403);

    public static DomainException Conflict(string code, string message) => new(code, message, 409);

    public static DomainException Validation(string code, string message) => new(code, message, 422);
}
