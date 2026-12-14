using System.Security.Cryptography;

namespace HospitalManagement.App.Security;

public interface IPasswordHasher
{
    PasswordHashResult Hash(string password);
    bool Verify(string password, string hash, string salt, int iterations);
}

public sealed record PasswordHashResult(string Hash, string Salt, int Iterations);

public sealed class PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;
    private const int Iterations = 210_000;

    public PasswordHashResult Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return new(Convert.ToBase64String(hash), Convert.ToBase64String(salt), Iterations);
    }

    public bool Verify(string password, string hash, string salt, int iterations)
    {
        try
        {
            var expected = Convert.FromBase64String(hash);
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                password,
                Convert.FromBase64String(salt),
                iterations,
                HashAlgorithmName.SHA256,
                expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
