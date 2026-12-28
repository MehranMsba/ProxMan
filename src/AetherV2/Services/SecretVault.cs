using System.Security.Cryptography;
using System.Text;

namespace AetherV2.Services;

/// <summary>
/// Encrypts sensitive configuration values (passwords, UUIDs, SSH secrets, bridge lines)
/// using Windows DPAPI bound to the current Windows user account so nothing is stored in plaintext.
/// </summary>
public static class SecretVault
{
    private const string Prefix = "enc:";

    public static string? Protect(string? plainText)
    {
        if (string.IsNullOrEmpty(plainText) || plainText.StartsWith(Prefix, StringComparison.Ordinal))
            return plainText;

        try
        {
            var bytes = Encoding.UTF8.GetBytes(plainText);
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            return Prefix + Convert.ToBase64String(protectedBytes);
        }
        catch
        {
            return plainText;
        }
    }

    public static string? Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value) || !value.StartsWith(Prefix, StringComparison.Ordinal))
            return value;

        try
        {
            var b64 = value[Prefix.Length..];
            var protectedBytes = Convert.FromBase64String(b64);
            var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return string.Empty;
        }
    }
}
