using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace WitseeCompanion.Web.Data;

public sealed class CompanionDbContext(DbContextOptions<CompanionDbContext> options) : IdentityDbContext(options)
{
    public DbSet<SetupState> SetupStates => Set<SetupState>();
}
