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
            INSERT INTO "CoachPreferences" ("UserId", "PreferredChat", "PreviousSessionCount", "IncludeBaseline",
                "CompareBalls", "IncludeCurrentNotes", "IncludePreviousNotes", "IncludePreviousFeedback",
                "PreviousReviewCount", "Enabled", "IncludeProfile", "SummariesOnly")
            VALUES ({userId}, {defaults.PreferredChat}, {defaults.PreviousSessionCount}, {defaults.IncludeBaseline},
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
        return row is null ? new CoachOptions() : new CoachOptions
        {
            Enabled = row.Enabled,
            IncludeProfile = row.IncludeProfile,
            SummariesOnly = row.SummariesOnly,
            PreferredChat = row.PreferredChat,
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
    }

    public Task SaveAsync(string userId, CoachOptions input, CancellationToken cancellationToken) =>
        database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "CoachPreferences" ("UserId", "PreferredChat", "PreviousSessionCount", "IncludeBaseline", "CompareBalls",
                "Handedness", "DeliveryStyle", "Experience", "Goals", "IncludeCurrentNotes", "IncludePreviousNotes",
                "IncludePreviousFeedback", "PreviousReviewCount", "CustomPrompt", "IncludeProfile", "SummariesOnly")
            VALUES ({userId}, {input.PreferredChat}, {input.PreviousSessionCount}, {input.IncludeBaseline}, {input.CompareBalls},
                {input.Handedness}, {input.DeliveryStyle}, {input.Experience}, {input.Goals},
                {input.IncludeCurrentNotes}, {input.IncludePreviousNotes}, {input.IncludePreviousFeedback},
                {input.PreviousReviewCount}, {CoachPrompt.NormalizeOverride(input.CustomPrompt)},
                {input.IncludeProfile}, {input.SummariesOnly})
            ON CONFLICT ("UserId") DO UPDATE SET
                "PreferredChat" = excluded."PreferredChat", "PreviousSessionCount" = excluded."PreviousSessionCount",
                "IncludeBaseline" = excluded."IncludeBaseline", "CompareBalls" = excluded."CompareBalls",
                "Handedness" = excluded."Handedness", "DeliveryStyle" = excluded."DeliveryStyle",
                "Experience" = excluded."Experience", "Goals" = excluded."Goals",
                "IncludeCurrentNotes" = excluded."IncludeCurrentNotes", "IncludePreviousNotes" = excluded."IncludePreviousNotes",
                "IncludePreviousFeedback" = excluded."IncludePreviousFeedback", "PreviousReviewCount" = excluded."PreviousReviewCount",
                "CustomPrompt" = excluded."CustomPrompt",
                "IncludeProfile" = excluded."IncludeProfile", "SummariesOnly" = excluded."SummariesOnly";
            """, cancellationToken);
}
