using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Accounts;
using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Pages.Settings;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IndexModel(
    WitseeCredentialService credentials, MeasurementPreferences measurements, UserManager<IdentityUser> users) : PageModel
{
    public UnitSystem Units { get; private set; }
    public bool HasSavedToken { get; private set; }
    public string? ErrorMessage { get; private set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadSettingsAsync(userId, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostSaveUnitsAsync([FromForm] UnitSystem? unitSystem, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (unitSystem is null || !Enum.IsDefined(unitSystem.Value))
        {
            return await ShowErrorAsync(userId, "Choose Imperial or Metric units.", cancellationToken);
        }

        await measurements.SaveAsync(userId, unitSystem.Value, cancellationToken);
        StatusMessage = "Display units saved.";
        return RedirectToPage("/Settings/Index");
    }

    public async Task<IActionResult> OnPostSaveAsync([FromForm] string? token, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var candidate = token?.Trim();
        if (string.IsNullOrEmpty(candidate) || candidate.Any(character => character is < '!' or > '~'))
        {
            return await ShowErrorAsync(userId, "Enter a Witsee API token without spaces.", cancellationToken);
        }

        var result = await credentials.SaveAsync(userId, candidate, cancellationToken);
        return await ShowResultAsync(userId, result, "Witsee API token saved.", cancellationToken);
    }

    public async Task<IActionResult> OnPostVerifyAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var result = await credentials.VerifySavedAsync(userId, cancellationToken);
        return await ShowResultAsync(userId, result, "The saved token connected to Witsee.", cancellationToken);
    }

    public async Task<IActionResult> OnPostRemoveAsync(CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await credentials.RemoveAsync(userId, cancellationToken);
        StatusMessage = "Witsee API token removed.";
        return RedirectToPage("/Settings/Index");
    }

    private Task<IActionResult> ShowResultAsync(
        string userId, WitseeCredentialResult result, string successMessage, CancellationToken cancellationToken)
    {
        if (result == WitseeCredentialResult.Success)
        {
            StatusMessage = successMessage;
            return Task.FromResult<IActionResult>(RedirectToPage("/Settings/Index"));
        }

        var error = result switch
        {
            WitseeCredentialResult.Missing => "Save a Witsee API token before verifying the connection.",
            WitseeCredentialResult.Unreadable => "The saved token could not be read. Enter a replacement or remove it.",
            WitseeCredentialResult.Rejected => "Witsee rejected the token. Check the token and its access in Witsee.",
            WitseeCredentialResult.Unavailable => "Witsee could not verify the token right now. Try again later.",
            WitseeCredentialResult.Changed => "The saved token changed while this request was running. Try again.",
            _ => "Companion could not save the token. Check the server’s storage and key configuration."
        };

        return ShowErrorAsync(userId, error, cancellationToken);
    }

    private async Task<IActionResult> ShowErrorAsync(string userId, string message, CancellationToken cancellationToken)
    {
        await LoadSettingsAsync(userId, cancellationToken);
        ErrorMessage = message;
        return Page();
    }

    private async Task LoadSettingsAsync(string userId, CancellationToken cancellationToken)
    {
        HasSavedToken = await credentials.HasTokenAsync(userId, cancellationToken);
        Units = await measurements.ReadAsync(userId, cancellationToken);
    }
}
