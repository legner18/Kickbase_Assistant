namespace KickbaseAssistant.Infrastructure.Cups;

/// <summary>
/// Vereins-Ids von OpenLigaDB zu Kickbases Kurznamen. Über Namen ginge es nicht: Im DFB-Pokal spielen
/// auch Viktoria Köln oder Schott Mainz. Stand Saison 2026/27, nach jedem Auf- und Abstieg anpassen
/// (wie LigaInsiderTeamMap); die Ids stehen unter https://api.openligadb.de/getavailableteams/bl1/2026.
/// </summary>
public static class OpenLigaTeamMap
{
    private static readonly Dictionary<string, int> ByKickbaseTeamName = new()
    {
        ["Bayern"] = 40,
        ["Dortmund"] = 7,
        ["Leipzig"] = 1635,
        ["Stuttgart"] = 16,
        ["Hoffenheim"] = 175,
        ["Leverkusen"] = 6,
        ["Freiburg"] = 112,
        ["Frankfurt"] = 91,
        ["Augsburg"] = 95,
        ["Mainz"] = 81,
        ["Union Berlin"] = 80,
        ["M'gladbach"] = 87,
        ["Hamburg"] = 100,
        ["Köln"] = 65,
        ["Bremen"] = 134,
        ["Schalke"] = 9,
        ["Elversberg"] = 198,
        ["Paderborn"] = 31,
    };

    public static int? TeamId(string kickbaseTeamName) =>
        ByKickbaseTeamName.TryGetValue(kickbaseTeamName, out var id) ? id : null;
}
