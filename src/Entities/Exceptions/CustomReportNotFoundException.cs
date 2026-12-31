namespace YoFi.V3.Entities.Exceptions;

/// <summary>
/// Exception thrown when a custom report is not found in the current tenant.
/// </summary>
public sealed class CustomReportNotFoundException : ResourceNotFoundException
{
    /// <inheritdoc/>
    public override string ResourceType => "Custom report";

    /// <summary>
    /// Initializes an exception for a custom report route ID.
    /// </summary>
    public CustomReportNotFoundException(string reportId)
        : base(Guid.Empty, $"Custom report '{reportId}' was not found.")
    {
    }

    /// <summary>
    /// Initializes an exception for a custom report stable key.
    /// </summary>
    public CustomReportNotFoundException(Guid key)
        : base(key)
    {
    }
}
