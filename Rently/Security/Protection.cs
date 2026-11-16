using Microsoft.AspNetCore.DataProtection;

namespace Rently.Security;

/// <summary>Encrypts secrets at rest (gateway keys, SMTP password, IBANs) with ASP.NET Core Data Protection.</summary>
public interface ISecretProtector
{
    string Protect(string plain);
    string? Unprotect(string? cipher);
    /// <summary>Shows only the last 4 characters, e.g. "••••••••3f9a".</summary>
    string Mask(string? plain);
}

public sealed class SecretProtector : ISecretProtector
{
    private readonly IDataProtector _p;
    private readonly ILogger<SecretProtector> _log;
    public SecretProtector(IDataProtectionProvider provider, ILogger<SecretProtector> log)
    {
        _p = provider.CreateProtector("Rently.Secrets.v1");
        _log = log;
    }

    public string Protect(string plain) => _p.Protect(plain);

    public string? Unprotect(string? cipher)
    {
        if (string.IsNullOrEmpty(cipher)) return null;
        try { return _p.Unprotect(cipher); }
        catch (System.Security.Cryptography.CryptographicException ex)
        {
            _log.LogError(ex, "A stored secret could not be decrypted. The data protection keys may have changed; re-enter the secret in Admin > Settings.");
            return null;
        }
    }

    public string Mask(string? plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        return plain.Length <= 4 ? new string('•', plain.Length) : new string('•', 8) + plain[^4..];
    }
}
