using FakeItEasy;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using TMGameImporter.Http.Converters;
using TMGameImporter.Services.Import;
using TMModels;
using TMModels.ThroneMaster;

namespace TMGameImporter.Tests;

public class LogConverterTests
{
    private readonly ImportReport _report = new();
    private readonly LogConverter _logConverter;

    public LogConverterTests()
    {
        _logConverter = new LogConverter(A.Fake<ILogger<LogConverter>>(), _report);
    }

    [Fact]
    public void Should_Convert_Csv_Log()
    {
        // arrange
        const int gameId = 326114;
        var logCsv = File.ReadAllText(Path.Combine("data", $"{gameId}_log.csv"));

        // act
        var log = _logConverter.Convert(gameId, logCsv);

        // assert
        log.Should().NotBeNull();
        log!.Id.Should().Be(gameId);
        log.Logs.Should().HaveCount(387);

        var first = log.Logs[0];
        first.Id.Should().Be(1);
        first.Turn.Should().Be(1);
        first.Phase.Should().Be(Phase.Planning);
        first.Player.Should().Be("Lannister");
        first.Message.Should().Be("Lannister set his orders.");
        first.Date!.Value.DateTime.Should().Be(new DateTime(2026, 9, 15, 16, 56, 18));

        // CSV phase names are mapped to the phases used by the old HTML log.
        log.Logs.Count(item => item.Phase == Phase.Raven).Should().Be(8);
        log.Logs.Count(item => item.Phase == Phase.Power).Should().Be(25);
        log.Logs.Count(item => item.Phase == Phase.Westeros).Should().Be(113);
        log.Logs.Count(item => item.Phase == Phase.Battle).Should().Be(87);

        // Quoted, multi-line messages keep their line breaks.
        var attack = log.Logs.Single(item => item.Id == 102);
        attack.Phase.Should().Be(Phase.March);
        attack.House.Should().Be(House.Greyjoy);
        attack.Message.Should().Contain("-> Battle!");
        attack.Message.Should().Contain("[Attack] 2026/09/20, 13:40: Greyjoy is attacking Stark in Winterfell");

        // The House column may be empty; the house is still read from the message.
        var cardChoice = log.Logs.Single(item => item.Id == 384);
        cardChoice.Player.Should().BeEmpty();
        cardChoice.House.Should().Be(House.Lannister);

        // The Game End row has no turn in CSV; it belongs to the last turn played.
        var gameEnd = log.Logs[^1];
        gameEnd.Phase.Should().Be(Phase.GameEnd);
        gameEnd.Turn.Should().Be(8);
        gameEnd.Message.Should().Be("Greyjoy wins this game of thrones!");
    }

    [Fact]
    public void Should_Return_Null_For_Invalid_Game_Id()
    {
        var log = _logConverter.Convert(1, "ERROR: Invalid Game ID!");

        log.Should().BeNull();
    }

    [Fact]
    public void Should_Report_Skipped_Rows_With_Unknown_Phase()
    {
        var logCsv = "\"Log ID\",Turn,Phase,House,Time,Text\n" +
                     "1,1,Planning,Stark,\"2026-09-15 16:56:18\",\"Stark set his orders.\"\n" +
                     "2,1,New Phase,Stark,\"2026-09-15 17:56:18\",\"Something new.\"";

        var log = _logConverter.Convert(326114, logCsv);

        log.Should().NotBeNull();
        log!.Logs.Should().HaveCount(1);
        _report.WarningCount.Should().Be(1);
        _report.ToMarkdown().Should().Contain("Game 326114: 1 log row(s) skipped");
    }
}
