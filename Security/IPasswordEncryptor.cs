namespace VoiceReset.Functions.Security;

public interface IPasswordEncryptor
{
    /// <summary>
    /// Encrypts a password for secure storage.
    /// </summary>
    /// <param name="plaintext">The password to encrypt</param>
    /// <returns>Encrypted string in format: AES256:{iv_base64}:{ciphertext_base64}:{tag_base64}</returns>
    string Encrypt(string plaintext);

    /// <summary>
    /// Decrypts a previously encrypted password.
    /// </summary>
    /// <param name="encrypted">The encrypted string from Encrypt()</param>
    /// <returns>The original plaintext password</returns>
    string Decrypt(string encrypted);
}

