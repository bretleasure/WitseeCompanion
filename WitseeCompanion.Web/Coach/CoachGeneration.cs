using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Coach;

internal sealed record CoachGenerationResult(CoachReview? Review = null, string? Error = null,
    TimeSpan ProviderDuration = default);

public sealed class CoachGeneration(CoachPreferences preferences, CoachConnections connections, CoachEndpoints endpoints,
    CoachPreparation preparation, SessionCoachText text, CoachProviderClient provider, CoachSendGate sendGate)
{
    internal async Task<CoachGenerationResult> GenerateAsync(string userId, string sourceId, long sessionId, Guid? connectionVersion,
        Guid? reviewVersion, CancellationToken cancellationToken)
    {
        if (!sendGate.TryEnter(userId, sourceId, sessionId))
        {
            return new(Error: "An AI Coach analysis for this session is already in progress.");
        }

        try
        {
            var options = await preferences.ReadAsync(userId, cancellationToken);
            if (!options.Enabled)
            {
                return new(Error: "Enable AI Coach in Settings before requesting analysis.");
            }

            var connection = await connections.ReadAsync(userId, cancellationToken);
            if (connection is not { Connected: true } || connection.Version != connectionVersion ||
                await endpoints.ResolveAsync(connection, cancellationToken) is not { } endpoint)
            {
                return new(Error: "The AI connection is unavailable or has changed. Check AI Connections before trying again.");
            }

            var saved = await text.ReadReviewAsync(userId, sourceId, sessionId, cancellationToken);
            if (saved?.Version != reviewVersion)
            {
                return new(Error: "The saved feedback changed. Check it before requesting another analysis.");
            }

            var prepared = await preparation.PrepareAsync(userId, sourceId, sessionId, options, cancellationToken);
            if (prepared?.Message is not { } message)
            {
                return new(Error: "This session has no saved throws available for analysis.");
            }

            var providerStarted = Stopwatch.GetTimestamp();
            var result = await provider.ReviewAsync(connection, message, options, cancellationToken);
            var providerDuration = Stopwatch.GetElapsedTime(providerStarted);
            if (result.Error is { } error)
            {
                return new(Error: error, ProviderDuration: providerDuration);
            }

            var revision = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(message)));
            if (await endpoints.ResolveAsync(connection, cancellationToken) is not null &&
                await text.SaveConnectedReviewAsync(userId, sourceId, sessionId, result.Markdown!, reviewVersion,
                    connection.Version, new(endpoint.Label, connection.Model, revision), cancellationToken) is { } review)
            {
                return new(Review: review, ProviderDuration: providerDuration);
            }

            return new(Error: "The session, connection or feedback changed during analysis. The response was not saved.",
                ProviderDuration: providerDuration);
        }
        finally
        {
            sendGate.Leave(userId, sourceId, sessionId);
        }
    }
}
