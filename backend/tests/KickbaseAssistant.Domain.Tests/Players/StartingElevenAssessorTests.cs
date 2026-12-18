using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class StartingElevenAssessorTests
{
    // Kickbase liefert meist nur den Nachnamen, LigaInsider schreibt in der Startelf Kurznamen.
    private static readonly NamedPlayer[] Squad =
    [
        new("1", "Schwäbe"),
        new("2", "Sebulonsen"),
        new("3", "Özkacar"),
        new("4", "Hübers"),
        new("5", "Lund"),
        new("6", "Martel"),
        new("7", "Huseinbasic"),
        new("8", "Kainz"),
        new("9", "Said El Mala"),
        new("10", "Bülter"),
        new("11", "Ache"),
        new("12", "Malek El Mala"),
        new("13", "Waldschmidt"),
        new("14", "Uth"),
    ];

    private static readonly string[] StartingEleven =
        ["Schwäbe", "Sebulonsen", "Özkacar", "Hübers", "Lund", "Martel", "Huseinbašić", "Kainz", "S. El Mala", "Bülter", "Ache"];

    [Fact]
    public void Players_in_the_starting_eleven_are_certain_the_others_unlikely()
    {
        var result = StartingElevenAssessor.Assess(Squad, StartingEleven, new Dictionary<string, LineupStatus>
        {
            ["1"] = LineupStatus.Out,
            ["13"] = LineupStatus.Starting,
        });

        Assert.NotNull(result.Assessments);
        Assert.Equal(Squad.Length, result.Assessments.Count);
        foreach (var id in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11" })
        {
            Assert.Equal(new StartingChanceAssessment(StartingChance.Certain, LineupStatus.Starting, null), result.Assessments[id]);
        }

        Assert.Equal(new StartingChanceAssessment(StartingChance.Unlikely, LineupStatus.Bench, null), result.Assessments["12"]);
        Assert.Equal(new StartingChanceAssessment(StartingChance.Unlikely, LineupStatus.Bench, null), result.Assessments["13"]);
        Assert.Empty(result.Unmatched);
        Assert.Empty(result.Conflicts);
    }

    [Fact]
    public void Absent_players_who_were_already_out_stay_ruled_out()
    {
        var result = StartingElevenAssessor.Assess(Squad, StartingEleven, new Dictionary<string, LineupStatus>
        {
            ["14"] = LineupStatus.Out,
        });

        Assert.NotNull(result.Assessments);
        Assert.Equal(new StartingChanceAssessment(StartingChance.RuledOut, LineupStatus.Out, null), result.Assessments["14"]);
    }

    [Fact]
    public void A_name_without_kickbase_player_makes_the_eleven_unusable()
    {
        var eleven = StartingEleven.Take(10).Append("Neuzugang").ToArray();

        var result = StartingElevenAssessor.Assess(Squad, eleven, new Dictionary<string, LineupStatus>());

        Assert.Null(result.Assessments);
        Assert.Equal(["Neuzugang"], result.Unmatched);
    }

    [Fact]
    public void An_ambiguous_name_makes_the_eleven_unusable()
    {
        NamedPlayer[] squad = [.. Squad.Where(player => player.Id is not ("9" or "12")), new("9", "El Mala"), new("12", "El Mala")];

        var result = StartingElevenAssessor.Assess(squad, StartingEleven, new Dictionary<string, LineupStatus>());

        Assert.Null(result.Assessments);
        Assert.NotEmpty(result.Conflicts);
    }

    [Fact]
    public void Two_names_for_the_same_player_make_the_eleven_unusable()
    {
        var eleven = StartingEleven.Take(10).Append("Kainz").ToArray();

        var result = StartingElevenAssessor.Assess(Squad, eleven, new Dictionary<string, LineupStatus>());

        Assert.Null(result.Assessments);
    }

    [Fact]
    public void Fewer_than_eleven_names_are_not_used()
    {
        var result = StartingElevenAssessor.Assess(Squad, StartingEleven.Take(10).ToArray(), new Dictionary<string, LineupStatus>());

        Assert.Null(result.Assessments);
    }
}
