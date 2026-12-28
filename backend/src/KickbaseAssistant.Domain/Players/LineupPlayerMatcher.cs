using System.Text;

namespace KickbaseAssistant.Domain.Players;

/// <summary>Wie gut ein fremder Eintrag zu einem Kickbase-Namen passt; größer ist besser.</summary>
public enum NameMatchQuality
{
    None = 0,

    /// <summary>Ein Name enthält den anderen in ganzen Namensteilen ("Díaz" in "Luis Díaz").</summary>
    Partial = 1,

    /// <summary>Der Slug aus der Spieler-Adresse enthält den Kickbase-Namen ("kimmich" in "joshua-kimmich").</summary>
    Slug = 2,

    /// <summary>Angezeigter Name und Kickbase-Name sind gleich.</summary>
    Exact = 3,
}

/// <summary>Ein Kickbase-Spieler mit dem Namen, den Kickbase liefert (meist nur der Nachname).</summary>
/// <param name="FirstName">Entscheidet zwischen Spielern mit gleichem Nachnamen; null, wenn unbekannt.</param>
public readonly record struct NamedPlayer(string Id, string Name, string? FirstName = null);

/// <param name="ByPlayerId">Zugeordneter Eintrag je Kickbase-Spieler-Id.</param>
/// <param name="Unmatched">Einträge ohne Kickbase-Spieler (neu im Verein, anderer Name, mehrdeutig).</param>
/// <param name="Conflicts">Mehrdeutige Fälle als Text fürs Log; sie bleiben ohne Zuordnung.</param>
/// <param name="AmbiguousPlayerIds">
/// Spieler aus diesen Fällen, die am Ende keinen Eintrag haben. Für sie ist offen, ob ein Eintrag
/// zu ihnen gehört - "nicht gefunden" wäre hier eine Vermutung.
/// </param>
public sealed record PlayerAssignment<T>(
    IReadOnlyDictionary<string, T> ByPlayerId,
    IReadOnlyList<T> Unmatched,
    IReadOnlyList<string> Conflicts,
    IReadOnlySet<string> AmbiguousPlayerIds);

/// <summary>
/// Ordnet Einträge einer fremden Quelle (LigaInsider: angezeigter Name plus Slug aus der
/// Spieler-Adresse) den Kickbase-Spielern eines Vereins zu. Kickbase liefert meist nur den
/// Nachnamen ("Kimmich", "Møller Wolfe", "El-Faouzi"), LigaInsider zeigt Kurznamen ("Minjae") oder
/// volle Namen und schreibt in der Adresse den vollen Namen in deutscher Umschrift
/// ("emil-hoejlund"). Verglichen werden deshalb ganze Namensteile ohne Akzente, Bindestriche und
/// Apostrophe, mit ä/ö/ü gleich ae/oe/ue.
///
/// Ein Eintrag geht nie an zwei Spieler: Passen mehrere gleich gut, entscheidet der Vorname. Hilft er
/// nicht weiter, bekommt den Eintrag keiner und der Fall landet in
/// <see cref="PlayerAssignment{T}.Conflicts"/>. Dasselbe gilt für einen Spieler, zu dem mehrere Einträge
/// gleich gut passen.
/// </summary>
public static class LineupPlayerMatcher
{
    private static readonly Dictionary<char, string> SpecialLetters = new()
    {
        ['ß'] = "ss",
        ['ø'] = "o",
        ['æ'] = "ae",
        ['œ'] = "oe",
        ['ł'] = "l",
        ['đ'] = "d",
        ['ð'] = "d",
        ['ı'] = "i",
        ['þ'] = "th",
    };

    public static NameMatchQuality Match(string kickbaseName, string displayName, string? slug)
    {
        var name = Tokens(kickbaseName);
        // Ein leerer Name oder nur Initialen ("K.") reicht nie für einen Treffer.
        if (!name.Any(token => token.Length > 1))
        {
            return NameMatchQuality.None;
        }

        var display = Tokens(displayName);
        if (display.Count > 0 && string.Concat(display) == string.Concat(name))
        {
            return NameMatchQuality.Exact;
        }

        if (slug is not null && ContainsInOrder(Tokens(slug), name))
        {
            return NameMatchQuality.Slug;
        }

        return display.Any(token => token.Length > 1) && (ContainsInOrder(display, name) || ContainsInOrder(name, display))
            ? NameMatchQuality.Partial
            : NameMatchQuality.None;
    }

    public static PlayerAssignment<T> Assign<T>(
        IReadOnlyList<NamedPlayer> players,
        IReadOnlyList<T> entries,
        Func<T, string> displayName,
        Func<T, string?> slug)
    {
        var conflicts = new List<string>();
        var ambiguous = new HashSet<string>();
        var claims = new List<(NamedPlayer Player, int Entry, NameMatchQuality Quality)>();

        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var matches = players
                .Select(player => (Player: player, Quality: Match(player.Name, displayName(entry), slug(entry))))
                .Where(match => match.Quality != NameMatchQuality.None)
                .ToList();
            if (matches.Count == 0)
            {
                continue;
            }

            var best = matches.Max(match => match.Quality);
            var top = OnlyOrFitting(
                matches.Where(match => match.Quality == best).ToList(),
                match => FirstNameFits(match.Player.FirstName, displayName(entry), slug(entry)));
            if (top.Count > 1)
            {
                conflicts.Add($"\"{Describe(displayName(entry), slug(entry))}\" passt gleich gut zu "
                    + $"{string.Join(", ", top.Select(match => $"{match.Player.Name} ({match.Player.Id})"))} - keinem zugeordnet.");
                ambiguous.UnionWith(top.Select(match => match.Player.Id));
                continue;
            }

            claims.Add((top[0].Player, index, best));
        }

