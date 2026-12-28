using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Models;
using WitseeCompanion.Web.Coach;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class DetailsModel(
    SessionBrowser sessions, BallAppearanceStore appearance, ThrowColumnPreferences preferences,
    BaselinePreferences baselinePreferences, MeasurementPreferences measurements,
    UserManager<IdentityUser> users, CoachPreferences coachPreferences, SessionCoachText coachText) : PageModel
{
    public SessionCoachContent? CoachContent { get; private set; }
    public SessionOverview? Overview { get; private set; }
    private HashSet<BallKey> PhotoKeys { get; set; } = [];
    public UnitSystem Units { get; private set; }
    public bool IncludeInBaseline { get; private set; } = true;
    public IReadOnlyList<ThrowColumn> Columns { get; private set; } = ThrowColumns.Defaults;
    public IEnumerable<ThrowColumn> ColumnOptions =>
        Columns.Concat(ThrowColumns.Available.Except(Columns));

    public string? GetBallPhotoUrl(BallKey? key) =>
        Overview is { } overview && key is { } photoKey && PhotoKeys.Contains(photoKey)
            ? Url.Page("/Sessions/BallPhoto", new { kind = photoKey.Kind, ballId = photoKey.Id, sourceId = overview.Summary.SourceId })
            : null;

    public (string Url, string Name)? GetThrowBallPhoto(ThrowDto item, string fallbackName)
    {
        if (Overview is not { } overview || BallKey.FromThrow(item, overview.LibraryKeysByCatalogId) is not { } key ||
            GetBallPhotoUrl(key) is not { } url)
        {
            return null;
        }

        var name = string.IsNullOrWhiteSpace(item.UserBallName)
            ? overview.Balls.FirstOrDefault(ball => ball.Key == key)?.Name ?? fallbackName
            : item.UserBallName;
        return (url, name);
    }

    public async Task<IActionResult> OnGetAsync(long id, string? sourceId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadAsync(userId, sourceId, id, cancellationToken);
        if (Overview is not { } overview)
        {
            return NotFound();
        }

        await LoadDisplayPreferencesAsync(userId, overview.Summary, cancellationToken);
        return Page();
    }

    public Task<IActionResult> OnGetBallPreviewAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        ReadPreviewAsync(id, sourceId, includeStats: false, cancellationToken);

    public Task<IActionResult> OnGetCardPreviewAsync(long id, string? sourceId, CancellationToken cancellationToken) =>
        ReadPreviewAsync(id, sourceId, includeStats: true, cancellationToken);

    private async Task<IActionResult> ReadPreviewAsync(long id, string? sourceId, bool includeStats, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadAsync(userId, sourceId, id, cancellationToken);
        if (Overview is not { } overview)
        {
            return NotFound();
        }

        var colors = await appearance.ReadColorsAsync(userId, overview.Summary.SourceId, cancellationToken);
        var balls = overview.Balls.Select(ball => new
        {
            ball.Name,
            PhotoUrl = GetBallPhotoUrl(ball.Key),
            Color = ball.Key is { } key ? colors.GetValueOrDefault(key) : null
        });
        if (!includeStats)
        {
            return new JsonResult(balls);
        }

        var units = await measurements.ReadAsync(userId, cancellationToken);
        var stats = SessionCardStats.Format(overview, SessionCardStats.DefaultMetrics, units);
        return new JsonResult(new { Balls = balls, Stats = stats });
    }

    public async Task<IActionResult> OnPostSaveColumnsAsync(long id, string? sourceId, [FromForm] string[]? columns, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await preferences.SaveAsync(userId, columns ?? [], cancellationToken);
        return RedirectToPage("/Sessions/Details", null, new { id, sourceId }, "throws");
    }

    public async Task<IActionResult> OnPostResetColumnsAsync(long id, string? sourceId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await preferences.ResetAsync(userId, cancellationToken);
        return RedirectToPage("/Sessions/Details", null, new { id, sourceId }, "throws");
    }

    public async Task<IActionResult> OnPostBaselineAsync(long id, string? sourceId, [FromForm] bool? included, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (included is null)
        {
            return BadRequest();
        }

        var session = await sessions.FindSummaryAsync(userId, sourceId, id, cancellationToken);
        if (session is null)
        {
            return NotFound();
        }

        await baselinePreferences.SetIncludedAsync(userId, session.SourceId, id, included.Value, cancellationToken);
        return RedirectToPage("/Sessions/Details", new { id, sourceId });
    }

    private async Task LoadDisplayPreferencesAsync(string userId, SessionSummary session, CancellationToken cancellationToken)
    {
        Columns = await preferences.ReadAsync(userId, cancellationToken);
        IncludeInBaseline = !await baselinePreferences.IsExcludedAsync(userId, session.SourceId, session.Id, cancellationToken);
        Units = await measurements.ReadAsync(userId, cancellationToken);
        if (await coachPreferences.IsEnabledAsync(userId, cancellationToken))
        {
            CoachContent = await coachText.ReadAsync(userId, session.SourceId, session.Id, cancellationToken);
        }
    }

    private async Task LoadAsync(string userId, string? sourceId, long id, CancellationToken cancellationToken)
    {
        Overview = await sessions.FindAsync(userId, sourceId, id, cancellationToken);
        if (Overview is not null)
        {
            PhotoKeys = await appearance.FindPhotosAsync(userId, Overview.Summary.SourceId,
                Overview.Balls.Select(ball => ball.Key).OfType<BallKey>(), cancellationToken);
        }
    }
}
