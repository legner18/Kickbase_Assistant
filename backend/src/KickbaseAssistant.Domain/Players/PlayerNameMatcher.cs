using System.Text;

namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Vergleicht Spielernamen aus verschiedenen Quellen: Kickbase liefert meist nur den Nachnamen
/// ("Lukeba"), LigaInsider den vollen Namen ("Castello Lukeba"). Verglichen werden ganze
/// Namensteile, damit "Can" nicht in "Duncan" gefunden wird.
/// </summary>
public static class PlayerNameMatcher
{
    private static readonly Dictionary<char, string> SpecialLetters = new()
    {
        ['ß'] = "ss",
        ['ø'] = "o",
        ['ł'] = "l",
        ['đ'] = "d",
        ['ð'] = "d",
        ['ı'] = "i",
        ['æ'] = "ae",
        ['œ'] = "oe",
        ['þ'] = "th",
    };

    public static bool Matches(string first, string second)
    {
        var firstTokens = Tokenize(first);
        var secondTokens = Tokenize(second);
        var (smaller, larger) = firstTokens.Count <= secondTokens.Count
            ? (firstTokens, secondTokens)
            : (secondTokens, firstTokens);

        // Ein einzelner Buchstabe ("K. Adeyemi") grenzt nur ein, reicht allein aber nie als Treffer.
        return smaller.Any(token => token.Length > 1)
            && smaller.All(token => larger.Any(candidate =>
                token == candidate || (token.Length == 1 && candidate.StartsWith(token[0]))));
    }

    public static bool IsSameFullName(string first, string second) =>
        Tokenize(first).Order().SequenceEqual(Tokenize(second).Order());

    private static List<string> Tokenize(string name)
    {
        var normalized = new StringBuilder(name.Length);
        foreach (var character in name.ToLowerInvariant())
        {
            if (SpecialLetters.TryGetValue(character, out var replacement))
            {
                normalized.Append(replacement);
            }
            else if (character is not ('\'' or '’'))
            {
                // "O'Brien" und "OBrien" sollen gleich sein, "Min-jae" dagegen zwei Teile bleiben.
                normalized.Append(character);
            }
        }

        var text = TeamNameMatcher.RemoveDiacritics(normalized.ToString());
        return new string([.. text.Select(character => char.IsLetter(character) ? character : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .ToList();
    }
}
