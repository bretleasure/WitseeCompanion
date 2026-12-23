using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Archive;

namespace WitseeCompanion.Web.Pages.Admin;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ArchiveSyncModel(ArchiveSyncSchedule schedule, ArchiveSyncWorker worker) : PageModel
{
    [BindProperty]
    [Display(Name = "Polling interval (minutes)")]
    [Required]
    [Range(0, int.MaxValue, ErrorMessage = "Enter a whole number of minutes, or 0 to turn off automatic sync.")]
    public int? IntervalMinutes { get; set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        IntervalMinutes = await schedule.ReadIntervalMinutesAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || IntervalMinutes is not { } minutes)
        {
            return Page();
        }

        try
        {
            await schedule.SaveIntervalMinutesAsync(minutes, cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateException or SqliteException)
        {
            ModelState.AddModelError(string.Empty, "Companion could not save the polling interval. Try again.");
            return Page();
        }

        worker.Wake();
        StatusMessage = "Polling interval saved.";
        return RedirectToPage();
    }
}
