namespace KhayaMap.Application.Exceptions;

// Expected application failures are translated into HTTP ProblemDetails by the API boundary.
public sealed class OperationException(int statusCode, string message) : Exception(message)
{ public int StatusCode { get; } = statusCode; }
