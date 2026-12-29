using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Coach;

public sealed class CoachProviderCatalog(CompanionDbContext database)
{
    internal async Task<IReadOnlyList<CoachProviderDefinition>> ReadAsync(string? owner, CancellationToken cancellationToken) =>
        await Owned(owner).AsNoTracking().OrderBy(item => item.Label).ThenBy(item => item.Id).ToListAsync(cancellationToken);

    internal async Task<bool> SaveAsync(string? owner, Guid? id, Guid? version, CoachEndpoint endpoint,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var baseUrl = endpoint.BaseUri.AbsoluteUri;
        var definition = id is { } existingId
            ? await Owned(owner).SingleOrDefaultAsync(item => item.Id == existingId, cancellationToken)
            : null;
        if (id.HasValue && (definition is null || definition.Version != version))
        {
            return false;
        }

        if (definition is null)
        {
            definition = new()
            {
                UserId = owner, Label = endpoint.Label, Kind = endpoint.Kind, BaseUrl = baseUrl,
                Models = string.Join('\n', endpoint.Models), AllowAnonymous = !endpoint.RequiresCredential
            };
            database.CoachProviderDefinitions.Add(definition);
        }
        else
        {
            var connections = ConnectionsFor(definition);
            if (definition.BaseUrl != baseUrl || definition.Kind != endpoint.Kind)
            {
                await connections.ExecuteDeleteAsync(cancellationToken);
            }
            else
            {
                await connections.Where(item => !endpoint.Models.Contains(item.Model) ||
                    (endpoint.RequiresCredential && item.ProtectedCredential == null))
                    .ExecuteUpdateAsync(update => update.SetProperty(item => item.Connected, false)
                        .SetProperty(item => item.Version, Guid.NewGuid()), cancellationToken);
            }

            definition.Label = endpoint.Label;
            definition.Kind = endpoint.Kind;
            definition.BaseUrl = baseUrl;
            definition.Models = string.Join('\n', endpoint.Models);
            definition.AllowAnonymous = !endpoint.RequiresCredential;
            definition.Version = Guid.NewGuid();
        }

        try
        {
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException ||
            exception.InnerException is SqliteException { SqliteExtendedErrorCode: 787 })
        {
            return false;
        }
    }

    internal async Task<bool> DeleteAsync(string? owner, Guid id, Guid version, CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var definition = await Owned(owner).AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == id && item.Version == version, cancellationToken);
        if (definition is null)
        {
            return false;
        }

        await ConnectionsFor(definition).ExecuteDeleteAsync(cancellationToken);
        var removed = await Owned(owner).Where(item => item.Id == id && item.Version == version)
            .ExecuteDeleteAsync(cancellationToken);
        if (removed != 1)
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private IQueryable<CoachProviderDefinition> Owned(string? owner) =>
        database.CoachProviderDefinitions.Where(item => item.UserId == owner);

    private IQueryable<CoachConnection> ConnectionsFor(CoachProviderDefinition definition)
    {
        var endpointId = CoachEndpoints.SavedId(definition.Id);
        return database.CoachConnections.Where(item => item.EndpointId == endpointId &&
            (definition.UserId == null || definition.UserId == item.UserId));
    }
}
