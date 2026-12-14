using System.Security.Cryptography;
using System.Text;

namespace Timed;

/// <summary>Encrypts the Azure DevOps token so only this Windows user on this PC can read it back.</summary>
internal static class TokenProtector
{
    public static byte[] Protect(string token) =>
        ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser);

    /// <summary>Null if there isn't one, or the database came from another PC or user.</summary>
    public static string? Unprotect(byte[]? data)
    {
        try
        {
            return data == null ? null : Encoding.UTF8.GetString(ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser));
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
