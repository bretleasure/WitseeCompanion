using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace WitseeCompanion.Web.Data;

public sealed class CompanionDbContext(DbContextOptions<CompanionDbContext> options) : IdentityDbContext(options)
{
    public DbSet<SetupState> SetupStates => Set<SetupState>();
    public DbSet<BallPhoto> BallPhotos => Set<BallPhoto>();
    public DbSet<BaselineExclusion> BaselineExclusions => Set<BaselineExclusion>();
    public DbSet<MeasurementPreference> MeasurementPreferences => Set<MeasurementPreference>();
    public DbSet<ThrowColumnPreference> ThrowColumnPreferences => Set<ThrowColumnPreference>();
    public DbSet<WitseeCredential> WitseeCredentials => Set<WitseeCredential>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<BallPhoto>(photo =>
        {
            photo.HasKey(item => new { item.UserId, item.IsUserBall, item.BallId });
            photo.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.UserId);
        });

        builder.Entity<BaselineExclusion>(exclusion =>
        {
            exclusion.HasKey(item => new { item.UserId, item.SessionId });
            exclusion.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.UserId);
        });

        builder.Entity<MeasurementPreference>(preference =>
        {
            preference.HasKey(item => item.UserId);
            preference.HasOne<IdentityUser>().WithOne().HasForeignKey<MeasurementPreference>(item => item.UserId);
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
        });
    }
}
