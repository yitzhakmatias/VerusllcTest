namespace Verus.Companies.Domain.Exceptions;

/// <summary>
/// Raised when an invariant of the domain model is violated.
/// Translated to HTTP 400 by the API layer's exception middleware, so the
/// domain never needs to know that HTTP exists.
/// </summary>
public sealed class DomainValidationException : Exception
{
    public DomainValidationException(string message)
        : base(message)
    {
    }

    public DomainValidationException(string propertyName, string message)
        : base(message)
    {
        PropertyName = propertyName;
    }

    /// <summary>The offending property, when the failure can be attributed to one.</summary>
    public string? PropertyName { get; }
}
