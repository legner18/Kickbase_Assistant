using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class StartingChanceCalculatorTests
{
    [Theory]
    [InlineData(0, 1, StartingChance.Certain, LineupStatus.Starting)]
    [InlineData(0, 2, StartingChance.Expected, LineupStatus.Starting)]
    [InlineData(1, 2, StartingChance.Uncertain, LineupStatus.Bench)]
    [InlineData(1, 3, StartingChance.Uncertain, LineupStatus.Bench)]
    [InlineData(2, 3, StartingChance.Unlikely, LineupStatus.Bench)]
    public void Lineup_without_icon_is_rated_by_rank_in_the_slot(
        int indexInSlot, int candidatesInSlot, StartingChance expectedChance, LineupStatus expectedStatus)
    {
        var result = StartingChanceCalculator.FromLineup(new PredictedLineupSpot(indexInSlot, candidatesInSlot, null));

        Assert.Equal(expectedChance, result.Chance);
        Assert.Equal(expectedStatus, result.Status);
        Assert.Null(result.Reason);
    }

    [Theory]
    [InlineData("Verletzt")]
    [InlineData("Verletzung")]
    [InlineData("Gesperrt")]
    [InlineData(" aufbautraining ")]
    public void Lineup_with_ruled_out_icon_is_out_even_as_only_candidate(string icon)
    {
        var result = StartingChanceCalculator.FromLineup(new PredictedLineupSpot(0, 1, icon));

        Assert.Equal(StartingChance.RuledOut, result.Chance);
        Assert.Equal(LineupStatus.Out, result.Status);
        Assert.Equal(icon.Trim(), result.Reason);
    }

    [Theory]
    [InlineData(0, 1, "Angeschlagen", StartingChance.Uncertain, LineupStatus.Doubtful)]
    [InlineData(0, 2, "Fraglich", StartingChance.Uncertain, LineupStatus.Doubtful)]
    [InlineData(1, 2, "Rotationsgefahr", StartingChance.Uncertain, LineupStatus.Doubtful)]
    [InlineData(2, 3, "Angeschlagen", StartingChance.Unlikely, LineupStatus.Bench)]
    [InlineData(0, 1, "Ganz neues Icon", StartingChance.Uncertain, LineupStatus.Doubtful)]
    public void Lineup_with_doubtful_or_unknown_icon_is_at_best_uncertain(
        int indexInSlot, int candidatesInSlot, string icon, StartingChance expectedChance, LineupStatus expectedStatus)
    {
        var result = StartingChanceCalculator.FromLineup(new PredictedLineupSpot(indexInSlot, candidatesInSlot, icon));

        Assert.Equal(expectedChance, result.Chance);
        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal(icon, result.Reason);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Empty_icon_counts_as_no_icon(string? icon)
    {
        var result = StartingChanceCalculator.FromLineup(new PredictedLineupSpot(0, 1, icon));

        Assert.Equal(StartingChance.Certain, result.Chance);
        Assert.Null(result.Reason);
    }

    [Theory]
    [InlineData("Verletzung")]
    [InlineData("Aufbautraining")]
    [InlineData("Rote Karte")]
    [InlineData("Gelb-Rote Karte")]
    [InlineData("5. Gelbe Karte")]
    [InlineData("Nicht im Kader")]
    public void Injury_list_with_absence_reason_is_ruled_out(string reason)
    {
        var result = StartingChanceCalculator.Assess(null, reason);

        Assert.Equal(StartingChance.RuledOut, result.Chance);
        Assert.Equal(LineupStatus.Out, result.Status);
        Assert.Equal(reason, result.Reason);
    }

    [Theory]
    [InlineData("Schwerer angeschlagen ")]
    [InlineData("Krankheit")]
    [InlineData("")]
    public void Injury_list_with_other_reason_is_unlikely(string reason)
    {
        var result = StartingChanceCalculator.Assess(null, reason);

        Assert.Equal(StartingChance.Unlikely, result.Chance);
        Assert.Equal(LineupStatus.Bench, result.Status);
    }

    [Fact]
    public void Trailing_space_in_reason_is_trimmed()
    {
        Assert.Equal("Schwerer angeschlagen", StartingChanceCalculator.Assess(null, "Schwerer angeschlagen ").Reason);
    }

    [Fact]
    public void Neither_in_lineup_nor_on_injury_list_is_unlikely()
    {
        var result = StartingChanceCalculator.Assess(null, null);

        Assert.Equal(StartingChance.Unlikely, result.Chance);
        Assert.Equal(LineupStatus.Bench, result.Status);
        Assert.Null(result.Reason);
    }

    [Fact]
    public void Lineup_wins_over_injury_list()
    {
        var result = StartingChanceCalculator.Assess(new PredictedLineupSpot(0, 2, null), "Verletzung");

        Assert.Equal(StartingChance.Expected, result.Chance);
        Assert.Equal(LineupStatus.Starting, result.Status);
    }

    [Theory]
    [InlineData(true, null, StartingChance.Certain, LineupStatus.Starting)]
    [InlineData(true, LineupStatus.Out, StartingChance.Certain, LineupStatus.Starting)]
    [InlineData(true, LineupStatus.Bench, StartingChance.Certain, LineupStatus.Starting)]
    [InlineData(false, LineupStatus.Starting, StartingChance.Unlikely, LineupStatus.Bench)]
    [InlineData(false, LineupStatus.Doubtful, StartingChance.Unlikely, LineupStatus.Bench)]
    [InlineData(false, LineupStatus.Bench, StartingChance.Unlikely, LineupStatus.Bench)]
    [InlineData(false, null, StartingChance.Unlikely, LineupStatus.Bench)]
    [InlineData(false, LineupStatus.Out, StartingChance.RuledOut, LineupStatus.Out)]
    public void Official_starting_eleven_is_certain_and_keeps_absences(
        bool inStartingEleven, LineupStatus? latestStatus, StartingChance expectedChance, LineupStatus expectedStatus)
    {
        var result = StartingChanceCalculator.FromOfficialLineup(inStartingEleven, latestStatus);

        Assert.Equal(expectedChance, result.Chance);
        Assert.Equal(expectedStatus, result.Status);
        Assert.Null(result.Reason);
    }

    [Theory]
    [InlineData(StartingChance.Certain, false, LineupStatus.Starting)]
    [InlineData(StartingChance.Expected, true, LineupStatus.Starting)]
    [InlineData(StartingChance.Uncertain, true, LineupStatus.Doubtful)]
    [InlineData(StartingChance.Uncertain, false, LineupStatus.Bench)]
    [InlineData(StartingChance.Unlikely, true, LineupStatus.Bench)]
    [InlineData(StartingChance.RuledOut, false, LineupStatus.Out)]
    public void Legacy_status_is_derived_from_the_chance(StartingChance chance, bool flagged, LineupStatus expected)
    {
        Assert.Equal(expected, StartingChanceCalculator.ToLineupStatus(chance, flagged));
    }

    [Theory]
    [InlineData(LineupStatus.Starting, LineupStatus.Bench, true)]
    [InlineData(LineupStatus.Starting, LineupStatus.Doubtful, true)]
    [InlineData(LineupStatus.Starting, LineupStatus.Out, true)]
    [InlineData(LineupStatus.Starting, LineupStatus.Starting, false)]
    [InlineData(LineupStatus.Bench, LineupStatus.Starting, false)]
    [InlineData(LineupStatus.Bench, LineupStatus.Out, false)]
    [InlineData(LineupStatus.Doubtful, LineupStatus.Out, false)]
    [InlineData(null, LineupStatus.Bench, false)]
    public void Only_starting_to_non_starting_is_a_downgrade(LineupStatus? previous, LineupStatus current, bool expected)
    {
        Assert.Equal(expected, StartingChanceCalculator.IsDowngrade(previous, current));
    }

    [Theory]
    [InlineData(LineupStatus.Starting, LineupStatus.Bench, true)]
    [InlineData(LineupStatus.Starting, LineupStatus.Out, true)]
    [InlineData(LineupStatus.Doubtful, LineupStatus.Out, true)]
    [InlineData(LineupStatus.Bench, LineupStatus.Out, true)]
    [InlineData(LineupStatus.Out, LineupStatus.Out, false)]
    [InlineData(LineupStatus.Bench, LineupStatus.Doubtful, false)]
    [InlineData(LineupStatus.Bench, LineupStatus.Starting, false)]
    [InlineData(null, LineupStatus.Out, false)]
    public void Watcher_reports_downgrades_and_new_absences(LineupStatus? previous, LineupStatus current, bool expected)
    {
        Assert.Equal(expected, StartingChanceCalculator.ShouldNotify(previous, current));
    }

    [Theory]
    [InlineData(StartingChance.Certain, 100)]
    [InlineData(StartingChance.Expected, 80)]
    [InlineData(StartingChance.Uncertain, 50)]
    [InlineData(StartingChance.Unlikely, 20)]
    [InlineData(StartingChance.RuledOut, 0)]
    public void Level_counts_the_same_for_market_score_and_expected_points(StartingChance chance, double expectedScore)
    {
        // Der alte Status ist gröber und darf nichts ändern, wenn es eine Stufe gibt.
        Assert.All(Enum.GetValues<LineupStatus>(), status =>
        {
            var probability = StartingChanceCalculator.Probability(chance, status);
            Assert.Equal(expectedScore / 100, probability);
            Assert.Equal(expectedScore, StartingChanceCalculator.LineupScore(probability));
        });
    }

    [Theory]
    [InlineData(LineupStatus.Starting, 1.0)]
    [InlineData(LineupStatus.Doubtful, 0.5)]
    [InlineData(LineupStatus.Bench, 0.2)]
    [InlineData(LineupStatus.Out, 0.0)]
    public void Rows_of_the_old_scraper_count_by_status(LineupStatus status, double expected)
    {
        Assert.Equal(expected, StartingChanceCalculator.Probability(null, status));
    }

    [Fact]
    public void Levels_have_the_fixed_numbers_of_the_api()
    {
        Assert.Equal([1, 2, 3, 4, 5], Enum.GetValues<StartingChance>().Select(chance => (int)chance));
    }

    [Theory]
    [InlineData("Angeschlagen", true)]
    [InlineData("verletzt", true)]
    [InlineData("Ganz neues Icon", false)]
    [InlineData("", false)]
    public void Known_icons(string icon, bool expected)
    {
        Assert.Equal(expected, StartingChanceCalculator.IsKnownIcon(icon));
    }

    [Theory]
    [InlineData("Schwerer angeschlagen ", true)]
    [InlineData("Rote Karte", true)]
    [InlineData("Krankheit", false)]
    public void Known_injury_reasons(string reason, bool expected)
    {
        Assert.Equal(expected, StartingChanceCalculator.IsKnownInjuryReason(reason));
    }
}
