namespace Notrelix.Application.Common.Exceptions;

/// <summary>A well-formed request whose content a rule refuses (HTTP 422), with a stable public code.</summary>
public class UnprocessableException(string message, string errorCode) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;

    /// <summary>Extra members of the public problem (for example why the plan refuses the request).</summary>
    public IReadOnlyDictionary<string, object?> Extensions { get; init; } = new Dictionary<string, object?>();
}
