using System.Text.Json;
using System.Text.Json.Serialization;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Archive;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Coach;

public sealed record PreviewContext(string Label, DateTimeOffset? SessionDate, string Text);

public sealed record PreparedCoachReview(
    SessionSummary Session, bool Partial, string? Prompt, string? Json, string? Message, bool HasMetrics,
    int RecentSessionsIncluded, bool RecentPartial,
    int BaselineSessionsIncluded, bool BaselinePartial, bool BaselineHasComparison,
    bool IncludesProfile, bool IncludesCurrentNotes, int PreviousNotesIncluded, int PreviousReviewsIncluded,
    IReadOnlyDictionary<string, string?> BallNames, IReadOnlyList<PreviewContext> Context);

public sealed class CoachPreparation(SessionBrowser sessions, ArchiveStore archive,
    BaselinePreferences baseline, MeasurementPreferences measurements, SessionCoachText text)
{
    internal const int SchemaVersion = 1;

    private static readonly IReadOnlyList<ThrowColumn> Columns =
        ThrowColumns.Select(["release-speed", "release-rpm", "axis-rotation", "axis-tilt", "approach-time"]);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<PreparedCoachReview?> PrepareAsync(string userId, string sourceId, long sessionId,
        CoachOptions options, CancellationToken cancellationToken)
    {
        var overview = await sessions.FindAsync(userId, sourceId, sessionId, cancellationToken);
        if (overview is null)
        {
            return null;
        }

        if (overview.Throws.Count == 0)
        {
            return new(overview.Summary, overview.Partial, null, null, null, false, 0, false,
                0, false, false, false, false, 0, 0, new Dictionary<string, string?>(), []);
        }

        var units = await measurements.ReadAsync(userId, cancellationToken);
        var metrics = Columns.Select(column => new Measurement(column, column.GetDisplayUnit(units))).ToArray();
        var includeEarlier = options.PreviousSessionCount > 0 || options.IncludeBaseline ||
            (options.IncludePreviousFeedback && options.PreviousReviewCount > 0);
        var earlier = includeEarlier
            ? await ReadEarlierAsync(userId, sourceId, overview.Summary.Date, cancellationToken)
            : [];
        var recent = earlier.Take(options.PreviousSessionCount).Reverse().ToArray();
        ArchivedSessionSummary[] baselineSessions = [];
        if (options.IncludeBaseline && earlier.Length > 0)
        {
            var excluded = await baseline.ReadExcludedAsync(userId, cancellationToken);
            baselineSessions = earlier.Where(item => !excluded.Contains(new(sourceId, item.Session.Id))).ToArray();
        }

        var historyIds = recent.Concat(baselineSessions).Select(item => item.Session.Id).Distinct().ToArray();
        var historyMeans = await ReadHistoryAsync(userId, sourceId, historyIds, metrics, cancellationToken);
        var notes = await ReadNotesAsync(userId, sourceId, sessionId, recent, options, cancellationToken);
        var feedback = await ReadFeedbackAsync(userId, sourceId, earlier, options, cancellationToken);

        var currentReadings = metrics.ToDictionary(metric => metric.Key, metric => Read(overview.Throws, metric));
        var available = metrics.Where(metric => currentReadings[metric.Key].Any(value => value.HasValue) ||
            historyMeans.Values.Any(session => session[metric.Key].N > 0)).ToArray();
        var currentMeans = available.ToDictionary(metric => metric.Key, metric => CoachStatistics.Mean(currentReadings[metric.Key]));
        var definitions = available.ToDictionary(metric => metric.Key,
            metric => new MetricDefinition(metric.Column.Label, metric.Key == "release-rpm" ? "rpm" : metric.Unit.Symbol ?? ""));
        var ballNames = new Dictionary<string, string?>();
        var ballLabels = options.CompareBalls ? ReadBalls(overview, ballNames) : null;
        var count = overview.Throws.Count;
        var third = count / 3;
        var current = new CurrentSession(overview.Summary.Date, overview.Partial, count,
            options.SummariesOnly ? null : ExportThrows(overview, available, currentReadings, ballLabels),
            Describe(available, currentReadings),
            third == 0 ? null : Segment(available, currentReadings, 0..third),
            third == 0 ? null : Segment(available, currentReadings, ^third..),
            ExportBalls(available, currentReadings, ballLabels, ballNames), notes.GetValueOrDefault(sessionId));

        var history = recent.Select(item => new HistorySession(Date(item)!.Value, item.Partial, item.ThrowCount,
            available.ToDictionary(metric => metric.Key, metric => RoundedMean(historyMeans[item.Session.Id][metric.Key])),
            notes.GetValueOrDefault(item.Session.Id))).ToArray();
        var recentStats = Compare(recent, available, historyMeans, currentMeans);
        var baselineStats = Compare(baselineSessions, available, historyMeans, currentMeans);
        var baselinePartial = baselineSessions.Any(item => item.Partial);
        var profile = options.IncludeProfile ? ExportBowlerProfile(options) : null;

        var export = new CoachExport(SchemaVersion, definitions, new(options.PreviousSessionCount, recent.Length, options.SummariesOnly),
            current, profile, history.Length == 0 ? null : history, recentStats.Count == 0 ? null : recentStats,
            baselineSessions.Length == 0 ? null : new(baselineSessions.Length, baselinePartial, baselineStats),
            feedback.Length == 0 ? null : feedback);
        var json = JsonSerializer.Serialize(export, JsonOptions);
        var prompt = CoachPrompt.Effective(options.CustomPrompt);
        var context = new List<PreviewContext>();
        if (current.Notes is { } currentNotes)
        {
            context.Add(new("Current session notes", current.Date, currentNotes));
        }

        context.AddRange(history.Where(item => item.Notes is not null)
            .Select(item => new PreviewContext("Previous session notes", item.Date, item.Notes!)));
        context.AddRange(feedback.Select(item => new PreviewContext("Previous coaching feedback", item.SessionDate, item.Markdown)));

        return new(overview.Summary, overview.Partial, prompt, json, prompt + "\n\n```json\n" + json + "\n```",
            currentMeans.Values.Any(mean => mean.N > 0), recent.Length, recent.Any(item => item.Partial),
            baselineSessions.Length, baselinePartial, baselineStats.Values.Any(item => item.Delta.HasValue),
            profile is not null, current.Notes is not null, history.Count(item => item.Notes is not null), feedback.Length,
            ballNames, context);
    }

    private async Task<ArchivedSessionSummary[]> ReadEarlierAsync(
        string userId, string sourceId, DateTimeOffset? cutoff, CancellationToken cancellationToken)
    {
        if (cutoff is null)
        {
            return [];
        }

        var sourceSessions = await archive.ListSessionsAsync(userId, sourceId, cancellationToken);
        return sourceSessions.Where(item => Date(item) < cutoff).OrderByDescending(Date)
            .ThenByDescending(item => item.Session.Id).ToArray();
    }

    private async Task<Dictionary<long, Dictionary<string, MetricMean>>> ReadHistoryAsync(string userId,
        string sourceId, long[] ids, Measurement[] metrics, CancellationToken cancellationToken)
    {
        var statistics = new Dictionary<long, Dictionary<string, MetricMean>>();
        foreach (var batch in ids.Chunk(100))
        {
            var readings = await archive.ReadSessionMeasurementsAsync(userId, sourceId, batch, cancellationToken);
            foreach (var id in batch)
            {
                statistics.Add(id, metrics.ToDictionary(metric => metric.Key,
                    metric => CoachStatistics.Mean(Read(readings[id], metric))));
            }
        }

        return statistics;
    }

    private async Task<Dictionary<long, string>> ReadNotesAsync(string userId, string sourceId, long sessionId,
        ArchivedSessionSummary[] recent, CoachOptions options, CancellationToken cancellationToken)
    {
        var ids = options.IncludePreviousNotes ? recent.Select(item => item.Session.Id).ToList() : [];
        if (options.IncludeCurrentNotes)
        {
            ids.Add(sessionId);
        }

        return ids.Count == 0 ? [] : await text.ReadNotesAsync(userId, sourceId, ids.ToArray(), cancellationToken);
    }

    private async Task<DatedFeedback[]> ReadFeedbackAsync(string userId, string sourceId,
        ArchivedSessionSummary[] earlier, CoachOptions options, CancellationToken cancellationToken)
    {
        if (!options.IncludePreviousFeedback || options.PreviousReviewCount == 0 || earlier.Length == 0)
        {
            return [];
        }

        var reviewed = await text.ReadReviewedIdsAsync(userId, sourceId, cancellationToken);
        var selected = earlier.Where(item => reviewed.Contains(item.Session.Id)).Take(options.PreviousReviewCount)
            .Reverse().ToArray();
        if (selected.Length == 0)
        {
            return [];
        }

        var feedback = await text.ReadFeedbackAsync(userId, sourceId, selected.Select(item => item.Session.Id).ToArray(),
            cancellationToken);
        return selected.Where(item => feedback.ContainsKey(item.Session.Id))
            .Select(item => new DatedFeedback(Date(item)!.Value, feedback[item.Session.Id])).ToArray();
    }

    private static DateTimeOffset? Date(ArchivedSessionSummary session) => session.Session.CreatedAt ?? session.Session.EndedAt;

    private static double?[] Read(IEnumerable<ThrowDto> throws, Measurement metric) =>
        throws.Select(item => metric.Unit.Convert(metric.Column.ReadMeasurement(item))).ToArray();

    private static Dictionary<string, MetricStats> Describe(Measurement[] metrics, Dictionary<string, double?[]> readings) =>
        metrics.ToDictionary(metric => metric.Key, metric => CoachStatistics.Describe(readings[metric.Key]));

    private static MetricMean RoundedMean(MetricMean mean) => mean with { Mean = CoachStatistics.Round(mean.Mean) };

    private static Dictionary<string, MetricMean> Segment(Measurement[] metrics, Dictionary<string, double?[]> readings, Range range) =>
        metrics.ToDictionary(metric => metric.Key, metric => RoundedMean(CoachStatistics.Mean(readings[metric.Key][range])));

    private static Dictionary<string, Comparison> Compare(ArchivedSessionSummary[] sessions, Measurement[] metrics,
        Dictionary<long, Dictionary<string, MetricMean>> history, Dictionary<string, MetricMean> current) =>
        metrics.Select(metric => (metric.Key, Comparison: CoachStatistics.Compare(current[metric.Key].Mean,
                sessions.Select(session => history[session.Session.Id][metric.Key].Mean).ToArray())))
            .Where(item => item.Comparison.Sessions > 0).ToDictionary(item => item.Key, item => item.Comparison);

    private static string?[] ReadBalls(SessionOverview overview, Dictionary<string, string?> names)
    {
        var labels = new Dictionary<(BallKey? Key, string? Name), string>();
        var ballNames = overview.Throws.Where(item => !string.IsNullOrWhiteSpace(item.UserBallName))
            .Select(item => (Key: BallKey.FromThrow(item, overview.LibraryKeysByCatalogId), Name: item.UserBallName!.Trim()))
            .Where(item => item.Key.HasValue).ToLookup(item => item.Key!.Value, item => item.Name);
        return overview.Throws.Select(item =>
        {
            var key = BallKey.FromThrow(item, overview.LibraryKeysByCatalogId);
            var name = string.IsNullOrWhiteSpace(item.UserBallName) ? null : item.UserBallName.Trim();
            if (key is null && name is null)
            {
                return null;
            }

            // A saved identity takes precedence over its display name when grouping throws.
            var identity = (key, key.HasValue ? null : name);
            if (!labels.TryGetValue(identity, out var label))
            {
                label = BallLabel(labels.Count);
                labels.Add(identity, label);
                names.Add(label, key is { } known ? ballNames[known].FirstOrDefault() : name);
            }

            return label;
        }).ToArray();
    }

    private static string BallLabel(int index)
    {
        var label = "";
        for (; index >= 0; index = index / 26 - 1)
        {
            label = (char)('A' + index % 26) + label;
        }

        return label;
    }

    private static ThrowReading[] ExportThrows(SessionOverview overview, Measurement[] metrics,
        Dictionary<string, double?[]> values, string?[]? balls) =>
        overview.Throws.Select((item, index) =>
        {
            var row = new ThrowReading(item.ThrowNumber);
            if (balls is not null)
            {
                row.Readings.Add("ball", balls[index]);
            }

            foreach (var metric in metrics)
            {
                row.Readings.Add(metric.Key, CoachStatistics.Round(values[metric.Key][index]));
            }

            return row;
        }).ToArray();

    private static Dictionary<string, BallSummary>? ExportBalls(Measurement[] metrics,
        Dictionary<string, double?[]> readings, string?[]? labels, Dictionary<string, string?> names)
    {
        if (labels is null)
        {
            return null;
        }

        var groups = labels.Select((label, index) => (label, index)).Where(item => item.label is not null)
            .GroupBy(item => item.label!, item => item.index)
            .ToDictionary(group => group.Key, group => new BallSummary(names[group.Key], group.Count(),
                metrics.ToDictionary(metric => metric.Key,
                    metric => CoachStatistics.Describe(group.Select(index => readings[metric.Key][index]).ToArray()))));
        return groups.Count == 0 ? null : groups;
    }

    private static ExportProfile? ExportBowlerProfile(CoachOptions options) =>
        new[] { options.Handedness, options.DeliveryStyle, options.Experience, options.Goals }.All(string.IsNullOrWhiteSpace)
            ? null : new(options.Handedness, options.DeliveryStyle, options.Experience, options.Goals);

    private sealed record Measurement(ThrowColumn Column, MeasurementUnit Unit)
    {
        public string Key => Column.Key;
    }
}
