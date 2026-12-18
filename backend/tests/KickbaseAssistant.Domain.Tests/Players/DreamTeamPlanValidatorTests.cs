using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class DreamTeamPlanValidatorTests
{
    // Bundesliga-Spieler: 2 TW, 5 ABW, 5 MF, 3 ST.
    private static readonly Dictionary<string, int> Players = new()
    {
        ["tw1"] = 1, ["tw2"] = 1,
        ["ab1"] = 2, ["ab2"] = 2, ["ab3"] = 2, ["ab4"] = 2, ["ab5"] = 2,
        ["mf1"] = 3, ["mf2"] = 3, ["mf3"] = 3, ["mf4"] = 3, ["mf5"] = 3,
        ["st1"] = 4, ["st2"] = 4, ["st3"] = 4,
    };

    private static readonly string?[] Valid442 = ["tw1", "ab1", "ab2", "ab3", "ab4", "mf1", "mf2", "mf3", "mf4", "st1", "st2"];

    private static Formation Parse(string text)
    {
        Assert.True(DreamTeamOptimizer.TryParseFormation(text, out var formation));
        return formation;
    }

    [Fact]
    public void SlotPositions_Follow_Formation()
    {
        Assert.Equal(new[] { 1, 2, 2, 2, 3, 3, 3, 3, 3, 4, 4 }, DreamTeamPlanValidator.SlotPositions(Parse("3-5-2")));
    }

    [Fact]
    public void Validate_Full442_IsValid()
    {
        Assert.Null(DreamTeamPlanValidator.Validate("4-4-2", 100_000_000, Valid442, Players));
    }

    [Fact]
    public void Validate_EmptySlots_AreAllowed()
    {
        string?[] slots = ["tw1", null, "ab2", "", "ab4", null, "mf2", null, null, "st1", "  "];
        Assert.Null(DreamTeamPlanValidator.Validate("4-4-2", null, slots, Players));
    }

    [Theory]
    [InlineData("4-4-3")]
    [InlineData("abc")]
    [InlineData(null)]
    public void Validate_UnknownFormation_IsRejected(string? formation)
    {
        Assert.Contains("Formation", DreamTeamPlanValidator.Validate(formation, null, Valid442, Players));
    }

    [Fact]
    public void Validate_NegativeBudget_IsRejected()
    {
        Assert.Contains("Budget", DreamTeamPlanValidator.Validate("4-4-2", -1, Valid442, Players));
    }

    [Fact]
    public void Validate_WrongSlotCount_IsRejected()
    {
        Assert.Contains("genau 11", DreamTeamPlanValidator.Validate("4-4-2", null, Valid442[..10], Players));
        Assert.Contains("genau 11", DreamTeamPlanValidator.Validate("4-4-2", null, null, Players));
    }

    [Fact]
    public void Validate_Duplicate_IsRejected()
    {
        var slots = Valid442.ToArray();
        slots[2] = "ab1";
        Assert.Contains("mehrfach", DreamTeamPlanValidator.Validate("4-4-2", null, slots, Players));
    }

    [Fact]
    public void Validate_UnknownPlayer_IsRejected()
    {
        var slots = Valid442.ToArray();
        slots[9] = "fremd";
        Assert.Contains("fremd", DreamTeamPlanValidator.Validate("4-4-2", null, slots, Players));
    }

    [Fact]
    public void Validate_WrongPosition_IsRejected()
    {
        var slots = Valid442.ToArray();
        slots[0] = "st3";
        Assert.Equal(
            "Platz 1 ist für Torwart, Spieler st3 spielt Sturm.",
            DreamTeamPlanValidator.Validate("4-4-2", null, slots, Players));
    }

    [Fact]
    public void Validate_PlanFor442_DoesNotFit352()
    {
        Assert.NotNull(DreamTeamPlanValidator.Validate("3-5-2", null, Valid442, Players));
    }

    [Fact]
    public void Resolve_KeepsCurrentPlayers()
    {
        var (slots, removed) = DreamTeamPlanValidator.Resolve(Parse("4-4-2"), Valid442, Players);
        Assert.Equal(Valid442, slots);
        Assert.Equal(0, removed);
    }

    [Fact]
    public void Resolve_EmptiesSlotsOfGoneOrMovedPlayers()
    {
        var current = new Dictionary<string, int>(Players);
        current.Remove("mf1");
        current["ab2"] = 3;

        var (slots, removed) = DreamTeamPlanValidator.Resolve(Parse("4-4-2"), Valid442, current);

        Assert.Null(slots[2]);
        Assert.Null(slots[5]);
        Assert.Equal("ab1", slots[1]);
        Assert.Equal(2, removed);
    }

    [Fact]
    public void Resolve_PadsShortAndCutsLongPlans()
    {
        var (shortSlots, shortRemoved) = DreamTeamPlanValidator.Resolve(Parse("4-4-2"), ["tw1", ""], Players);
        Assert.Equal(11, shortSlots.Count);
        Assert.Equal("tw1", shortSlots[0]);
        Assert.All(shortSlots.Skip(1), Assert.Null);
        Assert.Equal(0, shortRemoved);

        var (longSlots, longRemoved) = DreamTeamPlanValidator.Resolve(Parse("4-4-2"), [.. Valid442, "st3"], Players);
        Assert.Equal(Valid442, longSlots);
        Assert.Equal(1, longRemoved);
    }

    [Fact]
    public void Resolve_DropsDuplicates()
    {
        var slots = Valid442.ToArray();
        slots[2] = "ab1";

        var (resolved, removed) = DreamTeamPlanValidator.Resolve(Parse("4-4-2"), slots, Players);

        Assert.Equal("ab1", resolved[1]);
        Assert.Null(resolved[2]);
        Assert.Equal(1, removed);
    }
}
