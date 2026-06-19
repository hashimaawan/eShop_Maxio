using System.Net;

namespace eShop.Subscriptions.API.Services;

/// <summary>
/// Typed error raised by <see cref="MaxioClient"/> when Maxio rejects a request or is
/// unreachable. The API layer maps this to a Problem / validation response so a provider
/// failure never persists a phantom subscription in eShop.
/// </summary>
public sealed class MaxioApiException : Exception
{
    public MaxioApiException(HttpStatusCode? statusCode, string message, IReadOnlyList<string> errors)
        : base(message)
    {
        StatusCode = statusCode;
        Errors = errors;
    }

    /// <summary>The HTTP status returned by Maxio, or null if the call never completed.</summary>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>Human-readable error messages extracted from Maxio's error body.</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>True when Maxio returned 422 (validation), e.g. illegal lifecycle transition.</summary>
    public bool IsValidation => StatusCode == HttpStatusCode.UnprocessableEntity;

    /// <summary>True when the referenced entity was not found.</summary>
    public bool IsNotFound => StatusCode == HttpStatusCode.NotFound;
}
