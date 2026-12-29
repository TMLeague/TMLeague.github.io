// AI generated code.

using FluentAssertions;
using TMGameImporter.Services.Import;

namespace TMGameImporter.Tests;

public class ImportReportTests
{
    [Fact]
    public void Should_Summarize_Import_Outcome()
    {
        var report = new ImportReport();
        report.GameImported(1);
        report.GameImported(2);
        report.GameImported(2); // same game in two divisions counts once
        report.GameSkipped(3);
        report.GameFailed(4, "log cannot be fetched");
        report.Warning("Game 5: 2 log row(s) skipped because of an unknown phase");
        report.Warning("Game 5: 2 log row(s) skipped because of an unknown phase");

        report.ImportedCount.Should().Be(2);
        report.SkippedCount.Should().Be(1);
        report.FailureCount.Should().Be(1);
        report.WarningCount.Should().Be(1);
        report.HasProblems.Should().BeTrue();

        var markdown = report.ToMarkdown();
        markdown.Should().Contain("## TMGameImporter summary");
        markdown.Should().Contain("| Imported | 2 |");
        markdown.Should().Contain("| Failed | 1 |");
        markdown.Should().Contain("- Game 4: log cannot be fetched");
        markdown.Should().Contain("- Game 5: 2 log row(s) skipped");
    }

    [Fact]
    public void Should_Have_No_Problems_When_Everything_Imported_Or_Skipped()
    {
        var report = new ImportReport();
        report.GameImported(1);
        report.GameSkipped(2);

        report.HasProblems.Should().BeFalse();
        report.ToMarkdown().Should().NotContain("Failed games");
    }

    [Fact]
    public void Should_Be_Total_Failure_Only_When_Every_Attempted_Game_Failed()
    {
        var singleFailure = new ImportReport();
        singleFailure.GameImported(1);
        singleFailure.GameFailed(2, "log cannot be fetched");
        singleFailure.IsTotalFailure.Should().BeFalse();

        var totalFailure = new ImportReport();
        totalFailure.GameSkipped(1); // finished/manual games are not attempts
        totalFailure.GameFailed(2, "log cannot be fetched");
        totalFailure.GameFailed(3, "data cannot be fetched");
        totalFailure.IsTotalFailure.Should().BeTrue();

        var nothingAttempted = new ImportReport();
        nothingAttempted.GameSkipped(1);
        nothingAttempted.IsTotalFailure.Should().BeFalse();
    }
}
