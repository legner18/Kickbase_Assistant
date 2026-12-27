using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

/// <summary>Was in die Prognose hineingeht: Einsatzchancen, Spielstärke, Torchancen, Elfmeter und Saisons.</summary>
public class ForecastInputsTests
{
    [Fact]
    public void Chance_FallsWithTheLevel()
    {
        var levels = new[] { StartingChance.Certain, StartingChance.Expected, StartingChance.Uncertain, StartingChance.Unlikely, StartingChance.RuledOut };
        var chances = levels.Select(level => PlayingChanceCalculator.FromPrediction(level)).ToList();

        Assert.Equal([0.9, 0.8, 0.4, 0.05, 0], chances.Select(chance => chance.Long));
        Assert.All(chances, chance => Assert.InRange(chance.Long + chance.Short, 0, 1));
        Assert.Equal((0.95, 0.0), (
            PlayingChanceCalculator.FromPrediction(StartingChance.Certain, official: true).Long,
            PlayingChanceCalculator.FromPrediction(StartingChance.Unlikely, official: true).Long));
    }

    [Fact]
    public void Chance_WithoutPredictionComesFromTheLastMatches()
    {
        SeasonMatch[] regular = [.. Enumerable.Range(1, 14).Select(day => new SeasonMatch(day, 100, true))];
        SeasonMatch[] dropped = [.. regular.Where(match => match.MatchdayNumber < 10)];
        int[] recent = [10, 11, 12, 13, 14];

        Assert.Equal(0.86, Chance(regular));
        Assert.Equal(0.08, Chance(dropped));
        Assert.Equal(0.03, Chance([])); // unbekannte Spieler hat früher die halbe Chance nach oben gespült
        Assert.Equal(0, PlayingChanceCalculator.FromRecentMatches(regular, recent, 0, injured: true).Long);
        Assert.Equal((0.86, 0.08), (BeforeTheSeason(33), BeforeTheSeason(0)));

        double Chance(SeasonMatch[] season) => PlayingChanceCalculator.FromRecentMatches(season, recent, 0, injured: false).Long;
        static double BeforeTheSeason(int previousMatches) => PlayingChanceCalculator.FromRecentMatches([], [], previousMatches, injured: false).Long;
    }

    [Fact]
    public void MidweekMatch_MovesALittleFromLongToShort()
    {
        var chance = PlayingChanceCalculator.AfterMidweekMatch(new PlayingChance(0.9, 0.08));

        Assert.Equal((0.873, 0.107), (Math.Round(chance.Long, 3), Math.Round(chance.Short, 3)));
    }

    [Fact]
    public void Strength_KnowsFavouriteAndVenue()
    {
        var strength = TeamStrength.FromResults([.. Enumerable.Range(0, 10).SelectMany(_ => new MatchResult[]
        {
            new("stark", "mittel", 3, 1), new("mittel", "schwach", 2, 1), new("schwach", "stark", 0, 3),
        })]);

        var home = strength.Outlook("stark", "schwach", isHome: true);
        var away = strength.Outlook("stark", "schwach", isHome: false);
        var mirrored = strength.Outlook("schwach", "stark", isHome: false);

        Assert.InRange(home.WinDifference, 0.4, 0.95);
        Assert.True(home.WinDifference > away.WinDifference && home.HomeShare > 0 && away.HomeShare < 0);
        Assert.Equal(-home.WinDifference, mirrored.WinDifference, 6);
        Assert.Equal(0, TeamStrength.FromResults([]).Outlook("neu", "auch neu", isHome: true).WinDifference
            - TeamStrength.FromResults([]).Outlook("neu", "auch neu", isHome: true).HomeShare, 6);
    }

    [Fact]
    public void Odds_ReplaceTheTable()
    {
        var odds = new OutcomeProbabilities(0.2, 0.3, 0.5);
        var strength = TeamStrength.FromResults([]);

        Assert.Equal(-0.3, strength.Outlook("a", "b", isHome: true, odds).WinDifference, 6);
        Assert.Equal(0.3, strength.Outlook("b", "a", isHome: false, odds).WinDifference, 6);
    }

    [Fact]
    public void LuckyGoals_CompareGoalsWithTheChances()
    {
        Assert.Equal(0.8, ChanceQuality.LuckyGoals(new Dictionary<int, int> { [4294] = 1, [4216] = 1, [4354] = 1 }), 6);
        Assert.Equal(-0.35, ChanceQuality.LuckyGoals(new Dictionary<int, int> { [4216] = 1, [4090] = 1 }), 6);
        Assert.Equal(0, ChanceQuality.LuckyGoals(new Dictionary<int, int> { [4045] = 1 }));
    }

    [Fact]
    public void PenaltyShares_FollowWhoReallyTakesThem()
    {
        var list = new[] { ("haupt", true), ("ersatz", false) };

        Assert.Equal(0.8, PenaltyShares.ForTeam(list, [])["haupt"], 6);
        Assert.True(PenaltyShares.ForTeam(list, [("neu", 2)])["neu"] > 0.7);
        Assert.Equal(1, PenaltyShares.ForTeam(list, [("neu", 2)]).Values.Sum(), 6);
        Assert.Empty(PenaltyShares.ForTeam([], []));
    }

    /// <summary>Zahlen wie auf dem Server: 35 ist die 2. Bundesliga, 43 und 45 bringen einzelne Neuzugänge mit.</summary>
    [Fact]
    public void Seasons_IgnoreOtherLeagues()
    {
        StoredSeason[] stored =
        [
            new("25", 211, true), new("34", 277, true), new("35", 77, true), new("42", 406, true), new("43", 5, true), new("45", 2, true),
        ];

        Assert.Equal(new LeagueSeasons("42", "34"), LeagueSeasons.From(stored, seasonHasStarted: true));
        Assert.Equal(new LeagueSeasons(null, "42"), LeagueSeasons.From(stored, seasonHasStarted: false));
        Assert.Equal(new LeagueSeasons("50", "42"), LeagueSeasons.From([.. stored, new("50", 390, false)], seasonHasStarted: false));
        Assert.Equal(default, LeagueSeasons.From([], seasonHasStarted: true));
        Assert.Equal((2026, 2026), (LeagueSeasons.StartYear(new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero)), LeagueSeasons.StartYear(new(2027, 5, 1, 0, 0, 0, TimeSpan.Zero))));
    }
}
