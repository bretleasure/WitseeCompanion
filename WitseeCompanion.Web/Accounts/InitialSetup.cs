using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Accounts;

public sealed class InitialSetup(
    CompanionDbContext database,
    UserManager<IdentityUser> users,
    RoleManager<IdentityRole> roles)
{
    public Task<bool> IsCompleteAsync(CancellationToken cancellationToken)
    {
        return database.SetupStates.AnyAsync(state => state.Id == SetupState.SingletonId, cancellationToken);
    }

    public async Task<IdentityResult> CreateAdministratorAsync(
        string userName, string password, CancellationToken cancellationToken)
    {
        // SQLite starts a write transaction here, so a concurrent setup waits before checking the marker.
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

        if (await IsCompleteAsync(cancellationToken))
        {
            return IdentityResult.Success;
        }

        database.SetupStates.Add(new SetupState());
        await database.SaveChangesAsync(cancellationToken);

        if (!await roles.RoleExistsAsync(AccountAccess.Administrator))
        {
            var roleResult = await roles.CreateAsync(new IdentityRole(AccountAccess.Administrator));
            if (!roleResult.Succeeded)
            {
                return roleResult;
            }
        }

        var user = new IdentityUser(userName);
        var userResult = await users.CreateAsync(user, password);
        if (!userResult.Succeeded)
        {
            return userResult;
        }

        var membershipResult = await users.AddToRoleAsync(user, AccountAccess.Administrator);
        if (!membershipResult.Succeeded)
        {
            return membershipResult;
        }

        await transaction.CommitAsync(cancellationToken);
        return IdentityResult.Success;
    }
}
