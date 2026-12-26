using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Refit;
using WitseeCompanion.Api;
using WitseeCompanion.Web.Archive;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Accounts;

public enum WitseeCredentialResult
{
    Success,
    Missing,
    Unreadable,
    Rejected,
    Unavailable,
    Changed,
    StorageUnavailable
}

internal sealed class WitseeTokenSnapshot(string token, string version)
{
    public string Token { get; } = token;
    public string Version { get; } = version;
}

public sealed class WitseeCredentialService(
    CompanionDbContext database,
    IDataProtectionProvider protection,
    WitseeCompanionService companionService,
    ArchiveSyncSchedule schedule)
{
    private const string ProtectionPurpose = "WitseeCompanion.Web.WitseeToken.v1";
    private const int SqlitePrimaryKeyConstraint = 1555;

    public Task<bool> HasTokenAsync(string userId, CancellationToken cancellationToken)
    {
        return database.WitseeCredentials.AnyAsync(credential => credential.UserId == userId, cancellationToken);
    }

    public async Task<string?> GetTokenAsync(string userId, CancellationToken cancellationToken) =>
        (await ReadTokenAsync(userId, cancellationToken))?.Token;

    internal async Task<WitseeTokenSnapshot?> ReadTokenAsync(string userId, CancellationToken cancellationToken)
    {
        var saved = await database.WitseeCredentials
            .Where(credential => credential.UserId == userId)
            .Select(credential => credential.ProtectedToken)
            .SingleOrDefaultAsync(cancellationToken);

        return saved is null ? null : new WitseeTokenSnapshot(GetProtector(userId).Unprotect(saved), saved);
    }

    public async Task<WitseeCredentialResult> VerifySavedAsync(string userId, CancellationToken cancellationToken)
    {
        string? token;
        try
        {
            token = await GetTokenAsync(userId, cancellationToken);
        }
        catch (CryptographicException)
        {
            return WitseeCredentialResult.Unreadable;
        }

        return token is null ? WitseeCredentialResult.Missing : await ValidateAsync(token, cancellationToken);
    }

    public async Task<WitseeCredentialResult> SaveAsync(
        string userId, string token, bool startNewArchive, CancellationToken cancellationToken)
    {
        var existing = await database.WitseeCredentials.FindAsync([userId], cancellationToken);
        var validation = await ValidateAsync(token, cancellationToken);
        if (validation != WitseeCredentialResult.Success)
        {
            return validation;
        }

        try
        {
            var protectedToken = GetProtector(userId).Protect(token);
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var syncAutomatically = await schedule.ReadIntervalMinutesAsync(cancellationToken) > 0;
            var updatedAtUtc = DateTime.UtcNow;

            if (existing is null)
            {
                database.WitseeCredentials.Add(new WitseeCredential
                {
                    UserId = userId,
                    ProtectedToken = protectedToken,
                    ArchiveSourceId = startNewArchive ? null : await database.ArchiveSources
                        .Where(source => source.UserId == userId)
                        .OrderByDescending(source => source.LastImportAtUtc)
                        .ThenBy(source => source.Id)
                        .Select(source => source.Id)
                        .FirstOrDefaultAsync(cancellationToken),
                    SyncRequestedAtUtc = syncAutomatically ? updatedAtUtc : null,
                    UpdatedAtUtc = updatedAtUtc
                });
            }
            else
            {
                if (!MatchesSavedToken(existing, token))
                {
                    if (startNewArchive)
                    {
                        existing.ArchiveSourceId = null;
                    }

                    existing.SyncRequestedAtUtc = syncAutomatically ? updatedAtUtc : null;
                    existing.RecheckRequested = false;
                    existing.LastSyncAttemptAtUtc = null;
                    existing.LastSyncResult = null;
                    var entry = database.Entry(existing);
                    entry.Property(item => item.SyncRequestedAtUtc).IsModified = true;
                    entry.Property(item => item.RecheckRequested).IsModified = true;
                    entry.Property(item => item.LastSyncAttemptAtUtc).IsModified = true;
                    entry.Property(item => item.LastSyncResult).IsModified = true;
                }

                existing.ProtectedToken = protectedToken;
                existing.UpdatedAtUtc = updatedAtUtc;
            }

            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return WitseeCredentialResult.Success;
        }
        catch (DbUpdateConcurrencyException)
        {
            return WitseeCredentialResult.Changed;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException
            { SqliteExtendedErrorCode: SqlitePrimaryKeyConstraint })
        {
            return WitseeCredentialResult.Changed;
        }
        catch (Exception ex) when (ex is DbUpdateException or CryptographicException or SqliteException)
        {
            return WitseeCredentialResult.StorageUnavailable;
        }
    }

    public Task RemoveAsync(string userId, CancellationToken cancellationToken)
    {
        return database.WitseeCredentials
            .Where(credential => credential.UserId == userId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private async Task<WitseeCredentialResult> ValidateAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            await companionService.GetSessionSummaries(token, cancellationToken);
            return WitseeCredentialResult.Success;
        }
        catch (ApiException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return WitseeCredentialResult.Rejected;
        }
        catch (Exception ex) when (ex is ApiExceptionBase or InvalidDataException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return WitseeCredentialResult.Unavailable;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return WitseeCredentialResult.Unavailable;
        }
    }

    private bool MatchesSavedToken(WitseeCredential existing, string candidate)
    {
        try
        {
            return string.Equals(GetProtector(existing.UserId).Unprotect(existing.ProtectedToken), candidate, StringComparison.Ordinal);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private IDataProtector GetProtector(string userId)
    {
        return protection.CreateProtector(ProtectionPurpose, userId);
    }
}
