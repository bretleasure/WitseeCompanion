using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Settings;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
[RequestSizeLimit(BallPhotoThumbnail.MaxUploadBytes + 64 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = BallPhotoThumbnail.MaxUploadBytes)]
public sealed class BallsModel(SessionBrowser sessions, BallAppearanceStore appearance, UserManager<IdentityUser> users) : PageModel
{
    public static IReadOnlyList<(string Value, string Label)> Palette { get; } =
    [
        ("", "Default"), ("red", "Red"), ("orange", "Orange"), ("gold", "Gold"),
        ("green", "Green"), ("teal", "Teal"), ("purple", "Purple"), ("pink", "Pink"), ("slate", "Slate")
    ];

    public IReadOnlyList<BallCard> Balls { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var balls = await sessions.ListBallsAsync(userId, sourceId: null, cancellationToken);
        var saved = new Dictionary<string, (HashSet<BallKey> Photos, Dictionary<BallKey, string> Colors)>();
        foreach (var group in balls.GroupBy(ball => ball.LastUsed.SourceId))
        {
            var photos = await appearance.FindPhotosAsync(userId, group.Key, group.Select(ball => ball.Key), cancellationToken);
            var colors = await appearance.ReadColorsAsync(userId, group.Key, cancellationToken);
            saved.Add(group.Key, (photos, colors));
        }

        Balls = balls.Select(ball =>
        {
            var source = saved[ball.LastUsed.SourceId];
            var photoUrl = source.Photos.Contains(ball.Key)
                ? Url.Page("/Sessions/BallPhoto", new { kind = ball.Key.Kind, ballId = ball.Key.Id, sourceId = ball.LastUsed.SourceId })
                : null;
            return new BallCard(ball, photoUrl, source.Colors.GetValueOrDefault(ball.Key));
        }).ToList();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(
        string? sourceId, string? kind, long ballId, string? action, IFormFile? photo, string? color,
        CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(sourceId) || BallKey.Parse(kind ?? "", ballId) is not { } key ||
            !(await sessions.ListBallsAsync(userId, sourceId, cancellationToken)).Any(ball => ball.Key == key))
        {
            return NotFound();
        }

        switch (action)
        {
            case "upload":
                if (BallPhotoThumbnail.Create(photo) is not { } thumbnail)
                {
                    ErrorMessage = BallPhotoThumbnail.UploadError;
                    return RedirectToPage();
                }

                if (await appearance.SavePhotoAsync(userId, sourceId, key, thumbnail, cancellationToken) == 0)
                {
                    return NotFound();
                }

                StatusMessage = "Ball photo saved.";
                break;

            case "remove-photo":
                await appearance.RemovePhotoAsync(userId, sourceId, key, cancellationToken);
                StatusMessage = "Ball photo removed.";
                break;

            case "save-color" when color is not null:
                if (!Palette.Any(option => option.Value == color))
                {
                    ErrorMessage = "Choose a color from the palette.";
                    return RedirectToPage();
                }

                if (await appearance.SaveColorAsync(userId, sourceId, key, color, cancellationToken) == 0)
                {
                    return NotFound();
                }

                StatusMessage = "Default ball color saved.";
                break;

            case "save-color":
            case "reset-color":
                await appearance.ResetColorAsync(userId, sourceId, key, cancellationToken);
                StatusMessage = "Default ball color restored.";
                break;

            default:
                return BadRequest();
        }

        return RedirectToPage();
    }

    public sealed record BallCard(ArchivedBall Ball, string? PhotoUrl, string? Color);
}
