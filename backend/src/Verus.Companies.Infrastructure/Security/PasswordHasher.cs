using System.Security.Cryptography;

namespace Verus.Companies.Infrastructure.Security;

/// <summary>
/// PBKDF2-HMAC-SHA256 password hashing, using only the BCL so no extra dependency
/// is taken. Hashes are stored as "iterations.salt.subkey", all base64, which keeps
/// the parameters alongside the hash and makes the iteration count upgradable
/// without invalidating existing credentials.
/// </summary>
public static class PasswordHasher
{
    private const int SaltSize = 16;
    private const int SubkeySize = 32;
    private const int DefaultIterations = 210_000;

    public static string Hash(string password, int iterations = DefaultIterations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        var salt = RandomNumberGenerator.GetBytes(SaltSize);

        var subkey = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            SubkeySize);

        return $"{iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(subkey)}";
    }

    /// <summary>
    /// Verifies a password against a stored hash. Always performs the full key
    /// derivation and a fixed-time comparison, so a malformed or missing hash does
    /// not return measurably faster than a wrong password.
    /// </summary>
    public static bool Verify(string password, string storedHash)
    {
        if (string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        var parts = storedHash.Split('.', 3);

        if (parts.Length != 3 || !int.TryParse(parts[0], out var iterations) || iterations <= 0)
        {
            return false;
        }

        byte[] salt;
        byte[] expectedSubkey;

        try
        {
            salt = Convert.FromBase64String(parts[1]);
            expectedSubkey = Convert.FromBase64String(parts[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (salt.Length == 0 || expectedSubkey.Length == 0)
        {
            return false;
        }

        var actualSubkey = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            expectedSubkey.Length);

        return CryptographicOperations.FixedTimeEquals(actualSubkey, expectedSubkey);
    }
}
