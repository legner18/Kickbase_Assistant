using KickbaseAssistant.Domain.Auth;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Market;
using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Domain.News;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Player> Players => Set<Player>();
    public DbSet<MarketValueSnapshot> MarketValueSnapshots => Set<MarketValueSnapshot>();
    public DbSet<LineupPrediction> LineupPredictions => Set<LineupPrediction>();
    public DbSet<SellAlert> SellAlerts => Set<SellAlert>();
    public DbSet<MarketScanResult> MarketScanResults => Set<MarketScanResult>();
    public DbSet<SquadPlayerScore> SquadPlayerScores => Set<SquadPlayerScore>();
    public DbSet<League> Leagues => Set<League>();
    public DbSet<LeagueTransfer> LeagueTransfers => Set<LeagueTransfer>();
    public DbSet<LeagueManagerStat> LeagueManagerStats => Set<LeagueManagerStat>();
    public DbSet<SquadMembership> SquadMemberships => Set<SquadMembership>();
    public DbSet<PlayerMatchdayPerformance> PlayerMatchdayPerformances => Set<PlayerMatchdayPerformance>();
    public DbSet<BalanceAlertSent> BalanceAlertsSent => Set<BalanceAlertSent>();
    public DbSet<LeagueBalanceStatus> LeagueBalanceStatuses => Set<LeagueBalanceStatus>();
    public DbSet<TeamFixture> TeamFixtures => Set<TeamFixture>();
    public DbSet<Team> Teams => Set<Team>();
    public DbSet<PlayerSaleLock> PlayerSaleLocks => Set<PlayerSaleLock>();
    public DbSet<MarketListingHistory> MarketListingHistories => Set<MarketListingHistory>();
    public DbSet<PlayerMarking> PlayerMarkings => Set<PlayerMarking>();
    public DbSet<LiveMatch> LiveMatches => Set<LiveMatch>();
    public DbSet<LiveMatchPlayer> LiveMatchPlayers => Set<LiveMatchPlayer>();
    public DbSet<LiveMatchPlayerEvent> LiveMatchPlayerEvents => Set<LiveMatchPlayerEvent>();
    public DbSet<LiveManagerScore> LiveManagerScores => Set<LiveManagerScore>();
    public DbSet<LiveManagerPlayer> LiveManagerPlayers => Set<LiveManagerPlayer>();
    public DbSet<AssignedPlayerValue> AssignedPlayerValues => Set<AssignedPlayerValue>();
    public DbSet<OwnMarketOffer> OwnMarketOffers => Set<OwnMarketOffer>();
    public DbSet<ManagerMatchdayResult> ManagerMatchdayResults => Set<ManagerMatchdayResult>();
    public DbSet<MatchOdds> MatchOdds => Set<MatchOdds>();
    public DbSet<SetPieceTaker> SetPieceTakers => Set<SetPieceTaker>();
    public DbSet<CupMatch> CupMatches => Set<CupMatch>();
    public DbSet<MatchForecast> MatchForecasts => Set<MatchForecast>();
    public DbSet<LigaInsiderNewsItem> LigaInsiderNews => Set<LigaInsiderNewsItem>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<LeagueMember> LeagueMembers => Set<LeagueMember>();
    public DbSet<PreparedBid> PreparedBids => Set<PreparedBid>();
    public DbSet<DreamTeamPlan> DreamTeamPlans => Set<DreamTeamPlan>();
    public DbSet<JobStatus> JobStatuses => Set<JobStatus>();
    public DbSet<JobRun> JobRuns => Set<JobRun>();
    public DbSet<ServiceHeartbeat> ServiceHeartbeats => Set<ServiceHeartbeat>();
    public DbSet<KickbaseCallStat> KickbaseCallStats => Set<KickbaseCallStat>();
    public DbSet<ServerSample> ServerSamples => Set<ServerSample>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AssignedPlayerValue>(assigned =>
        {
            assigned.Property(entity => entity.LeagueId).IsRequired().HasMaxLength(50);
            assigned.Property(entity => entity.ManagerId).IsRequired().HasMaxLength(50);
            assigned.Property(entity => entity.PlayerId).IsRequired().HasMaxLength(50);

            assigned.HasIndex(entity => new { entity.LeagueId, entity.ManagerId, entity.PlayerId }).IsUnique();
        });

        builder.Entity<LigaInsiderNewsItem>(news =>
        {
            news.Property(entity => entity.Id).ValueGeneratedNever();
            news.Property(entity => entity.Title).IsRequired().HasMaxLength(500);
            news.Property(entity => entity.Url).IsRequired().HasMaxLength(500);
            news.Property(entity => entity.PlayerName).HasMaxLength(200);
            news.Property(entity => entity.TeamName).HasMaxLength(200);
            news.Property(entity => entity.Category).HasMaxLength(100);
            news.Property(entity => entity.PlayerId).HasMaxLength(50);

            news.HasIndex(entity => entity.FirstSeenAt);
        });

        builder.Entity<AppUser>(user =>
        {
            user.Property(entity => entity.Id).HasMaxLength(50);
            user.Property(entity => entity.Email).IsRequired().HasMaxLength(200);
            user.Property(entity => entity.Name).IsRequired().HasMaxLength(200);
            user.Property(entity => entity.EncryptedPassword).IsRequired().HasMaxLength(1000);
            user.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(10);
            user.Property(entity => entity.KickbaseCheckError).HasMaxLength(AppUser.MaxCheckErrorLength);
            user.Ignore(entity => entity.CanSync);

            user.HasIndex(entity => entity.Email);
        });

        builder.Entity<PreparedBid>(bid =>
        {
            bid.Property(entity => entity.UserId).IsRequired().HasMaxLength(50);
            bid.Property(entity => entity.LeagueId).IsRequired().HasMaxLength(50);
            bid.Property(entity => entity.PlayerId).IsRequired().HasMaxLength(50);
            bid.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(10);
            bid.Property(entity => entity.Error).HasMaxLength(PreparedBid.MaxErrorLength);

            bid.HasIndex(entity => new { entity.LeagueId, entity.UserId, entity.PlayerId }).IsUnique();
        });

        builder.Entity<DreamTeamPlan>(plan =>
        {
            plan.Property(entity => entity.UserId).IsRequired().HasMaxLength(50);
            plan.Property(entity => entity.LeagueId).IsRequired().HasMaxLength(50);
            plan.Property(entity => entity.Formation).IsRequired().HasMaxLength(DreamTeamPlan.MaxFormationLength);

            plan.HasIndex(entity => new { entity.LeagueId, entity.UserId }).IsUnique();
        });

        builder.Entity<LeagueMember>(member =>
        {
            member.Property(entity => entity.LeagueId).IsRequired().HasMaxLength(50);
            member.Property(entity => entity.UserId).IsRequired().HasMaxLength(50);

            member.HasIndex(entity => new { entity.LeagueId, entity.UserId }).IsUnique();
            member.HasIndex(entity => entity.UserId);
        });

        builder.Entity<AuthSession>(session =>
        {
            session.Property(entity => entity.TokenHash).IsRequired().HasMaxLength(64);
            session.Property(entity => entity.DeviceName).IsRequired().HasMaxLength(100);
            session.Property(entity => entity.Client).HasConversion<string>().HasMaxLength(10);

            session.Property(entity => entity.UserId).IsRequired().HasMaxLength(50);
            session.HasIndex(entity => entity.TokenHash).IsUnique();
            session.HasIndex(entity => entity.UserId);
        });

        builder.Entity<PushDevice>(device =>
        {
            device.Property(entity => entity.Endpoint).IsRequired().HasMaxLength(1000);
            device.Property(entity => entity.P256dh).IsRequired().HasMaxLength(200);
            device.Property(entity => entity.Auth).IsRequired().HasMaxLength(100);
            device.Property(entity => entity.NewsScope).HasConversion<string>().HasMaxLength(10);
            device.Property(entity => entity.Channel).HasConversion<string>().HasMaxLength(10);

            device.Property(entity => entity.UserId).IsRequired().HasMaxLength(50);
            device.HasIndex(entity => entity.Endpoint).IsUnique();
            device.HasIndex(entity => entity.UserId);
        });

        builder.Entity<MatchOdds>(odds =>
        {
            odds.Property(entity => entity.MatchId).IsRequired().HasMaxLength(50);
            odds.Property(entity => entity.CompetitionId).IsRequired().HasMaxLength(50);
            odds.Property(entity => entity.SourceHomeTeam).IsRequired().HasMaxLength(200);
            odds.Property(entity => entity.SourceAwayTeam).IsRequired().HasMaxLength(200);

            odds.HasIndex(entity => entity.MatchId).IsUnique();
        });

        builder.Entity<SetPieceTaker>(taker =>
        {
            taker.Property(entity => entity.PlayerId).IsRequired().HasMaxLength(50);
            taker.Property(entity => entity.Kind).HasConversion<string>().HasMaxLength(10);

            taker.HasIndex(entity => new { entity.PlayerId, entity.Kind }).IsUnique();

            taker.HasOne(entity => entity.Player)
                .WithMany()
                .HasForeignKey(entity => entity.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CupMatch>(match =>
        {
            match.Property(entity => entity.TeamId).IsRequired().HasMaxLength(50);
            match.Property(entity => entity.Competition).IsRequired().HasMaxLength(50);
            match.Property(entity => entity.OpponentName).IsRequired().HasMaxLength(200);

            match.HasIndex(entity => new { entity.TeamId, entity.KickoffAt });
        });

        builder.Entity<MatchForecast>(forecast =>
        {
            forecast.HasKey(entity => new { entity.MatchId, entity.PlayerId });
            forecast.Property(entity => entity.MatchId).HasMaxLength(50);
            forecast.Property(entity => entity.PlayerId).HasMaxLength(50);
            forecast.Property(entity => entity.TeamId).IsRequired().HasMaxLength(50);

            // Mit dem neuen Spielplan räumt der LiveMatchJob die Spiele der alten Saison weg, die Prognosen dazu auch.
            forecast.HasOne(entity => entity.Match)
                .WithMany()
                .HasForeignKey(entity => entity.MatchId)
                .OnDelete(DeleteBehavior.Cascade);
            forecast.HasOne(entity => entity.Player)
                .WithMany()
                .HasForeignKey(entity => entity.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ManagerMatchdayResult>(result =>
        {
            result.Property(entity => entity.LeagueId).IsRequired().HasMaxLength(50);
            result.Property(entity => entity.ManagerId).IsRequired().HasMaxLength(50);
            result.Property(entity => entity.ManagerName).IsRequired().HasMaxLength(200);

            result.HasIndex(entity => new { entity.LeagueId, entity.ManagerId, entity.MatchdayNumber }).IsUnique();
        });

        builder.Entity<OwnMarketOffer>(offer =>
        {
            offer.Property(entity => entity.LeagueId).IsRequired().HasMaxLength(50);
            offer.Property(entity => entity.PlayerId).IsRequired().HasMaxLength(50);
            offer.Property(entity => entity.PlayerName).IsRequired().HasMaxLength(200);

            offer.Property(entity => entity.UserId).IsRequired().HasMaxLength(50);
            offer.HasIndex(entity => new { entity.LeagueId, entity.UserId, entity.PlayerId }).IsUnique();
        });

        builder.Entity<Player>(p =>
        {
            p.Property(x => x.Id).HasMaxLength(50);
            p.Property(x => x.Name).IsRequired().HasMaxLength(200);
            p.Property(x => x.FirstName).HasMaxLength(100);
            p.Property(x => x.TeamId).IsRequired().HasMaxLength(50);
            p.Property(x => x.TeamName).HasMaxLength(200);

            p.HasIndex(x => x.TeamId);
            p.HasIndex(x => x.IsInSquad);

            p.HasMany(x => x.MarketValueSnapshots)
                .WithOne(s => s.Player)
                .HasForeignKey(s => s.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            p.HasMany(x => x.LineupPredictions)
                .WithOne(l => l.Player)
                .HasForeignKey(l => l.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            p.HasMany(x => x.SellAlerts)
                .WithOne(a => a.Player)
                .HasForeignKey(a => a.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            p.HasMany(x => x.MarketScanResults)
                .WithOne(r => r.Player)
                .HasForeignKey(r => r.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            p.HasMany(x => x.SquadPlayerScores)
                .WithOne(r => r.Player)
                .HasForeignKey(r => r.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);

            p.HasMany(x => x.MatchdayPerformances)
                .WithOne(m => m.Player)
                .HasForeignKey(m => m.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<MarketValueSnapshot>(s =>
        {
            s.HasIndex(x => new { x.PlayerId, x.Date }).IsUnique();
        });

        builder.Entity<PlayerMatchdayPerformance>(m =>
        {
            m.Property(x => x.SeasonId).IsRequired().HasMaxLength(20);

            m.HasIndex(x => new { x.PlayerId, x.SeasonId, x.MatchdayNumber }).IsUnique();
        });

        builder.Entity<BalanceAlertSent>(a =>
        {
            a.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            a.Property(x => x.Window).HasConversion<string>().HasMaxLength(20);

            a.Property(x => x.UserId).IsRequired().HasMaxLength(50);
            a.HasIndex(x => new { x.LeagueId, x.UserId, x.MatchdayNumber, x.Window }).IsUnique();
        });

        builder.Entity<LeagueBalanceStatus>(s =>
        {
            s.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            s.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);

            s.Property(x => x.UserId).IsRequired().HasMaxLength(50);
            s.HasIndex(x => new { x.LeagueId, x.UserId }).IsUnique();
        });

        builder.Entity<TeamFixture>(f =>
        {
            f.Property(x => x.CompetitionId).IsRequired().HasMaxLength(50);
            f.Property(x => x.TeamId).IsRequired().HasMaxLength(50);
            f.Property(x => x.OpponentTeamId).IsRequired().HasMaxLength(50);
            f.Property(x => x.OpponentTeamName).HasMaxLength(200);

            f.HasIndex(x => new { x.CompetitionId, x.TeamId, x.MatchdayNumber }).IsUnique();
        });

        builder.Entity<Team>(t =>
        {
            t.Property(x => x.Id).HasMaxLength(50);
            t.Property(x => x.CompetitionId).IsRequired().HasMaxLength(50);
            t.Property(x => x.Name).IsRequired().HasMaxLength(200);
            t.Property(x => x.ImageUrl).HasMaxLength(500);
        });

        builder.Entity<PlayerSaleLock>(l =>
        {
            l.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            l.Property(x => x.PlayerId).IsRequired().HasMaxLength(50);

            l.Property(x => x.UserId).IsRequired().HasMaxLength(50);
            l.HasIndex(x => new { x.LeagueId, x.UserId, x.PlayerId }).IsUnique();
        });

        builder.Entity<MarketListingHistory>(h =>
        {
            h.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            h.Property(x => x.PlayerId).IsRequired().HasMaxLength(50);
            h.Property(x => x.PlayerName).IsRequired().HasMaxLength(200);
            h.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(10);

            h.HasIndex(x => new { x.LeagueId, x.PlayerId, x.Outcome });
        });

        builder.Entity<PlayerMarking>(m =>
        {
            m.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            m.Property(x => x.PlayerId).IsRequired().HasMaxLength(50);
            m.Property(x => x.Color).HasConversion<string>().HasMaxLength(10);
            m.Property(x => x.OwnLineupEstimate).HasConversion<string>().HasMaxLength(20);

            m.Property(x => x.UserId).IsRequired().HasMaxLength(50);
            m.HasIndex(x => new { x.LeagueId, x.UserId, x.PlayerId }).IsUnique();
        });

        builder.Entity<LiveMatch>(match =>
        {
            match.Property(entity => entity.Id).HasMaxLength(50);
            match.Property(entity => entity.CompetitionId).IsRequired().HasMaxLength(50);
            match.Property(entity => entity.HomeTeamId).IsRequired().HasMaxLength(50);
            match.Property(entity => entity.HomeTeamName).HasMaxLength(200);
            match.Property(entity => entity.HomeTeamSymbol).HasMaxLength(10);
            match.Property(entity => entity.AwayTeamId).IsRequired().HasMaxLength(50);
            match.Property(entity => entity.AwayTeamName).HasMaxLength(200);
            match.Property(entity => entity.AwayTeamSymbol).HasMaxLength(10);
            match.Property(entity => entity.Minute).HasMaxLength(10);
            match.Property(entity => entity.Status).HasConversion<string>().HasMaxLength(20);

            match.HasIndex(entity => new { entity.CompetitionId, entity.KickoffAt });

            match.HasMany(entity => entity.Players)
                .WithOne(player => player.Match)
                .HasForeignKey(player => player.MatchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LiveMatchPlayer>(player =>
        {
            player.Property(entity => entity.MatchId).IsRequired().HasMaxLength(50);
            player.Property(entity => entity.TeamId).IsRequired().HasMaxLength(50);
            player.Property(entity => entity.PlayerId).IsRequired().HasMaxLength(50);
            player.Property(entity => entity.PlayerName).IsRequired().HasMaxLength(200);

            player.HasIndex(entity => new { entity.MatchId, entity.TeamId, entity.PlayerId }).IsUnique();

            player.HasMany(entity => entity.Events)
                .WithOne(matchEvent => matchEvent.Player)
                .HasForeignKey(matchEvent => matchEvent.LiveMatchPlayerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LiveMatchPlayerEvent>(matchEvent =>
        {
            matchEvent.Property(entity => entity.EventId).IsRequired().HasMaxLength(50);
            matchEvent.Property(entity => entity.Title).HasMaxLength(200);

            matchEvent.HasIndex(entity => new { entity.LiveMatchPlayerId, entity.EventId }).IsUnique();
        });

        builder.Entity<LiveManagerScore>(score =>
        {
            score.Property(entity => entity.LeagueId).IsRequired().HasMaxLength(50);
            score.Property(entity => entity.ManagerId).IsRequired().HasMaxLength(50);
            score.Property(entity => entity.ManagerName).IsRequired().HasMaxLength(200);

            score.HasIndex(entity => new { entity.LeagueId, entity.ManagerId, entity.MatchdayNumber }).IsUnique();

            score.HasMany(entity => entity.Players)
                .WithOne(player => player.Score)
                .HasForeignKey(player => player.LiveManagerScoreId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<LiveManagerPlayer>(player =>
        {
            player.Property(entity => entity.PlayerId).IsRequired().HasMaxLength(50);
            player.Property(entity => entity.PlayerName).IsRequired().HasMaxLength(200);
            player.Property(entity => entity.TeamId).IsRequired().HasMaxLength(50);
            player.Property(entity => entity.MatchId).HasMaxLength(50);

            player.HasIndex(entity => new { entity.LiveManagerScoreId, entity.PlayerId }).IsUnique();
        });

        builder.Entity<LineupPrediction>(l =>
        {
            l.Property(x => x.Source).IsRequired().HasMaxLength(50);
            l.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            // StartProbability ohne Konvertierung: als Zahl 1-5, wie die Api sie ausgibt.

            l.HasIndex(x => new { x.PlayerId, x.MatchdayNumber });
            // Neueste Prognose je Spieler (Kader, Markt, Spielerseite) und Aufräumen alter Zeilen.
            l.HasIndex(x => new { x.PlayerId, x.ScrapedAt });
        });

        builder.Entity<SellAlert>(a =>
        {
            a.Property(x => x.Signal).HasConversion<string>().HasMaxLength(30);
            a.Property(x => x.Reason).IsRequired().HasMaxLength(500);

            a.Property(x => x.UserId).IsRequired().HasMaxLength(50);
            a.HasIndex(x => new { x.UserId, x.PlayerId, x.Signal, x.CreatedAt });
            a.HasIndex(x => x.Acknowledged);
        });

        builder.Entity<MarketScanResult>(r =>
        {
            r.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            r.Property(x => x.SellerId).HasMaxLength(50);
            r.Property(x => x.SellerName).HasMaxLength(200);

            r.HasIndex(x => new { x.LeagueId, x.OverallScore });
        });

        builder.Entity<SquadPlayerScore>(r =>
        {
            r.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);

            r.Property(x => x.UserId).IsRequired().HasMaxLength(50);
            r.HasIndex(x => new { x.LeagueId, x.UserId, x.OverallScore });
        });

        builder.Entity<League>(l =>
        {
            l.Property(x => x.Id).HasMaxLength(50);
            l.Property(x => x.Name).IsRequired().HasMaxLength(200);
            l.Property(x => x.CompetitionId).IsRequired().HasMaxLength(50);

        });

        builder.Entity<LeagueTransfer>(t =>
        {
            t.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            t.Property(x => x.ManagerId).IsRequired().HasMaxLength(50);
            t.Property(x => x.ManagerName).IsRequired().HasMaxLength(200);
            t.Property(x => x.PlayerId).IsRequired().HasMaxLength(50);
            t.Property(x => x.PlayerName).IsRequired().HasMaxLength(200);
            t.Property(x => x.OtherManagerName).HasMaxLength(200);
            t.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);

            t.HasIndex(x => new { x.ManagerId, x.PlayerId, x.Type, x.OccurredAt }).IsUnique();
            t.HasIndex(x => x.LeagueId);
        });

        builder.Entity<LeagueManagerStat>(s =>
        {
            s.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            s.Property(x => x.ManagerId).IsRequired().HasMaxLength(50);
            s.Property(x => x.ManagerName).IsRequired().HasMaxLength(200);

            s.HasIndex(x => new { x.LeagueId, x.ManagerId }).IsUnique();
        });

        builder.Entity<SquadMembership>(m =>
        {
            m.Property(x => x.LeagueId).IsRequired().HasMaxLength(50);
            m.Property(x => x.ManagerId).IsRequired().HasMaxLength(50);
            m.Property(x => x.ManagerName).IsRequired().HasMaxLength(200);
            m.Property(x => x.PlayerId).IsRequired().HasMaxLength(50);

            m.HasIndex(x => new { x.LeagueId, x.ManagerId, x.PlayerId }).IsUnique();

            m.HasOne(x => x.Player)
                .WithMany()
                .HasForeignKey(x => x.PlayerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<JobStatus>(status =>
        {
            status.HasKey(entity => entity.JobName);
            status.Property(entity => entity.JobName).HasMaxLength(100);
            status.Property(entity => entity.Label).HasMaxLength(100);
            status.Property(entity => entity.Description).HasMaxLength(500);
            status.Property(entity => entity.Schedule).HasMaxLength(200);
            status.Property(entity => entity.LastOutcome).HasConversion<string>().HasMaxLength(10);
            status.Property(entity => entity.LastMessage).HasMaxLength(JobRun.MaxMessageLength);
            status.Property(entity => entity.LastProblem).HasMaxLength(JobRun.MaxMessageLength);
        });

        builder.Entity<JobRun>(run =>
        {
            run.Property(entity => entity.Id).ValueGeneratedNever();
            run.Property(entity => entity.JobName).HasMaxLength(100);
            run.Property(entity => entity.Outcome).HasConversion<string>().HasMaxLength(10);
            run.Property(entity => entity.Message).HasMaxLength(JobRun.MaxMessageLength);

            run.HasIndex(entity => new { entity.JobName, entity.LastStartedAt });
            run.HasIndex(entity => entity.LastStartedAt);
        });

        builder.Entity<ServiceHeartbeat>(heartbeat =>
        {
            heartbeat.HasKey(entity => entity.Service);
            heartbeat.Property(entity => entity.Service).HasMaxLength(20);
        });

        builder.Entity<KickbaseCallStat>(stat =>
        {
            stat.HasKey(entity => new { entity.Hour, entity.Source });
            stat.Property(entity => entity.Source).HasMaxLength(20);
            stat.Property(entity => entity.LastProblem).HasMaxLength(KickbaseCallStat.MaxProblemLength);
            stat.Ignore(entity => entity.LastProblemAt);
        });

        builder.Entity<ServerSample>(sample => sample.HasKey(entity => entity.Minute));
    }
}
