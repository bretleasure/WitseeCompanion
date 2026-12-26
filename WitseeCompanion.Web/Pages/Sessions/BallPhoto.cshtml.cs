using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Sessions;

namespace WitseeCompanion.Web.Pages.Sessions;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class BallPhotoModel(BallAppearanceStore appearance, UserManager<IdentityUser> users) : PageModel
{
    public async Task<IActionResult> OnGetAsync(string kind, long ballId, string? sourceId, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (BallKey.Parse(kind, ballId) is not { } key)
        {
            return NotFound();
        }

        var image = await appearance.ReadPhotoAsync(userId, sourceId, key, cancellationToken);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return image is null ? NotFound() : File(image, "image/jpeg");
    }
}
