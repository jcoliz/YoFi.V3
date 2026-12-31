using System.Text.RegularExpressions;
using FluentValidation;
using YoFi.V3.Application.Dto;

namespace YoFi.V3.Application.Validation;

/// <summary>
/// Validates editable custom report definition fields.
/// </summary>
public sealed partial class CustomReportDefinitionEditDtoValidator
    : AbstractValidator<CustomReportDefinitionEditDto>
{
    /// <summary>
    /// Initializes validation rules for custom report definitions.
    /// </summary>
    public CustomReportDefinitionEditDtoValidator()
    {
        RuleFor(report => report.Id)
            .NotEmpty()
            .WithMessage("Report ID is required")
            .Must(id => id is not null && id.Length <= 100)
            .WithMessage("Report ID cannot exceed 100 characters")
            .Must(id => id is not null && CustomReportIdRegex().IsMatch(id))
            .WithMessage("Report ID must start with c- and then use lowercase letters, numbers, and single hyphens, with no trailing hyphen.");

        RuleFor(report => report.Name)
            .NotEmpty()
            .WithMessage("Report name is required")
            .MaximumLength(100)
            .WithMessage("Report name cannot exceed 100 characters");

        RuleFor(report => report.CategoryScope)
            .NotEmpty()
            .WithMessage("Category scope is required")
            .MaximumLength(200)
            .WithMessage("Category scope cannot exceed 200 characters");

        RuleFor(report => report.CategoryColumnHeader)
            .NotEmpty()
            .WithMessage("Category column header is required")
            .MaximumLength(100)
            .WithMessage("Category column header cannot exceed 100 characters");

        RuleFor(report => report.DefaultDepth)
            .InclusiveBetween(1, 4)
            .WithMessage("Display depth must be between 1 and 4");
    }

    [GeneratedRegex(@"^c-[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex CustomReportIdRegex();
}
