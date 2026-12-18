namespace KickbaseAssistant.Domain.Market;

/// <summary>Manager einer Liga mit Kickbase-Id und Namen.</summary>
public readonly record struct LeagueManagerRef(string Id, string Name);

/// <summary>Zugeordnete Manager und die Namen, für die keiner gefunden wurde.</summary>
public sealed record ParticipantMatch(IReadOnlyList<LeagueManagerRef> Managers, IReadOnlyList<string> Unresolved);

/// <summary>
/// Beteiligte Manager neuer Transfers. Der Activity-Feed nennt Käufer und Verkäufer nur beim Namen -
/// für Kader- und Transfer-Aufrufe braucht es die Ids bekannter Manager der Liga.
/// </summary>
public static class TransferParticipants
{
    /// <summary>Käufer und Verkäufer, jeder Name einmal. Kickbase selbst taucht dort nicht auf.</summary>
    public static IReadOnlyList<string> Names(IEnumerable<TransferActivity> transfers) =>
        transfers
            .SelectMany(transfer => new[] { transfer.BuyerName, transfer.SellerName })
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// Ordnet die Namen den Managern zu, Groß-/Kleinschreibung und Leerzeichen am Rand egal. Heißen
    /// zwei Manager gleich, zählen beide - lieber ein Kader zu viel geladen als der richtige nicht.
    /// </summary>
    public static ParticipantMatch Match(IEnumerable<string> names, IEnumerable<LeagueManagerRef> managers)
    {
        var byName = managers
            .Where(manager => !string.IsNullOrWhiteSpace(manager.Id) && !string.IsNullOrWhiteSpace(manager.Name))
            .ToLookup(manager => manager.Name.Trim(), StringComparer.OrdinalIgnoreCase);

        var matched = new List<LeagueManagerRef>();
        var unresolved = new List<string>();
        foreach (var name in names)
        {
            var found = byName[name.Trim()].ToList();
            if (found.Count == 0)
            {
                unresolved.Add(name);
            }
            else
            {
                matched.AddRange(found);
            }
        }

        return new ParticipantMatch(matched.DistinctBy(manager => manager.Id).ToList(), unresolved);
    }
}
