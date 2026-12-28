using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

public record KickbasePlayerReference(string Id, string Name, string? TeamName, string? FirstName = null);

public static class LigaInsiderPlayerResolver
{
    /// <summary>
    /// Findet den Kickbase-Spieler zu einer News. Ohne eindeutigen Treffer kommt null zurück: lieber
    /// eine News ohne Zuordnung als ein Alarm für den falschen Müller.
    /// </summary>
    public static string? Resolve(LigaInsiderNews news, IReadOnlyList<KickbasePlayerReference> players)
    {
        return news.PlayerName is null
            ? null
            : SingleMatch(news.PlayerName, players.Where(player => IsInTeam(player, news.TeamSlug)));
    }

    /// <summary>Findet einen Spieler nach Name und Verein, wie LigaInsider ihn schreibt ("1. FC Köln"); ohne eindeutigen Treffer null.</summary>
    public static string? ResolveInTeam(string playerName, string teamName, IReadOnlyList<KickbasePlayerReference> players)
    {
        var teamSlug = LigaInsiderHtml.Slugify(teamName);
        return SingleMatch(playerName, players.Where(player =>
            player.TeamName is not null
            && LigaInsiderTeamMap.TryGetTeamPage(player.TeamName, out var teamPage)
            && LigaInsiderTeamMap.IsSameTeam(teamPage.Slug, teamSlug)));
    }

    private static string? SingleMatch(string playerName, IEnumerable<KickbasePlayerReference> players)
    {
        var candidates = players.Where(player => PlayerNameMatcher.Matches(player.Name, playerName)).ToList();
        if (candidates.Count > 1)
        {
            var exact = candidates.Where(player => PlayerNameMatcher.IsSameFullName(player.Name, playerName)).ToList();
            candidates = exact.Count > 0 ? exact : candidates;
        }

        if (candidates.Count > 1)
        {
            candidates = candidates.Where(player => LineupPlayerMatcher.FirstNameFits(player.FirstName, playerName)).ToList();
        }

        return candidates.Count == 1 ? candidates[0].Id : null;
    }

    private static bool IsInTeam(KickbasePlayerReference player, string? teamSlug)
    {
        if (teamSlug is null || !LigaInsiderTeamMap.IsKnownSlug(teamSlug))
        {
            return true;
        }

        return player.TeamName is not null
            && LigaInsiderTeamMap.TryGetTeamPage(player.TeamName, out var teamPage)
            && teamPage.Slug == teamSlug;
    }
}
