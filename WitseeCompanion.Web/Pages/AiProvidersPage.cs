using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using WitseeCompanion.Web.Coach;
using WitseeCompanion.Web.Data;

namespace WitseeCompanion.Web.Pages;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public abstract class AiProvidersPage(CoachProviderCatalog catalog, UserManager<IdentityUser> users, bool global) : PageModel
{
    public bool Global => global;
    public IReadOnlyList<CoachProviderDefinition> Providers { get; private set; } = [];
    public Guid? EditingId { get; private set; }
    public CoachProviderDefinition? DeletingProvider { get; private set; }
    [BindProperty(SupportsGet = true)]
    public bool Activate { get; set; }
    public bool? ActivationRoute => !Global && Activate ? true : null;

    public ProviderInput Input { get; private set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadAsync(userId, id, cancellationToken);
        if (id is { } existingId)
        {
            if (Providers.FirstOrDefault(item => item.Id == existingId) is not { } provider)
            {
                return NotFound();
            }

            Input = new()
            {
                Label = provider.Label, Kind = provider.Kind, BaseUrl = provider.BaseUrl, Models = provider.Models,
                AllowAnonymous = provider.AllowAnonymous, Version = provider.Version
            };
        }

        return Page();
    }

    public async Task<IActionResult> OnGetConfirmDeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        await LoadAsync(userId, null, cancellationToken);
        DeletingProvider = Providers.FirstOrDefault(item => item.Id == id);
        return DeletingProvider is null ? NotFound() : Page();
    }

    public async Task<IActionResult> OnPostSaveAsync(Guid? id, [Bind(Prefix = nameof(Input))] ProviderInput input,
        CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        Input = input;
        await LoadAsync(userId, id, cancellationToken);
        if (id.HasValue && !Providers.Any(item => item.Id == id))
        {
            return NotFound();
        }

        var baseUrl = Input.BaseUrl?.Trim();
        if (Input.Kind == CoachEndpoints.Gemini && string.IsNullOrEmpty(baseUrl))
        {
            baseUrl = CoachEndpoints.GeminiBase;
        }

        if (!CoachEndpoints.TryReadBaseUri(baseUrl, Input.Kind, !global, out _))
        {
            ModelState.AddModelError("Input.BaseUrl", global
                ? "Enter an HTTPS provider base URL. OpenAI-compatible and Hermes URLs must end in /v1. A loopback IP can use HTTP."
                : "Enter a public HTTPS provider base URL. OpenAI-compatible and Hermes URLs must end in /v1.");
        }

        var models = Input.Models?.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries |
            StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (models.Length == 0 && Input.Kind == "Hermes")
        {
            models = ["hermes-agent"];
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var endpoint = CoachEndpoints.Create("", Input.Label.Trim(), Input.Kind, baseUrl, models, Input.AllowAnonymous, !global);
        if (endpoint is null)
        {
            ModelState.AddModelError("Input.Models", "Enter valid model IDs, one per line. For Gemini, omit the models/ prefix.");
            return Page();
        }

        if (!await catalog.SaveAsync(global ? null : userId, id, Input.Version, endpoint, cancellationToken))
        {
            ModelState.AddModelError(string.Empty, "The provider changed. Open it again before saving your edits.");
            return Page();
        }

        StatusMessage = "Provider saved.";
        return RedirectToPage(new { id = (Guid?)null, activate = ActivationRoute });
    }

    public async Task<IActionResult> OnPostDeleteAsync(Guid id, [FromForm] Guid version, [FromForm] bool confirm,
        CancellationToken cancellationToken)
    {
        if (users.GetUserId(User) is not { } userId)
        {
            return Unauthorized();
        }

        if (!confirm || !ModelState.IsValid ||
            !await catalog.DeleteAsync(global ? null : userId, id, version, cancellationToken))
        {
            await LoadAsync(userId, null, cancellationToken);
            ModelState.AddModelError(string.Empty, "Check that the provider still exists and confirm its removal.");
            return Page();
        }

        StatusMessage = "Provider deleted.";
        return RedirectToPage(new { id = (Guid?)null, activate = ActivationRoute });
    }

    private async Task LoadAsync(string userId, Guid? id, CancellationToken cancellationToken)
    {
        Providers = await catalog.ReadAsync(global ? null : userId, cancellationToken);
        EditingId = id;
    }

    public sealed class ProviderInput
    {
        [Required, StringLength(80)]
        public string Label { get; set; } = "";

        [Required, RegularExpression("OpenAICompatible|Hermes|Gemini")]
        public string Kind { get; set; } = "OpenAICompatible";

        [StringLength(512)]
        public string? BaseUrl { get; set; }

        [StringLength(4096)]
        public string? Models { get; set; }

        public bool AllowAnonymous { get; set; }
        public Guid? Version { get; set; }
    }
}
