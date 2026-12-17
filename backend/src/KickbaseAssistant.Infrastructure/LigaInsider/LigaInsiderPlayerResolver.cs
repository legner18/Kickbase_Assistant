using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

public record KickbasePlayerReference(string Id, string Name, string? TeamName);

public static class LigaInsiderPlayerResolver
{
    /// <summary>
    /// Findet den Kickbase-Spieler zu einer News. Ohne eindeutigen Treffer kommt null zurück: lieber
    /// eine News ohne Zuordnung als ein Alarm für den falschen Müller.
    /// </summary>
    public static string? Resolve(LigaInsiderNews news, IReadOnlyList<KickbasePlayerReference> players)
    {
        if (news.PlayerName is null)
        {
            return null;
        }

        var candidates = players
            .Where(player => PlayerNameMatcher.Matches(player.Name, news.PlayerName) && IsInTeam(player, news.TeamSlug))
            .ToList();
        if (candidates.Count > 1)
        {
            var exact = candidates.Where(player => PlayerNameMatcher.IsSameFullName(player.Name, news.PlayerName)).ToList();
            candidates = exact.Count > 0 ? exact : candidates;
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
