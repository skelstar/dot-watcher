using System.Security.Cryptography;

namespace DotWatcher.Server;

public static class PasswordHasher
{
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int Iterations = 100_000;
    private const string Algorithm = "pbkdf2-sha256";

    /// <summary>
    /// A new password without the spaces a keyboard's word suggestion or a paste leaves at either end, which no one
    /// means to be part of it and which can't be seen. Used wherever a password is set. A password that is only spaces
    /// stays as it is (and is a poor one, but not the server's to refuse here).
    /// </summary>
    public static string Clean(string password) =>
        password.Trim() is { Length: > 0 } trimmed ? trimmed : password;

    /// <summary>
    /// Signing in: the password as typed, else without spaces at either end. The first covers an account whose password
    /// was set with a trailing space before <see cref="Clean"/> existed; the second covers everyone else typing one by mistake.
    /// </summary>
    public static bool VerifyLenient(string password, string storedHash) =>
        Verify(password, storedHash) || (Clean(password) is var cleaned && cleaned != password && Verify(cleaned, storedHash));

    public static string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            Iterations,
            HashAlgorithmName.SHA256,
            HashBytes);

        return string.Join('$',
            Algorithm,
            Iterations.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Convert.ToBase64String(salt),
            Convert.ToBase64String(hash));
    }

    public static bool Verify(string password, string storedHash)
    {
        var parts = storedHash.Split('$');
        if (parts.Length != 4 || parts[0] != Algorithm)
            return false;

        if (!int.TryParse(parts[1], out var iterations))
            return false;

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expected = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            expected.Length);

        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
