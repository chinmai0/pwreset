namespace VoiceReset.Functions.Security;

public interface IPasswordGenerator
{
    /// <summary>
    /// Generates a cryptographically secure random password.
    /// </summary>
    /// <param name="length">Length of the password (default: 16)</param>
    /// <returns>A strong random password</returns>
    string GeneratePassword(int length = 16);
}

