using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Accounts;
using WitseeCompanion.Web.Archive;
using WitseeCompanion.Web.Coach;
using WitseeCompanion.Web.Measurements;

namespace WitseeCompanion.Web.Pages.Settings;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IndexModel(
    WitseeCredentialService credentials, MeasurementPreferences measurements, ArchiveSyncRequests syncRequests,
    ArchiveStore archiveStore, CoachPreferences coachPreferences, CoachConnections coachConnections,
    UserManager<IdentityUser> users) : PageModel
{
    public UnitSystem Units { get; private set; }
    public bool CoachEnabled { get; private set; }
    public bool CoachConnected { get; private set; }
    public Guid? CoachConnectionVersion { get; private set; }
    public string PreferredChat { get; private set; } = "Any";
    public ArchiveSummary Archive { get; private set; } = new(0, 0, null, null, false);
    public ArchiveSyncStatus? Sync { get; private set; }
    public bool HasSavedToken => Sync is not null;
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

    public async Task<IActionResult> OnPostSaveCoachAsync([FromForm] bool? coachEnabled, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (!ModelState.IsValid || coachEnabled is null)
        {
            ModelState.Remove(nameof(CoachEnabled));
            return await ShowErrorAsync(userId, "Choose whether to enable AI Coach for your sessions.", cancellationToken);
        }

        await coachPreferences.SetEnabledAsync(userId, coachEnabled.Value, cancellationToken);
        StatusMessage = coachEnabled.Value ? "AI Coach enabled." : "AI Coach disabled.";
        return RedirectToPage("/Settings/Index", null, null, "coach-settings");
    }

    public async Task<IActionResult> OnPostSaveCoachUsageAsync([FromForm] Guid? connectionVersion,
        [FromForm] bool? connected, [FromForm] string? preferredChat, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (!ModelState.IsValid || connected is null || preferredChat is not (null or "Any" or "ChatGPT" or "Gemini"))
        {
            return await ShowErrorAsync(userId, "Choose a coaching method and preferred AI chat.", cancellationToken);
        }

        if (!await coachPreferences.SaveUsageAsync(userId, connectionVersion, connected.Value, preferredChat, cancellationToken))
        {
            if (connected.Value && (await coachConnections.ReadAsync(userId, cancellationToken))?.Version == connectionVersion)
            {
                return RedirectToPage("/Settings/AiConnections", new { activate = true });
            }

            return await ShowErrorAsync(userId, "Your AI connection changed. Choose your coaching method again.", cancellationToken);
        }

        StatusMessage = "AI Coach settings saved.";
        return RedirectToPage("/Settings/Index", null, null, "coach-settings");
    }

    public async Task<IActionResult> OnPostSaveAsync(
        [FromForm] string? token, [FromForm] bool startNewArchive, CancellationToken cancellationToken)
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

        var result = await credentials.SaveAsync(userId, candidate, startNewArchive, cancellationToken);
        if (result == WitseeCredentialResult.Success)
        {
            syncRequests.NotifyCredentialSaved();
        }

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

    public async Task<IActionResult> OnPostImportAsync([FromForm] bool recheck, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (!await syncRequests.QueueAsync(userId, recheck, cancellationToken))
        {
            return await ShowErrorAsync(userId, "Save a Witsee API token before syncing.", cancellationToken);
        }

        StatusMessage = "Sync requested.";
        return RedirectToPage("/Settings/Index");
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
        Sync = await syncRequests.ReadStatusAsync(userId, cancellationToken);
        Units = await measurements.ReadAsync(userId, cancellationToken);
        var coach = await coachPreferences.ReadAsync(userId, cancellationToken);
        CoachEnabled = coach.Enabled;
        PreferredChat = coach.PreferredChat;
        if (CoachEnabled && await coachConnections.ReadAsync(userId, cancellationToken) is { } connection)
        {
            CoachConnected = connection.Connected;
            CoachConnectionVersion = connection.Version;
        }
        Archive = await archiveStore.ReadSummaryAsync(userId, cancellationToken);
    }
}
