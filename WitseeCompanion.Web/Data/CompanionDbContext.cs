using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace WitseeCompanion.Web.Data;

public sealed class CompanionDbContext(DbContextOptions<CompanionDbContext> options) : IdentityDbContext(options)
{
    public DbSet<SetupState> SetupStates => Set<SetupState>();
    public DbSet<BallPhoto> BallPhotos => Set<BallPhoto>();
    public DbSet<WitseeCredential> WitseeCredentials => Set<WitseeCredential>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<BallPhoto>(photo =>
        {
            photo.HasKey(item => new { item.UserId, item.IsUserBall, item.BallId });
            photo.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.UserId);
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
