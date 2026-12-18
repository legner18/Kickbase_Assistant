using KickbaseAssistant.Infrastructure.LigaInsider;

namespace KickbaseAssistant.Infrastructure.Tests.LigaInsider;

public class LigaInsiderTeamMapTests
{
    [Theory]
    [InlineData("tsg-hoffenheim", "tsg-1899-hoffenheim")]
    [InlineData("1-fsv-mainz-05", "fsv-mainz-05")]
    [InlineData("1-fc-union-berlin", "1fc-union-berlin")]
    [InlineData("fc-bayern-muenchen", "fc-bayern-muenchen")]
    [InlineData("1-fc-koeln", "1-fc-koeln")]
    public void Crest_slug_of_the_same_team_matches_the_team_page(string teamPageSlug, string crestSlug)
    {
        Assert.True(LigaInsiderTeamMap.IsSameTeam(teamPageSlug, crestSlug));
    }

    [Theory]
    [InlineData("borussia-dortmund", "borussia-moenchengladbach")]
    [InlineData("sc-freiburg", "sc-paderborn-07")]
    [InlineData("", "")]
    public void Different_teams_do_not_match(string teamPageSlug, string crestSlug)
    {
        Assert.False(LigaInsiderTeamMap.IsSameTeam(teamPageSlug, crestSlug));
    }

    [Fact]
    public void No_two_mapped_teams_count_as_the_same()
    {
        var slugs = LigaInsiderTeamMap.TeamPages.Select(teamPage => teamPage.Slug).ToList();

        foreach (var slug in slugs)
        {
            Assert.Equal([slug], slugs.Where(other => LigaInsiderTeamMap.IsSameTeam(slug, other)));
        }
    }
}
