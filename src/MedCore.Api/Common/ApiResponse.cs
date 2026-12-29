namespace MedCore.Api.Common;

public record ApiError(string Code, string Message, IReadOnlyDictionary<string, string[]>? Details = null);

public class ApiResponse<T>
{
    public bool Success { get; init; } = true;
    public T? Data { get; init; }
    public string Message { get; init; } = "OK";
    public object? Meta { get; init; }

    public static ApiResponse<T> Ok(T data, string message = "OK") => new() { Data = data, Message = message };
}

public class ApiFailure
{
    public bool Success => false;
    public required ApiError Error { get; init; }
}
