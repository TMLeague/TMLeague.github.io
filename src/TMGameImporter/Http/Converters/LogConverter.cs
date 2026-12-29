using HtmlAgilityPack;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Text;
using TMGameImporter.Services.Import;
using TMModels.ThroneMaster;

namespace TMGameImporter.Http.Converters;

internal class LogConverter
{
    private const string CreatedNodeInnerTextStart = "Created ";
    private readonly ILogger<LogConverter> _logger;
    private readonly ImportReport _report;

    public LogConverter(ILogger<LogConverter> logger, ImportReport report)
    {
        _logger = logger;
        _report = report;
    }

    #region AI generated code
    public Log? Convert(int gameId, string logString)
    {
        var trimmed = logString.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (trimmed.StartsWith("\"Log ID\"", StringComparison.Ordinal) ||
            trimmed.StartsWith("Log ID,", StringComparison.Ordinal))
            return ConvertCsv(gameId, trimmed);

        return ConvertHtml(gameId, logString);
    }

    // CSV export (?game={id}&show=log&csv): "Log ID",Turn,Phase,House,Time,Text
    // It carries no game name, creation date, settings or RATED/UNRATED marker,
    // so Name/Created/Settings stay empty and IsProfessional keeps the default.
    private Log? ConvertCsv(int gameId, string csvString)
    {
        var rows = ParseCsv(csvString);
        if (rows.Count < 2)
        {
            _logger.LogWarning($"Log {gameId} skipped, because the CSV log is empty.");
            _report.Warning($"Game {gameId}: CSV log is empty, game imported without log statistics");
            return null;
        }

        var header = rows[0];
        int Column(string name) => header.FindIndex(
            cell => string.Equals(cell.Trim(), name, StringComparison.OrdinalIgnoreCase));
        var idColumn = Column("Log ID");
        var turnColumn = Column("Turn");
        var phaseColumn = Column("Phase");
        var houseColumn = Column("House");
        var timeColumn = Column("Time");
        var textColumn = Column("Text");
        if (idColumn < 0 || turnColumn < 0 || phaseColumn < 0 || houseColumn < 0 || timeColumn < 0 || textColumn < 0)
        {
            _logger.LogWarning($"Log {gameId} skipped, because the CSV header is unexpected: {string.Join(",", header)}");
            _report.Warning($"Game {gameId}: unexpected CSV log header ({string.Join(",", header)}), game imported without log statistics");
            return null;
        }

        string Field(List<string> row, int column) =>
            column < row.Count ? row[column].Trim() : string.Empty;

        var logItems = new List<LogItem>();
        var skippedRows = 0;
        var lastTurn = 0;
        foreach (var row in rows.Skip(1))
        {
            if (row.All(string.IsNullOrWhiteSpace))
                continue;

            var phaseText = Field(row, phaseColumn);
            if (!TryParsePhase(phaseText, out var phase))
            {
                _logger.LogWarning($"  Error! Invalid log phase: {phaseText}");
                skippedRows++;
                continue;
            }

            // The Game End row has no turn; it belongs to the last turn played.
            if (int.TryParse(Field(row, turnColumn), out var turn))
                lastTurn = turn;
            else
                turn = lastTurn;

            int? id = int.TryParse(Field(row, idColumn), out var parsedId) ? parsedId : null;
            DateTime? date = DateTime.TryParse(Field(row, timeColumn), CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var parsedDate)
                ? parsedDate
                : null;

            logItems.Add(new LogItem(id, turn, phase, Field(row, houseColumn), Field(row, textColumn), date));
        }

        if (skippedRows > 0)
            _report.Warning($"Game {gameId}: {skippedRows} log row(s) skipped because of an unknown phase");

        return new Log(gameId, string.Empty, DateTimeOffset.MinValue, true, new Settings(), logItems);
    }

    private static bool TryParsePhase(string phaseText, out Phase phase)
    {
        // CSV phase names differ from the old HTML ones (RAVEN / POWER / GAME END).
        switch (phaseText)
        {
            case "Messenger Raven":
                phase = Phase.Raven;
                return true;
            case "Consolidate Power":
                phase = Phase.Power;
                return true;
            case "Game End":
                phase = Phase.GameEnd;
                return true;
            default:
                return Enum.TryParse(phaseText.Replace(" ", ""), true, out phase);
        }
    }

    private static List<List<string>> ParseCsv(string csvString)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        void EndField()
        {
            row.Add(field.ToString());
            field.Clear();
        }

        void EndRow()
        {
            EndField();
            rows.Add(row);
            row = new List<string>();
        }

