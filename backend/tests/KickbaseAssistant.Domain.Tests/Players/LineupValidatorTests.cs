using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class LineupValidatorTests
{
    // Kader: 2 TW, 5 ABW, 5 MF, 3 ST.
    private static readonly Dictionary<string, int> Squad = new()
    {
        ["tw1"] = 1, ["tw2"] = 1,
        ["ab1"] = 2, ["ab2"] = 2, ["ab3"] = 2, ["ab4"] = 2, ["ab5"] = 2,
        ["mf1"] = 3, ["mf2"] = 3, ["mf3"] = 3, ["mf4"] = 3, ["mf5"] = 3,
        ["st1"] = 4, ["st2"] = 4, ["st3"] = 4,
    };

    private static readonly string[] Valid442 = ["st1", "st2", "tw1", "ab1", "ab2", "ab3", "ab4", "mf1", "mf2", "mf3", "mf4"];

    [Fact]
    public void Validate_Matching442_IsValid()
    {
        Assert.Null(LineupValidator.Validate("4-4-2", Valid442, Squad));
    }

    [Theory]
    [InlineData("4-4-3")]
    [InlineData("2-5-3")]
    [InlineData("abc")]
    [InlineData(null)]
    public void Validate_UnknownFormation_IsRejected(string? formation)
    {
        Assert.Contains("Formation", LineupValidator.Validate(formation, Valid442, Squad));
    }

    [Theory]
    [InlineData("3-6-1")]
    [InlineData("4-2-4")]
    [InlineData("5-2-3")]
    public void ParseFormation_AcceptsKickbasesExtraFormations(string text)
    {
        Assert.Equal(text, LineupValidator.ParseFormation(text)?.ToString());
    }

    [Fact]
    public void Validate_Matching523_IsValid()
    {
        string[] lineup = ["tw1", "ab1", "ab2", "ab3", "ab4", "ab5", "mf1", "mf2", "st1", "st2", "st3"];

        Assert.Null(LineupValidator.Validate("5-2-3", lineup, Squad));
    }

    [Theory]
    [InlineData("3-6-1", true)]
    [InlineData(" 2-5-3 ", true)] // keine Kickbase-Formation, aber vollständig - wird angezeigt
    [InlineData("4-4-3", false)]
    [InlineData("0-5-5", false)]
    [InlineData("4-4", false)]
    [InlineData(null, false)]
    public void Formation_TryParse_AcceptsEveryCompleteFormation(string? text, bool valid)
    {
        Assert.Equal(valid, Formation.TryParse(text, out var formation));
        if (valid)
        {
            Assert.Equal(text!.Trim(), formation.ToString());
        }
    }

    [Fact]
    public void Validate_TenPlayers_IsRejected()
    {
        Assert.Contains("genau 11", LineupValidator.Validate("4-4-2", Valid442[..10], Squad));
    }

    [Fact]
    public void Validate_DuplicatePlayer_IsRejected()
    {
        string[] ids = [.. Valid442[..10], "st1"];
        Assert.Contains("mehrfach", LineupValidator.Validate("4-4-2", ids, Squad));
    }

    [Fact]
    public void Validate_ForeignPlayer_IsRejected()
    {
        string[] ids = [.. Valid442[..10], "fremd"];
        Assert.Contains("nicht in deinem Kader", LineupValidator.Validate("4-4-2", ids, Squad));
    }

    [Fact]
    public void Validate_TwoGoalkeepers_IsRejected()
    {
        string[] ids = ["tw1", "tw2", "ab1", "ab2", "ab3", "ab4", "mf1", "mf2", "mf3", "mf4", "st1"];
        Assert.Contains("Torwart", LineupValidator.Validate("4-4-2", ids, Squad));
    }

    [Fact]
    public void Validate_CountsDoNotMatchFormation_IsRejected()
    {
        // Gültige 4-4-2-Elf, aber als 3-4-3 gemeldet.
        Assert.Contains("Abwehr", LineupValidator.Validate("3-4-3", Valid442, Squad));
    }

    [Fact]
    public void OrderForKickbase_SortsGoalkeeperDefenceMidfieldAttack()
    {
        var ordered = LineupValidator.OrderForKickbase(Valid442, Squad);

        Assert.Equal(["tw1", "ab1", "ab2", "ab3", "ab4", "mf1", "mf2", "mf3", "mf4", "st1", "st2"], ordered);
    }
}
