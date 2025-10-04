using System.Security.Cryptography;
using System.Text;

namespace VoiceReset.Functions.Security;

public sealed class SecurePasswordGenerator : IPasswordGenerator
{
    // Character sets for password generation
    private const string UpperCase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private const string LowerCase = "abcdefghijklmnopqrstuvwxyz";
    private const string Digits = "0123456789";
    private const string SpecialChars = "!@#$%^&*()_+-=[]{}|;:,.<>?";
    private const string AllChars = UpperCase + LowerCase + Digits + SpecialChars;

    public string GeneratePassword(int length = 16)
    {
        if (length < 8)
            throw new ArgumentException("Password length must be at least 8 characters", nameof(length));

        var password = new StringBuilder(length);

        // Ensure at least one character from each category
        password.Append(GetRandomChar(UpperCase));
        password.Append(GetRandomChar(LowerCase));
        password.Append(GetRandomChar(Digits));
        password.Append(GetRandomChar(SpecialChars));

        // Fill the rest with random characters from all sets
        for (int i = 4; i < length; i++)
        {
            password.Append(GetRandomChar(AllChars));
        }

        // Shuffle the password to avoid predictable patterns
        return Shuffle(password.ToString());
    }

    private static char GetRandomChar(string charset)
    {
        var index = RandomNumberGenerator.GetInt32(0, charset.Length);
        return charset[index];
    }

    private static string Shuffle(string input)
    {
        var chars = input.ToCharArray();
        for (int i = chars.Length - 1; i > 0; i--)
        {
            int j = RandomNumberGenerator.GetInt32(0, i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars);
    }
}

