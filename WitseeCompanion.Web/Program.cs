using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WitseeCompanion.Web.Data;

var builder = WebApplication.CreateBuilder(args);

using var keyProtectionCertificate = LocalStorage.LoadKeyProtectionCertificate(builder.Configuration, builder.Environment);
var dataDirectory = LocalStorage.GetDataDirectory(builder.Configuration, builder.Environment);
var keyDirectory = LocalStorage.CreatePrivateDirectory(Path.Combine(dataDirectory.FullName, "keys"));
var connectionString = new SqliteConnectionStringBuilder
{
    DataSource = Path.Combine(dataDirectory.FullName, "witsee-companion.db")
}.ToString();

builder.Services.AddDbContext<CompanionDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddIdentityCore<IdentityUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<CompanionDbContext>();

var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("WitseeCompanion.Web")
    .PersistKeysToFileSystem(keyDirectory);

if (keyProtectionCertificate is not null)
{
    dataProtection.ProtectKeysWithCertificate(keyProtectionCertificate);
}

builder.Services.AddRazorPages();

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var database = scope.ServiceProvider.GetRequiredService<CompanionDbContext>().Database;
    await database.MigrateAsync();
}

app.MapStaticAssets();
app.MapRazorPages();

await app.RunAsync();
