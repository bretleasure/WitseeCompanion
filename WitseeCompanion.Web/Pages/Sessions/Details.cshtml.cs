using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Measurements;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[RequestSizeLimit(BallPhotoThumbnail.MaxUploadBytes + 64 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = BallPhotoThumbnail.MaxUploadBytes)]
public sealed class DetailsModel(
    SessionBrowser sessions, BallPhotoStore photos, ThrowColumnPreferences preferences,
    BaselinePreferences baselinePreferences, MeasurementPreferences measurements,
    UserManager<IdentityUser> users) : PageModel
{
    public SessionOverview? Overview { get; private set; }
    public HashSet<BallKey> PhotoKeys { get; private set; } = [];
    public SessionReadIssue? Issue { get; private set; }
    public string? UploadError { get; private set; }
    public UnitSystem Units { get; private set; }
    public bool IncludeInBaseline { get; private set; } = true;
    public IReadOnlyList<ThrowColumn> Columns { get; private set; } = ThrowColumns.Defaults;
    public IEnumerable<ThrowColumn> ColumnOptions =>
        Columns.Concat(ThrowColumns.Available.Except(Columns));

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(long id, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadAsync(userId, id, cancellationToken);
        if (Overview is not null)
        {
            await LoadDisplayPreferencesAsync(userId, id, cancellationToken);
        }

        return Issue == SessionReadIssue.NotFound ? NotFound() : Page();
    }

    public async Task<IActionResult> OnGetBallPreviewAsync(long id, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadAsync(userId, id, cancellationToken);
        if (Overview is null)
        {
            return Issue == SessionReadIssue.NotFound ? NotFound() : StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        return new JsonResult(Overview.Balls.Select(ball => new
        {
            ball.Name,
            PhotoUrl = ball.Key is { } key && PhotoKeys.Contains(key)
                ? Url.Page("/Sessions/BallPhoto", new { kind = key.Kind, ballId = key.Id })
                : null
        }));
    }

    public async Task<IActionResult> OnPostBallPhotoAsync(
        long id, [FromForm] string kind, [FromForm] long ballId, [FromForm] IFormFile? photo,
        CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var key = BallKey.Parse(kind, ballId);
        if (key is null)
        {
            return NotFound();
        }

        await LoadAsync(userId, id, cancellationToken);
        if (Overview is not { } overview)
        {
            return Issue == SessionReadIssue.NotFound ? NotFound() : Page();
        }

        if (!overview.Balls.Any(ball => ball.Key == key))
        {
            return NotFound();
        }

        var thumbnail = BallPhotoThumbnail.Create(photo);
        if (thumbnail is null)
        {
            await LoadDisplayPreferencesAsync(userId, id, cancellationToken);
            UploadError = "Choose a valid JPEG, PNG, or WebP photo up to 8 MB and 24 megapixels.";
            return Page();
        }

        await photos.SaveAsync(userId, key.Value, thumbnail, cancellationToken);
        StatusMessage = "Ball photo saved.";
        return RedirectToPage("/Sessions/Details", new { id });
    }

    public async Task<IActionResult> OnPostSaveColumnsAsync(long id, [FromForm] string[]? columns, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await preferences.SaveAsync(userId, columns ?? [], cancellationToken);
        return RedirectToPage("/Sessions/Details", null, new { id }, "throws");
    }

    public async Task<IActionResult> OnPostResetColumnsAsync(long id, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await preferences.ResetAsync(userId, cancellationToken);
        return RedirectToPage("/Sessions/Details", null, new { id }, "throws");
    }

    public async Task<IActionResult> OnPostBaselineAsync(long id, [FromForm] bool? included, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (included is null)
        {
            return BadRequest();
        }

        var access = await sessions.FindSummaryAsync(userId, id, cancellationToken);
        if (access.Value is null)
        {
            Issue = access.Issue;
            return Issue == SessionReadIssue.NotFound ? NotFound() : Page();
        }

        await baselinePreferences.SetIncludedAsync(userId, id, included.Value, cancellationToken);
        return RedirectToPage("/Sessions/Details", new { id });
    }

    private async Task LoadDisplayPreferencesAsync(string userId, long id, CancellationToken cancellationToken)
    {
        Columns = await preferences.ReadAsync(userId, cancellationToken);
        IncludeInBaseline = !await baselinePreferences.IsExcludedAsync(userId, id, cancellationToken);
        Units = await measurements.ReadAsync(userId, cancellationToken);
    }

    private async Task LoadAsync(string userId, long id, CancellationToken cancellationToken)
    {
        var result = await sessions.FindAsync(userId, id, cancellationToken);
        Overview = result.Value;
        Issue = result.Issue;
        if (Overview is not null)
        {
            PhotoKeys = await photos.FindKeysAsync(userId, Overview.Balls, cancellationToken);
        }
    }
}
