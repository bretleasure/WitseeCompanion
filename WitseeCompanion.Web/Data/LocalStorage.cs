using System.Security.Cryptography.X509Certificates;

namespace WitseeCompanion.Web.Data;

internal static class LocalStorage
{
    public static DirectoryInfo GetDataDirectory(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var path = configuration["Storage:DataDirectory"];

        if (string.IsNullOrWhiteSpace(path) && environment.IsDevelopment())
        {
            path = Path.Combine(environment.ContentRootPath, "App_Data");
        }

        var fullPath = GetPrivatePath(path, "Storage:DataDirectory", environment);
        return CreatePrivateDirectory(fullPath);
    }

    public static X509Certificate2? LoadKeyProtectionCertificate(
        IConfiguration configuration, IWebHostEnvironment environment)
    {
        var path = configuration["Storage:KeyProtectionCertificatePath"];

        if (string.IsNullOrWhiteSpace(path) && environment.IsDevelopment())
        {
            return null;
        }

        var fullPath = GetPrivatePath(path, "Storage:KeyProtectionCertificatePath", environment);
        var password = configuration["Storage:KeyProtectionCertificatePassword"];
        var passwordFile = configuration["Storage:KeyProtectionCertificatePasswordFile"];
        if (!string.IsNullOrWhiteSpace(passwordFile))
        {
            var passwordPath = GetPrivatePath(passwordFile, "Storage:KeyProtectionCertificatePasswordFile", environment);
            password = File.ReadAllText(passwordPath).TrimEnd('\r', '\n');
        }

        var certificate = X509CertificateLoader.LoadPkcs12FromFile(fullPath, password, X509KeyStorageFlags.EphemeralKeySet);

        using var privateKey = certificate.GetRSAPrivateKey();
        if (privateKey is null)
        {
            certificate.Dispose();
            throw new InvalidOperationException("The key protection certificate must have an RSA private key.");
        }

        return certificate;
    }

    public static DirectoryInfo CreatePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return Directory.CreateDirectory(path);
        }

        return Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static string GetPrivatePath(string? path, string setting, IWebHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            throw new InvalidOperationException($"Set {setting} to an absolute path.");
        }

        var fullPath = Path.GetFullPath(path);
        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var relativePath = Path.GetRelativePath(webRoot, fullPath);

        if (!Path.IsPathRooted(relativePath) &&
            relativePath != ".." &&
            !relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Set {setting} to a path outside the web root.");
        }

        return fullPath;
    }
}
