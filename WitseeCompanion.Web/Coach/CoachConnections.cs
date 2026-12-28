using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Coach;

public sealed class CoachConnections(CompanionDbContext database, IDataProtectionProvider protection,
    CoachEndpoints endpoints)
{
    internal Task<CoachConnection?> ReadAsync(string userId, CancellationToken cancellationToken) =>
        database.CoachConnections.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);

    internal Task<bool> UsesConnectedAsync(string userId, CancellationToken cancellationToken) =>
        database.CoachConnections.AnyAsync(item => item.UserId == userId && item.Connected, cancellationToken);

    internal async Task<bool> SaveAsync(string userId, Guid? version, CoachEndpoint endpoint, string model,
        string? credential, bool activate, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var currentEndpoint = await endpoints.FindAsync(userId, endpoint.Id, cancellationToken);
        if (currentEndpoint is null || currentEndpoint.BaseUri.AbsoluteUri != endpoint.BaseUri.AbsoluteUri ||
            currentEndpoint.Kind != endpoint.Kind ||
            currentEndpoint.RequiresCredential != endpoint.RequiresCredential ||
            !currentEndpoint.Models.Contains(model, StringComparer.Ordinal))
        {
            return false;
        }

        var saved = await FindForUpdateAsync(userId, cancellationToken);
        if (saved?.Version != version)
        {
            return false;
        }

        if (saved is null)
        {
            saved = new() { UserId = userId, EndpointId = endpoint.Id, Destination = endpoint.BaseUri.AbsoluteUri,
                ProviderKind = endpoint.Kind, Model = model };
            database.CoachConnections.Add(saved);
        }
        else if (!endpoint.Matches(saved))
        {
            saved.ProtectedCredential = null;
            saved.EndpointId = endpoint.Id;
            saved.Destination = endpoint.BaseUri.AbsoluteUri;
            saved.ProviderKind = endpoint.Kind;
        }

        if (credential is not null)
        {
            saved.ProtectedCredential = Protector(saved).Protect(credential);
        }

        if (currentEndpoint.RequiresCredential && saved.ProtectedCredential is null)
        {
            return false;
        }

        saved.Connected = saved.Connected || activate;
        saved.Model = model;
        saved.Version = Guid.NewGuid();
        if (!await SaveChangesAsync(cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    internal async Task<bool> SetMethodAsync(string userId, Guid? version, bool connected,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var saved = await FindForUpdateAsync(userId, cancellationToken);
        if (saved?.Version != version)
        {
            return false;
        }

        if (saved is null)
        {
            return !connected;
        }

        if (connected && (await endpoints.ResolveAsync(saved, cancellationToken) is not { } endpoint ||
            (endpoint.RequiresCredential && saved.ProtectedCredential is null)))
        {
            return false;
        }

        if (saved.Connected == connected)
        {
            return true;
        }

        saved.Connected = connected;
        saved.Version = Guid.NewGuid();
        if (!await SaveChangesAsync(cancellationToken))
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    internal async Task<bool> DisconnectAsync(string userId, Guid version, CancellationToken cancellationToken) =>
        await database.CoachConnections.Where(item => item.UserId == userId && item.Version == version)
            .ExecuteDeleteAsync(cancellationToken) == 1;

    internal string? ReadCredential(CoachConnection connection) => connection.ProtectedCredential is { } value
        ? Protector(connection).Unprotect(value)
        : null;

    private IDataProtector Protector(CoachConnection connection) =>
        protection.CreateProtector("WitseeCompanion.Web.CoachCredential.v1", connection.UserId,
            connection.EndpointId, connection.Destination, connection.ProviderKind);

    private ValueTask<CoachConnection?> FindForUpdateAsync(string userId, CancellationToken cancellationToken) =>
        database.CoachConnections.FindAsync([userId], cancellationToken);

    private async Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException ||
            exception.InnerException is SqliteException { SqliteExtendedErrorCode: 787 or 1555 })
        {
            return false;
        }
    }
}
