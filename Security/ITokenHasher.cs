namespace VoiceReset.Functions.Security;

public interface ITokenHasher
{
    // Returns a formatted hash string: PBKDF2:<iterations>:<saltBase64>:<hashBase64>
    string Hash(string token);
    bool Verify(string token, string formattedHash);
}