        for (var i = 0; i < csvString.Length; i++)
        {
            var c = csvString[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < csvString.Length && csvString[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(c);
                }
            }
            else if (c == '"' && field.Length == 0)
            {
                inQuotes = true;
            }
            else if (c == ',')
            {
                EndField();
            }
            else if (c == '\n')
            {
                EndRow();
            }
            else if (c != '\r')
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || row.Count > 0)
            EndRow();

        return rows;
    }
    #endregion

    private Log? ConvertHtml(int gameId, string htmlString)
    {
        var html = new HtmlDocument();
        html.LoadHtml(htmlString);

        if (html.DocumentNode.InnerText.Contains("ERROR: Invalid Game ID!"))
        {
            _logger.LogWarning($"Log {gameId} skipped, because it's invalid game ID.");
            _report.Warning($"Game {gameId}: invalid game ID in log, game imported without log statistics");
            return null;
        }

        var nameNode = html.DocumentNode.SelectSingleNode("//body/h4");
        var name = GetText(nameNode);
        name = name[(name.IndexOf(":", StringComparison.InvariantCulture) + 3)..^1];

        var createdNode = html.DocumentNode.SelectSingleNode("//body").ChildNodes
            .Last(node => node.NodeType == HtmlNodeType.Element && node.InnerText.StartsWith(CreatedNodeInnerTextStart));
        var created = DateTime.MinValue;
        if (createdNode.InnerText.StartsWith(CreatedNodeInnerTextStart))
        {
            created = DateTime.Parse(createdNode.InnerText[8..28], CultureInfo.InvariantCulture);
            var zone = int.Parse(createdNode.InnerText[32..]);
            created = created.AddHours(-zone);
        }

        var proNode = html.DocumentNode.SelectSingleNode("/html[1]/body[1]/table[1]/tr[1]/td[2]/table[2]/tr[1]/th[1]");
        var isProfessional = !proNode.InnerText.Contains("UNRATED GAME");

        var settings = GetSettings(html);
        var logItems = GetLog(gameId, html);

        return new Log(gameId, name, created, isProfessional, settings, logItems);
    }

    private static Settings GetSettings(HtmlDocument html)
    {
        var tableNode = html.DocumentNode.SelectSingleNode("/html[1]/body[1]/table[1]/tr[1]/td[2]/table[1]");
        var settings = new Settings();
        foreach (var settingsNode in tableNode.ChildNodes
                     .Where(sn => sn.NodeType == HtmlNodeType.Element))
        {
            var kvNodes = settingsNode.SelectNodes("./td");
            if (kvNodes == null || kvNodes.Count < 2)
                continue;

            settings.Add(GetText(kvNodes.First()), GetText(kvNodes.Last()) == "YES");
        }

        return settings;
    }

    private List<LogItem> GetLog(int gameId, HtmlDocument html)
    {
        var tableNode = html.DocumentNode.SelectSingleNode("/html[1]/body[1]/table[1]/tr[1]/td[1]/table[1]");
        var logItems = new List<LogItem>();
        var skippedRows = 0;
        foreach (var settingsNode in tableNode.ChildNodes
                     .Where(sn => sn.NodeType == HtmlNodeType.Element)
                     .Skip(1))
        {
            var cellNodes = settingsNode.SelectNodes("./td|./th");
            if (cellNodes == null || cellNodes.Count < 6)
                continue;

            var id = GetNumber(cellNodes[0]);

            var turn = GetNumber(cellNodes[1]);
            if (turn == null)
            {
                _logger.LogWarning($"  Error! Invalid log turn: {cellNodes[1].InnerText}");
                skippedRows++;
                continue;
            }

            var phaseText = GetText(cellNodes[2]).Replace(" ", "");
            if (!Enum.TryParse<Phase>(phaseText, true, out var phase))
            {
                _logger.LogWarning($"  Error! Invalid log phase: {cellNodes[2].InnerText}");
                skippedRows++;
                continue;
            }

            var player = GetText(cellNodes[3]);
            var message = GetText(cellNodes[4]);
            var dateText = GetText(cellNodes[5]);
            DateTime? date = null;
            if (DateTime.TryParse(dateText, out var rawDate))
                date = rawDate;

            var logItem = new LogItem(id, turn.Value, phase, player, message, date);
            logItems.Add(logItem);
        }

        if (skippedRows > 0)
            _report.Warning($"Game {gameId}: {skippedRows} log row(s) skipped because of an invalid turn or phase");

        return logItems;
    }

    private static string GetText(HtmlNode node) =>
        Uri.UnescapeDataString(node.InnerText)
            .Replace("&#160;", "")
            .Replace("\u002B", "+")
            .Replace("\u0027", "'")
            .Replace("\u003E", ">")
            .Trim();

    private static int? GetNumber(HtmlNode node)
    {
        var text = GetText(node);
        if (int.TryParse(text, out var res))
            return res;

        return null;
    }
}