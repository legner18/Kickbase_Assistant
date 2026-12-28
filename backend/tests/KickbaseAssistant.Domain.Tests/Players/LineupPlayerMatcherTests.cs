using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class LineupPlayerMatcherTests
{
    [Theory]
    [InlineData("Kimmich", "Kimmich", "joshua-kimmich")]
    [InlineData("Kramarić", "Kramaric", null)]
    [InlineData("El-Faouzi", "El Faouzi", null)]
    [InlineData("Min-jae", "Minjae", null)]
    [InlineData("O'Riley", "O’Riley", null)]
    public void Same_name_in_other_spelling_is_exact(string kickbaseName, string displayName, string? slug)
    {
        Assert.Equal(NameMatchQuality.Exact, LineupPlayerMatcher.Match(kickbaseName, displayName, slug));
    }

    [Theory]
    [InlineData("Kim", "Minjae", "minjae-kim")]
    [InlineData("Højlund", "Emil Højlund", "emil-hoejlund")]
    [InlineData("Møller Wolfe", "Møller", "jacob-moeller-wolfe")]
    [InlineData("Müller", "Thomas", "thomas-mueller")]
    [InlineData("Kramarić", "Andrej K.", "andrej-kramaric")]
    [InlineData("Min-jae Kim", "Kim", "minjae-kim")]
    [InlineData("N. Schlotterbeck", "Schlotti", "nico-schlotterbeck")]
    [InlineData("Díaz", "Luis D.", "luis-diaz")]
    public void Kickbase_name_inside_the_slug_matches_by_slug(string kickbaseName, string displayName, string slug)
    {
        Assert.Equal(NameMatchQuality.Slug, LineupPlayerMatcher.Match(kickbaseName, displayName, slug));
    }

    [Theory]
    [InlineData("Díaz", "Luis Díaz")]
    [InlineData("Luis Díaz", "Díaz")]
    [InlineData("Kim Min-jae", "Minjae")]
    public void One_name_containing_the_other_is_partial(string kickbaseName, string displayName)
    {
        Assert.Equal(NameMatchQuality.Partial, LineupPlayerMatcher.Match(kickbaseName, displayName, null));
    }

    [Theory]
    [InlineData("Can", "Duncan", "duncan-smith")]
    [InlineData("N. Schlotterbeck", "K. Schlotterbeck", "keven-schlotterbeck")]
    [InlineData("K.", "Karim", "karim-adeyemi")]
    [InlineData("", "Karim", "karim-adeyemi")]
    [InlineData("Kimmich", "Urbig", "jonas-urbig")]
    public void Different_or_insufficient_names_do_not_match(string kickbaseName, string displayName, string? slug)
    {
        Assert.Equal(NameMatchQuality.None, LineupPlayerMatcher.Match(kickbaseName, displayName, slug));
    }

    private sealed record Entry(string Name, string? Slug);

    private static PlayerAssignment<Entry> Assign(NamedPlayer[] players, params Entry[] entries) =>
        LineupPlayerMatcher.Assign(players, entries, entry => entry.Name, entry => entry.Slug);

    [Fact]
    public void Each_entry_goes_to_its_player()
    {
        var result = Assign(
            [new("1", "Kimmich"), new("2", "Kim"), new("3", "Urbig")],
            new Entry("Kimmich", "joshua-kimmich"),
            new Entry("Minjae", "minjae-kim"),
            new Entry("Neuzugang", "neu-zugang"));

        Assert.Equal("Kimmich", result.ByPlayerId["1"].Name);
        Assert.Equal("Minjae", result.ByPlayerId["2"].Name);
        Assert.False(result.ByPlayerId.ContainsKey("3"));
        Assert.Equal(["Neuzugang"], result.Unmatched.Select(entry => entry.Name));
        Assert.Empty(result.Conflicts);
        Assert.Empty(result.AmbiguousPlayerIds);
    }

    [Fact]
    public void Exact_match_wins_over_weaker_matches()
    {
        // "Müller" steckt auch in "Müller-Test", passt aber nur zum ersten genau.
        var result = Assign(
            [new("1", "Müller"), new("2", "Müller-Test")],
            new Entry("Müller", "jan-mueller"));

        Assert.Equal("1", Assert.Single(result.ByPlayerId).Key);
        Assert.Empty(result.Conflicts);
    }

    [Fact]
    public void Ambiguous_entry_is_assigned_to_nobody_and_reported()
    {
        var result = Assign(
            [new("1", "Bauer"), new("2", "Bauer")],
            new Entry("Bauer", "max-bauer"));

        Assert.Empty(result.ByPlayerId);
        Assert.Single(result.Unmatched);
        Assert.Contains("Bauer (1)", Assert.Single(result.Conflicts));
        Assert.Equal(["1", "2"], result.AmbiguousPlayerIds.Order());
    }

    [Fact]
    public void First_names_tell_namesakes_apart()
    {
        var result = Assign(
            [new("1", "El Mala", "Malek"), new("2", "El Mala", "Said")],
            new Entry("S. El Mala", null),
            new Entry("El Mala", "malek-el-mala"));

        Assert.Equal("malek-el-mala", result.ByPlayerId["1"].Slug);
        Assert.Equal("S. El Mala", result.ByPlayerId["2"].Name);
        Assert.Empty(result.Conflicts);
        Assert.Empty(result.AmbiguousPlayerIds);
    }

    [Fact]
    public void One_known_first_name_picks_between_two_entries()
    {
        var result = Assign(
            [new("1", "Bauer", "Tim")],
            new Entry("Max Bauer", "max-bauer"),
            new Entry("Tim Bauer", "tim-bauer"));

        Assert.Equal("tim-bauer", result.ByPlayerId["1"].Slug);
    }

    [Theory]
    [InlineData(null, "Said")] // Nur einer passt: der andere heißt eindeutig anders oder ist unbekannt.
    [InlineData("Malek", "Said")]
    public void Entry_goes_to_the_one_whose_first_name_fits(string? first, string second)
    {
        var result = Assign([new("1", "El Mala", first), new("2", "El Mala", second)], new Entry("El Mala", "said-el-mala"));

        Assert.Equal("2", Assert.Single(result.ByPlayerId).Key);
    }

    [Theory]
    [InlineData("Malek", null)] // Wer nicht passt, scheidet aus - aber der andere wird nicht geraten.
    [InlineData("Simon", "Said")] // Gleicher Anfangsbuchstabe.
    public void Unclear_first_names_stay_ambiguous(string? first, string? second)
    {
        var result = Assign([new("1", "El Mala", first), new("2", "El Mala", second)], new Entry("S. El Mala", null));

        Assert.Empty(result.ByPlayerId);
        Assert.Single(result.Conflicts);
    }

    [Theory]
    [InlineData("Jean-Philippe", "jean-philippe-mateta", true)]
    [InlineData("Said", "El Mala", false)]
    [InlineData(null, "said-el-mala", false)]
    [InlineData("Said", null, false)]
    public void First_name_must_appear_in_the_text(string? firstName, string? text, bool fits)
    {
        Assert.Equal(fits, LineupPlayerMatcher.FirstNameFits(firstName, text));
    }

    [Fact]
    public void Player_with_a_clear_entry_is_not_ambiguous()
    {
        // "Bauer" passt zu beiden nur teilweise; "Max Bauer" hat aber seinen eigenen, genauen Eintrag.
        var result = Assign(
            [new("1", "Max Bauer"), new("2", "Tim Bauer")],
            new Entry("Max Bauer", null),
            new Entry("Bauer", null));

        Assert.Equal("Max Bauer", result.ByPlayerId["1"].Name);
        Assert.Equal(["2"], result.AmbiguousPlayerIds);
    }

    [Fact]
    public void Player_matching_two_entries_equally_gets_none()
    {
        var result = Assign(
            [new("1", "Bauer")],
            new Entry("Max Bauer", "max-bauer"),
            new Entry("Tim Bauer", "tim-bauer"));

        Assert.Empty(result.ByPlayerId);
        Assert.Equal(2, result.Unmatched.Count);
        Assert.Single(result.Conflicts);
        Assert.Equal(["1"], result.AmbiguousPlayerIds);
    }

    [Fact]
    public void Player_prefers_the_better_of_two_entries()
    {
        var result = Assign(
            [new("1", "Bauer")],
            new Entry("Bauer", "max-bauer"),
            new Entry("Tim Bauer", "tim-bauer"));

        Assert.Equal("max-bauer", result.ByPlayerId["1"].Slug);
        Assert.Equal(["Tim Bauer"], result.Unmatched.Select(entry => entry.Name));
    }
}
