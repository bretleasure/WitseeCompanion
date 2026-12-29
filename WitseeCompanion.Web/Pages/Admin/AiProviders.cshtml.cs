using Microsoft.AspNetCore.Identity;
using WitseeCompanion.Web.Coach;

namespace WitseeCompanion.Web.Pages.Admin;

public sealed class AiProvidersModel(CoachProviderCatalog catalog, UserManager<IdentityUser> users)
    : AiProvidersPage(catalog, users, global: true);
