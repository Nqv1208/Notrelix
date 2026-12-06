using FluentAssertions;
using Notrelix.Domain.WorkManagement.Fields;

namespace Notrelix.Domain.Tests.Automation.Actions;

/// <summary>
/// UC-AUT-D04: the value a Set-field action stores is typed by the field. The web editor sends text as a JSON string
/// (so "007" stays "007"), a number as a JSON number, a checkbox as a boolean and a date as a round-trip date text;
/// the Work Management validator accepts exactly those and refuses a value of another kind (a terminal target rejection).
/// </summary>
public class AutomationFieldValueEncodingTests
{
    private static void Validate(string json, FieldType type) =>
        FieldValueValidator.Validate(FieldValue.Create(JsonValue.Create(json)), type, FieldSettings.Empty());

    [Theory]
    [InlineData("\"007\"", FieldType.Text)]
    [InlineData("\"12\"", FieldType.Text)]
    [InlineData("7", FieldType.Number)]
    [InlineData("12.5", FieldType.Number)]
    [InlineData("true", FieldType.Checkbox)]
    [InlineData("false", FieldType.Checkbox)]
    [InlineData("\"2026-10-12T00:00:00Z\"", FieldType.Date)]
    public void TheEncodingTheEditorSends_IsAcceptedByItsFieldType(string json, FieldType type) =>
        FluentActions.Invoking(() => Validate(json, type)).Should().NotThrow();

    [Theory]
    [InlineData("7", FieldType.Text)]
    [InlineData("\"7\"", FieldType.Number)]
    [InlineData("\"true\"", FieldType.Checkbox)]
    [InlineData("1", FieldType.Checkbox)]
    [InlineData("\"12/10/2026\"", FieldType.Date)]
    [InlineData("20261012", FieldType.Date)]
    public void AValueOfAnotherKind_IsRefused(string json, FieldType type) =>
        FluentActions.Invoking(() => Validate(json, type)).Should().Throw<Exception>();
}
