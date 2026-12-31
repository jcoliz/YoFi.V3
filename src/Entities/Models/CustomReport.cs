using System.ComponentModel.DataAnnotations;
using YoFi.V3.Entities.Tenancy.Models;

namespace YoFi.V3.Entities.Models;

/// <summary>
/// Represents a tenant-scoped, user-defined report definition.
/// </summary>
/// <remarks>
/// Custom report IDs are stored in a reserved <c>c-</c> namespace. Report
/// calculation defaults and category scope are persisted, while transient year
/// and display overrides remain in user preferences.
/// </remarks>
public record CustomReport : BaseTenantModel
{
    /// <summary>
    /// Stable report route ID in the custom <c>c-</c> namespace.
    /// </summary>
    [Required]
    [MaxLength(100)]
    [RegularExpression(@"^c-[a-z0-9]+(?:-[a-z0-9]+)*$")]
    public string ReportId { get; set; } = string.Empty;

    /// <summary>
    /// Display name for the custom report.
    /// </summary>
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Category scope for report aggregation: <c>*</c>, <c>Expenses</c>,
    /// or a sanitized category root.
    /// </summary>
    [Required]
    [MaxLength(200)]
    public string CategoryScope { get; set; } = string.Empty;

    /// <summary>
    /// Heading used for the category column.
    /// </summary>
    [Required]
    [MaxLength(100)]
    public string CategoryColumnHeader { get; set; } = "Category";

    /// <summary>
    /// Default number of category levels shown below the report filter root.
    /// </summary>
    [Range(1, 4)]
    public int DefaultDepth { get; set; } = 1;

    /// <summary>
    /// Whether monthly amount columns are shown by default.
    /// </summary>
    public bool HasMonthColumns { get; set; }

    /// <summary>
    /// Whether uncategorized splits are included in the report.
    /// </summary>
    public bool IncludesUncategorized { get; set; }

    /// <summary>
    /// Whether sibling categories are sorted in descending signed total order.
    /// </summary>
    public bool SortDescending { get; set; }

    /// <summary>
    /// UTC timestamp assigned when the custom report is created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// UTC timestamp assigned when the custom report is created or modified.
    /// </summary>
    public DateTimeOffset ModifiedAt { get; set; }

    /// <summary>
    /// Navigation property to the parent tenant.
    /// </summary>
    public virtual Tenant? Tenant { get; set; }
}
