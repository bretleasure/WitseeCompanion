using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Coach;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Pages.Settings;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AiConnectionsModel(CoachConnections connections, CoachEndpoints policy,
    CoachProviderClient provider, UserManager<IdentityUser> users) : PageModel
{
    public IReadOnlyList<CoachEndpoint> Endpoints { get; private set; } = [];
    public string? Destination { get; private set; }
    public Guid? Version { get; private set; }
    public bool ActivateOnSave { get; private set; }
    private CoachConnection? SavedConnection { get; set; }
    public bool HasCredential => Endpoints.Any(endpoint => HasCredentialFor(endpoint) &&
        endpoint.Models.Any(model => endpoint.SelectionValue(model) == Destination));
    public bool ConnectionAvailable { get; private set; }

    public bool HasCredentialFor(CoachEndpoint endpoint) =>
        SavedConnection is { ProtectedCredential: not null } saved && endpoint.Matches(saved);

    [TempData]
    public string? StatusMessage { get; set; }
    [TempData]
    public string? TestMessage { get; set; }
    [TempData]
    public bool? TestSucceeded { get; set; }

    public async Task<IActionResult> OnGetAsync(bool activate, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        ActivateOnSave = activate;
        await LoadAsync(userId, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync([FromForm] string? destination, [FromForm] Guid? version,
        [FromForm] bool activate, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        ActivateOnSave = activate;
        var saved = await LoadAsync(userId, cancellationToken);
        Destination = destination;
        var selection = (from item in Endpoints
                         from model in item.Models
                         where item.SelectionValue(model) == destination
                         select new { Endpoint = item, Model = model }).FirstOrDefault();
        if (selection is null)
        {
            return Invalid("Choose an approved destination and model. The provider may have changed.");
        }

        var endpoint = selection.Endpoint;
        var credential = (await Request.ReadFormAsync(cancellationToken))["credential"].ToString();
        if (credential.Length > 4096 || credential.Any(character => character is < '!' or > '~'))
        {
            return Invalid("Enter a credential of at most 4,096 characters without spaces.");
        }

        if (credential.Length == 0 && endpoint.RequiresCredential &&
            (saved is null || !endpoint.Matches(saved) || saved.ProtectedCredential is null))
        {
            return Invalid("Enter a credential for this destination.");
        }

        if (!ModelState.IsValid || !await connections.SaveAsync(userId, version, endpoint, selection.Model,
            credential.Length > 0 ? credential : null, activate, cancellationToken))
        {
            return Invalid("The connection changed. Check the current settings and try again.");
        }

        StatusMessage = activate ? "AI connection saved. Connected AI is active." : "AI connection saved.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostTestAsync([FromForm] Guid? version, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        var saved = await connections.ReadAsync(userId, cancellationToken);
        if (!ModelState.IsValid || saved is null || saved.Version != version)
        {
            return ConnectionTestResult(false, "Save the current connection before testing it.");
        }

        var result = await provider.TestAsync(saved, cancellationToken);
        return result.Error is { } error
            ? ConnectionTestResult(false, error)
            : ConnectionTestResult(true, "Connection verified. The selected model is available.");
    }

    public async Task<IActionResult> OnPostDisconnectAsync([FromForm] Guid? version,
        CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (version is null || !ModelState.IsValid ||
            !await connections.DisconnectAsync(userId, version.Value, cancellationToken))
        {
            await LoadAsync(userId, cancellationToken);
            return Invalid("The saved connection changed. Review the current connection before disconnecting.");
        }

        StatusMessage = "AI connection deleted. Copy and paste is active.";
        return RedirectToPage();
    }

    private IActionResult ConnectionTestResult(bool passed, string message)
    {
        if (Request.Headers.Accept == "application/json")
        {
            return new JsonResult(new { passed, message });
        }

        TestSucceeded = passed;
        TestMessage = message;
        return RedirectToPage();
    }

    private async Task<CoachConnection?> LoadAsync(string userId, CancellationToken cancellationToken)
    {
        Endpoints = await policy.ReadAsync(userId, cancellationToken);
        var saved = await connections.ReadAsync(userId, cancellationToken);
        SavedConnection = saved;
        if (saved is not null)
        {
            Version = saved.Version;
            var endpoint = Endpoints.FirstOrDefault(item => item.Matches(saved) &&
                item.Models.Contains(saved.Model, StringComparer.Ordinal));
            Destination = endpoint?.SelectionValue(saved.Model);
            ConnectionAvailable = endpoint is not null;
        }

        return saved;
    }

    private PageResult Invalid(string message)
    {
        ModelState.AddModelError(string.Empty, message);
        return Page();
    }
}
