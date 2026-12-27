using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;

namespace KickbaseAssistant.Infrastructure.Players;

public static class UpcomingFixtureQuery
{
    /// <summary>
    /// Restprogramm aller Vereine. Geschrieben wird es vom Transfermarkt-Scan, nachts steht es
    /// stundenlang still - Spiele, die seitdem angepfiffen wurden, fallen deshalb hier heraus.
    /// </summary>
    public static IQueryable<TeamFixture> UpcomingFixtures(this AppDbContext dbContext, string competitionId) =>
        dbContext.TeamFixtures.Where(fixture =>
            fixture.CompetitionId == competitionId
            && !dbContext.LiveMatches.Any(match =>
                match.CompetitionId == competitionId
                && match.MatchdayNumber == fixture.MatchdayNumber
                && match.Status != LiveMatchStatus.NotStarted
                && (match.HomeTeamId == fixture.TeamId || match.AwayTeamId == fixture.TeamId)));
}
