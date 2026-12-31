using NUnit.Framework;
using YoFi.V3.Application.Dto;
using YoFi.V3.Application.Validation;

namespace YoFi.V3.Tests.Unit.Validation;

[TestFixture]
public class CustomReportDefinitionEditDtoValidatorTests
{
    private CustomReportDefinitionEditDtoValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CustomReportDefinitionEditDtoValidator();
    }

    [TestCase("c-expenses-1")]
    [TestCase("c-home-utilities-2")]
    public void Validate_ValidCustomReportId_Passes(string reportId)
    {
        var dto = ValidDto(reportId);

        var result = _validator.Validate(dto);

        Assert.That(result.IsValid, Is.True);
    }

    [TestCase("")]
    [TestCase("expenses-1")]
    [TestCase("C-expenses-1")]
    [TestCase("c-expenses-")]
    [TestCase("c-Expenses")]
    public void Validate_InvalidCustomReportId_Fails(string reportId)
    {
        var dto = ValidDto(reportId);

        var result = _validator.Validate(dto);

        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Errors.Any(error =>
            error.PropertyName == nameof(CustomReportDefinitionEditDto.Id)), Is.True);
    }

    [Test]
    public void Validate_NameAndCategoryLimitsFailAtBoundaries()
    {
        var dto = new CustomReportDefinitionEditDto(
            "c-expenses-1",
            new string('A', 101),
            new string('B', 201),
            new string('C', 101),
            5,
            false,
            false,
            false);

        var result = _validator.Validate(dto);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Errors.Any(error =>
                error.PropertyName == nameof(CustomReportDefinitionEditDto.Name)), Is.True);
            Assert.That(result.Errors.Any(error =>
                error.PropertyName == nameof(CustomReportDefinitionEditDto.CategoryScope)), Is.True);
            Assert.That(result.Errors.Any(error =>
                error.PropertyName == nameof(CustomReportDefinitionEditDto.CategoryColumnHeader)), Is.True);
            Assert.That(result.Errors.Any(error =>
                error.PropertyName == nameof(CustomReportDefinitionEditDto.DefaultDepth)), Is.True);
        }
    }

    private static CustomReportDefinitionEditDto ValidDto(string reportId)
        => new(
            reportId,
            "Household",
            "Home",
            "Household",
            2,
            true,
            false,
            true);
}
