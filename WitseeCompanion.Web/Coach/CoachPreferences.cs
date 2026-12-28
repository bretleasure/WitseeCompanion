using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Coach;

public sealed class CoachPreferences(CompanionDbContext database)
{
    internal Task<bool> IsEnabledAsync(string userId, CancellationToken cancellationToken) =>
        database.CoachPreferences.AnyAsync(item => item.UserId == userId && item.Enabled, cancellationToken);

    internal Task SetEnabledAsync(string userId, bool enabled, CancellationToken cancellationToken)
    {
        var defaults = new CoachOptions();
        return database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "CoachPreferences" ("UserId", "PreviousSessionCount", "IncludeBaseline",
                "CompareBalls", "IncludeCurrentNotes", "IncludePreviousNotes", "IncludePreviousFeedback",
                "PreviousReviewCount", "Enabled", "IncludeProfile", "SummariesOnly")
            VALUES ({userId}, {defaults.PreviousSessionCount}, {defaults.IncludeBaseline},
                {defaults.CompareBalls}, {defaults.IncludeCurrentNotes}, {defaults.IncludePreviousNotes},
                {defaults.IncludePreviousFeedback}, {defaults.PreviousReviewCount}, {enabled},
                {defaults.IncludeProfile}, {defaults.SummariesOnly})
            ON CONFLICT ("UserId") DO UPDATE SET "Enabled" = excluded."Enabled";
            """, cancellationToken);
    }

    public async Task<CoachOptions> ReadAsync(string userId, CancellationToken cancellationToken)
    {
        var row = await database.CoachPreferences.AsNoTracking().SingleOrDefaultAsync(
            item => item.UserId == userId, cancellationToken);
        return row is null ? new CoachOptions() : FromRow(row);
    }

    internal async Task<bool> CanSendAsync(CoachConnection connection, CoachOptions preparedWith,
        CancellationToken cancellationToken)
    {
        // Read consent and connection status in one statement after potentially lengthy archive preparation.
        var row = await database.CoachPreferences.AsNoTracking().SingleOrDefaultAsync(
            item => item.UserId == connection.UserId && item.Enabled &&
                database.CoachConnections.Any(saved => saved.UserId == item.UserId && saved.Connected &&
                    saved.Version == connection.Version), cancellationToken);
        return row is not null && FromRow(row) == preparedWith;
    }

    private static CoachOptions FromRow(CoachPreference row) => new()
    {
        Enabled = row.Enabled,
        IncludeProfile = row.IncludeProfile,
        SummariesOnly = row.SummariesOnly,
        PreviousSessionCount = row.PreviousSessionCount,
        IncludeBaseline = row.IncludeBaseline,
        CompareBalls = row.CompareBalls,
        Handedness = row.Handedness,
        DeliveryStyle = row.DeliveryStyle,
        Experience = row.Experience,
        Goals = row.Goals,
        IncludeCurrentNotes = row.IncludeCurrentNotes,
        IncludePreviousNotes = row.IncludePreviousNotes,
        IncludePreviousFeedback = row.IncludePreviousFeedback,
        PreviousReviewCount = row.PreviousReviewCount,
        CustomPrompt = row.CustomPrompt ?? CoachPrompt.Default
    };

    public Task SaveAsync(string userId, CoachOptions input, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "CoachPreferences" ("UserId", "PreviousSessionCount", "IncludeBaseline", "CompareBalls",
                "Handedness", "DeliveryStyle", "Experience", "Goals", "IncludeCurrentNotes", "IncludePreviousNotes",
                "IncludePreviousFeedback", "PreviousReviewCount", "CustomPrompt", "Enabled", "IncludeProfile", "SummariesOnly")
            VALUES ({userId}, {input.PreviousSessionCount}, {input.IncludeBaseline}, {input.CompareBalls},
                {input.Handedness}, {input.DeliveryStyle}, {input.Experience}, {input.Goals},
                {input.IncludeCurrentNotes}, {input.IncludePreviousNotes}, {input.IncludePreviousFeedback},
                {input.PreviousReviewCount}, {CoachPrompt.NormalizeOverride(input.CustomPrompt)},
                {false}, {input.IncludeProfile}, {input.SummariesOnly})
            ON CONFLICT ("UserId") DO UPDATE SET
                "PreviousSessionCount" = excluded."PreviousSessionCount",
                "IncludeBaseline" = excluded."IncludeBaseline", "CompareBalls" = excluded."CompareBalls",
                "Handedness" = excluded."Handedness", "DeliveryStyle" = excluded."DeliveryStyle",
                "Experience" = excluded."Experience", "Goals" = excluded."Goals",
                "IncludeCurrentNotes" = excluded."IncludeCurrentNotes", "IncludePreviousNotes" = excluded."IncludePreviousNotes",
                "IncludePreviousFeedback" = excluded."IncludePreviousFeedback", "PreviousReviewCount" = excluded."PreviousReviewCount",
                "CustomPrompt" = excluded."CustomPrompt",
                "IncludeProfile" = excluded."IncludeProfile", "SummariesOnly" = excluded."SummariesOnly";
            """, cancellationToken);
}
