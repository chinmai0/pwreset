using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace VoiceReset.Functions.Security;

public sealed class AesPasswordEncryptor : IPasswordEncryptor
{
    private readonly byte[] _key;
    private const int NonceSize = 12; // 96 bits for AES-GCM
    private const int TagSize = 16;   // 128 bits authentication tag

    public AesPasswordEncryptor(IConfiguration cfg)
    {
        // Get encryption key from configuration
        // In production, this should come from Azure Key Vault
        var keyBase64 = cfg["PASSWORD_ENCRYPTION_KEY"];
        
        if (string.IsNullOrWhiteSpace(keyBase64))
        {
            throw new InvalidOperationException(
                "PASSWORD_ENCRYPTION_KEY is required. Generate one with: " +
                "[Convert]::ToBase64String((1..32 | ForEach-Object { Get-Random -Minimum 0 -Maximum 256 }))");
        }

        try
        {
            _key = Convert.FromBase64String(keyBase64);
            if (_key.Length != 32) // 256 bits
                throw new InvalidOperationException("PASSWORD_ENCRYPTION_KEY must be 32 bytes (256 bits)");
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("PASSWORD_ENCRYPTION_KEY must be a valid base64 string");
        }
    }

    public string Encrypt(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
            throw new ArgumentException("Plaintext cannot be empty", nameof(plaintext));

        using var aesGcm = new AesGcm(_key, TagSize);
        
        // Generate random nonce (IV)
        var nonce = new byte[NonceSize];
        RandomNumberGenerator.Fill(nonce);

        // Convert plaintext to bytes
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        
        // Prepare buffers
        var ciphertext = new byte[plaintextBytes.Length];
        var tag = new byte[TagSize];

        // Encrypt
        aesGcm.Encrypt(nonce, plaintextBytes, ciphertext, tag);

        // Format: AES256:{nonce_base64}:{ciphertext_base64}:{tag_base64}
        return $"AES256:{Convert.ToBase64String(nonce)}:{Convert.ToBase64String(ciphertext)}:{Convert.ToBase64String(tag)}";
    }

    public string Decrypt(string encrypted)
    {
        if (string.IsNullOrWhiteSpace(encrypted))
            throw new ArgumentException("Encrypted string cannot be empty", nameof(encrypted));

        try
        {
            // Parse format: AES256:{nonce_base64}:{ciphertext_base64}:{tag_base64}
            var parts = encrypted.Split(':');
            if (parts.Length != 4 || parts[0] != "AES256")
                throw new FormatException("Invalid encrypted format");

            var nonce = Convert.FromBase64String(parts[1]);
            var ciphertext = Convert.FromBase64String(parts[2]);
            var tag = Convert.FromBase64String(parts[3]);

            using var aesGcm = new AesGcm(_key, TagSize);
            
            // Prepare plaintext buffer
            var plaintext = new byte[ciphertext.Length];

            // Decrypt
            aesGcm.Decrypt(nonce, ciphertext, tag, plaintext);

            return Encoding.UTF8.GetString(plaintext);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            throw new CryptographicException("Failed to decrypt password. Key may be incorrect or data corrupted.", ex);
        }
    }
}

