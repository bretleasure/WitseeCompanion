using Microsoft.AspNetCore.Identity;
using WitseeCompanion.Web.Coach;

namespace WitseeCompanion.Web.Pages.Settings;

public sealed class AiProvidersModel(CoachProviderCatalog catalog, UserManager<IdentityUser> users)
    : AiProvidersPage(catalog, users, global: false);