        var byPlayerId = new Dictionary<string, T>();
        var assigned = new HashSet<int>();
        foreach (var playerClaims in claims.GroupBy(claim => claim.Player.Id))
        {
            var best = playerClaims.Max(claim => claim.Quality);
            var top = OnlyOrFitting(
                playerClaims.Where(claim => claim.Quality == best).ToList(),
                claim => FirstNameFits(claim.Player.FirstName, displayName(entries[claim.Entry]), slug(entries[claim.Entry])));
            if (top.Count > 1)
            {
                conflicts.Add($"{top[0].Player.Name} ({top[0].Player.Id}) passt gleich gut zu "
                    + $"{string.Join(", ", top.Select(claim => $"\"{Describe(displayName(entries[claim.Entry]), slug(entries[claim.Entry]))}\""))}"
                    + " - keinem zugeordnet.");
                ambiguous.Add(playerClaims.Key);
                continue;
            }

            byPlayerId[playerClaims.Key] = entries[top[0].Entry];
            assigned.Add(top[0].Entry);
        }

        ambiguous.ExceptWith(byPlayerId.Keys);
        var unmatched = entries.Where((_, index) => !assigned.Contains(index)).ToList();
        return new PlayerAssignment<T>(byPlayerId, unmatched, conflicts, ambiguous);
    }

    /// <summary>
    /// Ob einer der Texte den Vornamen nennt, ausgeschrieben ("said-el-mala") oder als Anfangsbuchstabe
    /// ("S. El Mala"). Ein Text nur mit dem Nachnamen sagt nichts und passt deshalb nicht.
    /// </summary>
    public static bool FirstNameFits(string? firstName, params ReadOnlySpan<string?> texts)
    {
        var first = Tokens(firstName);
        if (first.Count == 0)
        {
            return false;
        }

        foreach (var text in texts)
        {
            var tokens = Tokens(text);
            if (ContainsInOrder(tokens, first)
                || tokens.Any(token => token == first[0] || (token.Length == 1 && first[0].StartsWith(token, StringComparison.Ordinal))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Bei mehreren Treffern der eine, dessen Vorname passt; sonst bleiben es alle.</summary>
    private static List<TMatch> OnlyOrFitting<TMatch>(List<TMatch> top, Func<TMatch, bool> firstNameFits)
    {
        var fitting = top.Count > 1 ? top.Where(firstNameFits).ToList() : top;
        return fitting.Count == 1 ? fitting : top;
    }

    /// <summary>
    /// Namensteile in Kleinbuchstaben ohne Akzente; Bindestriche, Apostrophe und Punkte trennen.
    /// ae/oe/ue werden zu a/o/u, damit "Müller", "Mueller" und der Slug "mueller" gleich sind.
    /// </summary>
    internal static IReadOnlyList<string> Tokens(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var builder = new StringBuilder(text.Length);
        foreach (var character in text.ToLowerInvariant())
        {
            if (SpecialLetters.TryGetValue(character, out var replacement))
            {
                builder.Append(replacement);
            }
            else
            {
                builder.Append(character);
            }
        }

        var plain = TeamNameMatcher.RemoveDiacritics(builder.ToString());
        return new string([.. plain.Select(character => char.IsLetterOrDigit(character) ? character : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(token => token.Replace("ae", "a").Replace("oe", "o").Replace("ue", "u"))
            .ToList();
    }

    /// <summary>
    /// Ob <paramref name="needle"/> zusammenhängend in <paramref name="haystack"/> steht. Grenzen
    /// innerhalb des gesuchten Namens zählen nicht ("Min-jae Kim" steckt in "minjae-kim"), wohl aber
    /// die des Heuhaufens ("Can" steckt nicht in "Duncan"). Ein einzelner Buchstabe im gesuchten
    /// Namen steht für einen Vornamen ("N. Schlotterbeck" in "nico-schlotterbeck").
    /// </summary>
    private static bool ContainsInOrder(IReadOnlyList<string> haystack, IReadOnlyList<string> needle)
    {
        if (needle.Count == 0)
        {
            return false;
        }

        var target = string.Concat(needle);
        for (var start = 0; start < haystack.Count; start++)
        {
            var joined = new StringBuilder();
            for (var end = start; end < haystack.Count && joined.Length < target.Length; end++)
            {
                joined.Append(haystack[end]);
                if (joined.Length == target.Length && joined.ToString() == target)
                {
                    return true;
                }
            }
        }

        return ContainsWithInitials(haystack, needle);
    }

    private static bool ContainsWithInitials(IReadOnlyList<string> haystack, IReadOnlyList<string> needle)
    {
        if (!needle.Any(token => token.Length == 1) || !needle.Any(token => token.Length > 1))
        {
            return false;
        }

        for (var start = 0; start + needle.Count <= haystack.Count; start++)
        {
            var matches = true;
            for (var offset = 0; offset < needle.Count && matches; offset++)
            {
                var wanted = needle[offset];
                var candidate = haystack[start + offset];
                matches = wanted == candidate
                    || (wanted.Length == 1 && candidate.StartsWith(wanted, StringComparison.Ordinal));
            }

            if (matches)
            {
                return true;
            }
        }

        return false;
    }

    private static string Describe(string displayName, string? slug) =>
        slug is null ? displayName : $"{displayName}/{slug}";
}
