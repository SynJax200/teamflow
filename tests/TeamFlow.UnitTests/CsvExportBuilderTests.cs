using FluentAssertions;
using TeamFlow.Infrastructure.Exports;

namespace TeamFlow.UnitTests;

public sealed class CsvExportBuilderTests
{
    [Theory]
    [InlineData("=1+1")]
    [InlineData("+SUM(A1:A2)")]
    [InlineData("-1+2")]
    [InlineData("@SUM(A1:A2)")]
    [InlineData("  =HYPERLINK(\"https://example.com\")")]
    public void Spreadsheet_formula_prefixes_are_neutralized(string value)
    {
        var escaped = CsvExportBuilder.Escape(value);
        escaped.Should().StartWith("\"'").And.EndWith("\"");
    }

    [Fact]
    public void Quotes_are_escaped_and_plain_text_is_unchanged()
    {
        CsvExportBuilder.Escape("Say \"hello\"").Should().Be("\"Say \"\"hello\"\"\"");
        CsvExportBuilder.Escape("Regular task").Should().Be("\"Regular task\"");
    }
}
