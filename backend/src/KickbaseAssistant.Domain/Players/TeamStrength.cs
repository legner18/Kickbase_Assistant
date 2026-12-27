namespace KickbaseAssistant.Domain.Players;

/// <summary>Ein beendetes Ligaspiel.</summary>
public readonly record struct MatchResult(string HomeTeamId, string AwayTeamId, int HomeGoals, int AwayGoals);

/// <summary>
/// Spielstärke der Vereine aus den Toren der Saison und die Siegchance für ein Spiel, solange es noch
/// keine Wettquoten gibt. Angriff und Abwehr stehen im Verhältnis zum Schnitt der Liga (1 = Schnitt)
/// und sind zur Mitte gezogen, als hätte jeder Verein zwölf durchschnittliche Spiele mehr.
/// </summary>
public sealed class TeamStrength
{
    private const double PriorMatches = 12;

    /// <summary>Üblicher Torschnitt je Verein und Spiel; zählt, bis die Saison eigene Zahlen hat.</summary>
    private const double UsualGoals = 1.6;

    /// <summary>Heim trifft man um diesen Faktor öfter, auswärts seltener.</summary>
    private const double HomeFactor = 1.17;

    private readonly Dictionary<string, (double Attack, double Defence)> _teams;
    private readonly double _goals;

    private TeamStrength(Dictionary<string, (double Attack, double Defence)> teams, double goals)
    {
        _teams = teams;
        _goals = goals;
    }

    public static TeamStrength FromResults(IReadOnlyCollection<MatchResult> results)
    {
        var sides = results
            .SelectMany(match => new[]
            {
                (TeamId: match.HomeTeamId, For: match.HomeGoals, Against: match.AwayGoals),
                (TeamId: match.AwayTeamId, For: match.AwayGoals, Against: match.HomeGoals),
            })
            .ToList();
        var goals = (sides.Sum(side => side.For) + PriorMatches * UsualGoals) / (sides.Count + PriorMatches);

        return new TeamStrength(
            sides.GroupBy(side => side.TeamId).ToDictionary(
                group => group.Key,
                group => (Rate(group.Sum(side => side.For), group.Count()), Rate(group.Sum(side => side.Against), group.Count()))),
            goals);

        double Rate(int scored, int matches) => (scored + PriorMatches * goals) / (matches + PriorMatches) / goals;
    }

    /// <param name="odds">Siegchancen aus Wettquoten von vor dem Anpfiff; sie gehen vor.</param>
    public MatchOutlook Outlook(string teamId, string opponentId, bool isHome, OutcomeProbabilities? odds = null)
    {
        var estimate = WinDifference(teamId, opponentId, isHome ? HomeFactor : 1 / HomeFactor);
        var homeShare = estimate - WinDifference(teamId, opponentId, 1);
        return new MatchOutlook(odds is { } known ? (known.Home - known.Away) * (isHome ? 1 : -1) : estimate, homeShare);
    }

    private double WinDifference(string teamId, string opponentId, double venue)
    {
        var team = _teams.GetValueOrDefault(teamId, (1, 1));
        var opponent = _teams.GetValueOrDefault(opponentId, (1, 1));
        var outcome = OddsCalculator.PoissonOutcome(new ExpectedGoals(
            _goals * venue * team.Attack * opponent.Defence,
            _goals / venue * opponent.Attack * team.Defence));
        return outcome.Home - outcome.Away;
    }
}
