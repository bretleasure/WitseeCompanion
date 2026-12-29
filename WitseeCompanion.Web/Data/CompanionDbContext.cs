using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace WitseeCompanion.Web.Data;

public sealed class CompanionDbContext(DbContextOptions<CompanionDbContext> options) : IdentityDbContext(options)
{
    public DbSet<ArchiveSource> ArchiveSources => Set<ArchiveSource>();
    public DbSet<ArchiveSyncSettings> ArchiveSyncSettings => Set<ArchiveSyncSettings>();
    public DbSet<ArchivedSession> ArchivedSessions => Set<ArchivedSession>();
    public DbSet<ArchivedThrow> ArchivedThrows => Set<ArchivedThrow>();
    public DbSet<ArchivedDeletion> ArchivedDeletions => Set<ArchivedDeletion>();
    public DbSet<OidcSettings> OidcSettings => Set<OidcSettings>();
    public DbSet<SetupState> SetupStates => Set<SetupState>();
    public DbSet<BallPhoto> BallPhotos => Set<BallPhoto>();
    public DbSet<BallColorPreference> BallColorPreferences => Set<BallColorPreference>();
    public DbSet<BaselineExclusion> BaselineExclusions => Set<BaselineExclusion>();
    public DbSet<MeasurementPreference> MeasurementPreferences => Set<MeasurementPreference>();
    public DbSet<CoachPreference> CoachPreferences => Set<CoachPreference>();
    public DbSet<CoachConnection> CoachConnections => Set<CoachConnection>();
    public DbSet<CoachProviderDefinition> CoachProviderDefinitions => Set<CoachProviderDefinition>();
    public DbSet<SessionNote> SessionNotes => Set<SessionNote>();
    public DbSet<CoachReview> CoachReviews => Set<CoachReview>();
    public DbSet<ThrowColumnPreference> ThrowColumnPreferences => Set<ThrowColumnPreference>();
    public DbSet<WitseeCredential> WitseeCredentials => Set<WitseeCredential>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<OidcSettings>().Property(item => item.Id).ValueGeneratedNever();
        builder.Entity<ArchiveSyncSettings>().Property(item => item.Id).ValueGeneratedNever();

        builder.Entity<ArchiveSource>(source =>
        {
            source.HasKey(item => new { item.UserId, item.Id });
            source.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.UserId);
        });

        builder.Entity<ArchivedSession>(session =>
        {
            session.HasKey(item => new { item.UserId, item.SourceId, item.SessionId });
            session.HasOne<ArchiveSource>().WithMany().HasForeignKey(item => new { item.UserId, item.SourceId });
        });

        builder.Entity<ArchivedThrow>(item =>
        {
            item.HasKey(record => new { record.UserId, record.SourceId, record.SessionId, record.ThrowId });
            item.HasOne<ArchivedSession>().WithMany(session => session.Throws)
                .HasForeignKey(record => new { record.UserId, record.SourceId, record.SessionId });
        });

        builder.Entity<ArchivedDeletion>(deletion =>
        {
            deletion.HasKey(item => new { item.UserId, item.SourceId, item.SessionId, item.ThrowId });
            deletion.HasOne<ArchiveSource>().WithMany().HasForeignKey(item => new { item.UserId, item.SourceId });
        });

        builder.Entity<BallPhoto>(photo =>
        {
            photo.HasKey(item => new { item.UserId, item.SourceId, item.IsUserBall, item.BallId });
            photo.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.UserId);
        });

        builder.Entity<BallColorPreference>(color =>
        {
            color.HasKey(item => new { item.UserId, item.SourceId, item.IsUserBall, item.BallId });
            color.HasOne<ArchiveSource>().WithMany().HasForeignKey(item => new { item.UserId, item.SourceId });
        });

        builder.Entity<BaselineExclusion>(exclusion =>
        {
            exclusion.HasKey(item => new { item.UserId, item.SourceId, item.SessionId });
            exclusion.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.UserId);
        });

        builder.Entity<MeasurementPreference>(preference =>
        {
            preference.HasKey(item => item.UserId);
            preference.HasOne<IdentityUser>().WithOne().HasForeignKey<MeasurementPreference>(item => item.UserId);
        });

        builder.Entity<CoachPreference>(preference =>
        {
            preference.HasKey(item => item.UserId);
            preference.HasOne<IdentityUser>().WithOne().HasForeignKey<CoachPreference>(item => item.UserId);
        });

        builder.Entity<CoachConnection>(connection =>
        {
            connection.HasKey(item => item.UserId);
            connection.HasOne<IdentityUser>().WithOne().HasForeignKey<CoachConnection>(item => item.UserId);
            connection.Property(item => item.Version).IsConcurrencyToken();
        });

        builder.Entity<CoachProviderDefinition>(provider =>
        {
            provider.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
            provider.Property(item => item.Version).IsConcurrencyToken();
        });

        builder.Entity<SessionNote>(note =>
        {
            note.HasKey(item => new { item.UserId, item.SourceId, item.SessionId });
            note.HasOne<ArchivedSession>().WithOne()
                .HasForeignKey<SessionNote>(item => new { item.UserId, item.SourceId, item.SessionId });
            note.Property(item => item.Version).IsConcurrencyToken();
        });

        builder.Entity<CoachReview>(review =>
        {
            review.HasIndex(item => new { item.UserId, item.SourceId, item.SessionId }).IsUnique();
            review.HasOne<ArchivedSession>().WithOne()
                .HasForeignKey<CoachReview>(item => new { item.UserId, item.SourceId, item.SessionId });
            review.Property(item => item.Version).IsConcurrencyToken();
        });

        builder.Entity<ThrowColumnPreference>(preference =>
        {
            preference.HasKey(item => item.UserId);
            preference.HasOne<IdentityUser>().WithOne().HasForeignKey<ThrowColumnPreference>(item => item.UserId);
        });

        builder.Entity<WitseeCredential>(credential =>
        {
            credential.HasKey(item => item.UserId);
            credential.HasOne<IdentityUser>().WithOne()
                .HasForeignKey<WitseeCredential>(item => item.UserId);
            credential.Property(item => item.ProtectedToken).IsConcurrencyToken();
            credential.Property(item => item.ArchiveSourceId).IsConcurrencyToken();
            credential.HasOne<ArchiveSource>().WithMany()
                .HasForeignKey(item => new { item.UserId, item.ArchiveSourceId }).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
