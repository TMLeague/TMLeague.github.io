// AI generated code.

using Microsoft.Extensions.Logging;
using System.Text;

namespace TMGameImporter.Services.Import;

/// <summary>
/// Collects the outcome of an import run, so failures that are only logged
/// as warnings/errors do not pass unnoticed. At the end of the run the
/// summary is logged and, on GitHub Actions, appended to the step summary
/// (GITHUB_STEP_SUMMARY) with a ::warning:: annotation when something failed.
/// A single failed game does not fail the workflow (games are sometimes
/// temporarily unavailable), but when every attempted game failed, the
/// importer exits with a non-zero code so the workflow run is marked failed.
/// </summary>
internal class ImportReport
{
    private readonly Lock _lock = new();
    private readonly HashSet<int> _importedGames = [];
    private readonly HashSet<int> _skippedGames = [];
    private readonly List<string> _failures = [];
    private readonly List<string> _warnings = [];

    public int ImportedCount { get { lock (_lock) return _importedGames.Count; } }
    public int SkippedCount { get { lock (_lock) return _skippedGames.Count; } }
    public int FailureCount { get { lock (_lock) return _failures.Count; } }
    public int WarningCount { get { lock (_lock) return _warnings.Count; } }
    public bool HasProblems => FailureCount > 0 || WarningCount > 0;

    /// <summary>
    /// Every game that was actually attempted (not skipped as finished/manual)
    /// failed to import. That points to a systemic problem (site down, format
    /// changed, auth broken) rather than one temporarily unavailable game.
    /// </summary>
    public bool IsTotalFailure => ImportedCount == 0 && FailureCount > 0;

    public void GameImported(int gameId)
    {
        lock (_lock)
            _importedGames.Add(gameId);
    }

    /// <summary>Game not fetched on purpose: already finished or created manually.</summary>
    public void GameSkipped(int gameId)
    {
        lock (_lock)
            _skippedGames.Add(gameId);
    }

    public void GameFailed(int gameId, string reason) =>
        Add(_failures, $"Game {gameId}: {reason}");

    public void Warning(string message) =>
        Add(_warnings, message);

    private void Add(List<string> entries, string entry)
    {
        lock (_lock)
        {
            if (!entries.Contains(entry))
                entries.Add(entry);
        }
    }

    public string ToMarkdown()
    {
        lock (_lock)
        {
            var summary = new StringBuilder();
            summary.AppendLine("## TMGameImporter summary");
            summary.AppendLine();
            summary.AppendLine("| Result | Games |");
            summary.AppendLine("| --- | ---: |");
            summary.AppendLine($"| Imported | {_importedGames.Count} |");
            summary.AppendLine($"| Skipped (finished or manual) | {_skippedGames.Count} |");
            summary.AppendLine($"| Failed | {_failures.Count} |");
            summary.AppendLine($"| Warnings | {_warnings.Count} |");

            if (_failures.Count > 0)
            {
                summary.AppendLine();
                summary.AppendLine("### Failed games");
                foreach (var failure in _failures)
                    summary.AppendLine($"- {failure}");
            }

            if (_warnings.Count > 0)
            {
                summary.AppendLine();
                summary.AppendLine("### Warnings");
                foreach (var warning in _warnings)
                    summary.AppendLine($"- {warning}");
            }

            return summary.ToString();
        }
    }

    /// <returns>Process exit code: 1 on total failure, otherwise 0.</returns>
    public int WriteSummary(ILogger logger)
    {
        logger.LogInformation(
            "Import summary: {imported} imported, {skipped} skipped, {failed} failed, {warnings} warnings.",
            ImportedCount, SkippedCount, FailureCount, WarningCount);

        var stepSummaryPath = Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY");
        if (!string.IsNullOrEmpty(stepSummaryPath))
            File.AppendAllText(stepSummaryPath, ToMarkdown());

        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
        {
            if (IsTotalFailure)
                Console.WriteLine(
                    $"::error title=TMGameImporter::No game could be imported " +
                    $"({FailureCount} attempted, all failed). See the step summary for details.");
            else if (HasProblems)
                Console.WriteLine(
                    $"::warning title=TMGameImporter::{FailureCount} game(s) failed to import, " +
                    $"{WarningCount} warning(s). See the step summary for details.");
        }

        if (IsTotalFailure)
            logger.LogError("Import failed: no game could be imported ({failed} attempted, all failed).", FailureCount);

        return IsTotalFailure ? 1 : 0;
    }
}
