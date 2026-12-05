using System.Security.Cryptography;
using System.Text;
using InsuHub.Application.Security;
using InsuHub.Infrastructure.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace InsuHub.Api.IntegrationTests;

public sealed class EncryptionServiceTests
{
    private const string Key = "1r5GaggQF+NCv7Zn/DJkMVSX7qziSUwP9vvFrzKGiHE=";

    [Fact]
    public void StringRoundTrip()
    {
        var service = Create();
        const string plain = "شماره ملی: 1234567890";
        var cipher = service.Encrypt(plain);
        Assert.True(service.IsEncrypted(cipher));
        Assert.NotEqual(plain, cipher);
        Assert.Equal(plain, service.Decrypt(cipher));
    }

    [Fact]
    public void BytesRoundTrip()
    {
        var service = Create();
        var plain = Encoding.UTF8.GetBytes("sensitive");
        var cipher = service.Encrypt(plain);
        Assert.Equal(plain, service.Decrypt(cipher));
    }

    [Fact]
    public void ObjectRoundTrip()
    {
        var service = Create();
        var value = new Sample { Name = "Ali", NationalId = "1234567890" };
        var cipher = service.EncryptObject(value);
        var restored = service.DecryptObject<Sample>(cipher);
        Assert.Equal(value.Name, restored.Name);
        Assert.Equal(value.NationalId, restored.NationalId);
    }

    [Fact]
    public void TamperedCiphertextThrows()
    {
        var service = Create();
        var cipher = service.Encrypt("hello");
        var bytes = Convert.FromBase64String(cipher[AesGcmEncryptionService.PayloadPrefix.Length..]);
        bytes[^1] ^= 0xFF;
        var tampered = AesGcmEncryptionService.PayloadPrefix + Convert.ToBase64String(bytes);
        Assert.ThrowsAny<CryptographicException>(() => service.Decrypt(tampered));
    }

    [Fact]
    public void RotatedKeyCanDecryptOldPayload()
    {
        var oldKey = Key;
        var newKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());
        var oldService = Create(oldKey);
        var cipher = oldService.Encrypt("legacy");

        var rotated = Create(newKey, new[] { oldKey });
        Assert.Equal("legacy", rotated.Decrypt(cipher));
    }

    [Fact]
    public void WrongKeyThrows()
    {
        var a = Create(Key);
        var b = Create(Convert.ToBase64String(Enumerable.Range(2, 32).Select(i => (byte)i).ToArray()));
        var cipher = a.Encrypt("secret");
        Assert.ThrowsAny<CryptographicException>(() => b.Decrypt(cipher));
    }

    private static AesGcmEncryptionService Create(string? key = null, string[]? previous = null)
    {
        var options = Options.Create(new EncryptionOptions
        {
            Key = key ?? Key,
            PreviousKeys = previous ?? [],
        });
        return new AesGcmEncryptionService(options, NullLogger<AesGcmEncryptionService>.Instance);
    }

    private sealed class Sample
    {
        public string Name { get; set; } = string.Empty;
        public string NationalId { get; set; } = string.Empty;
    }
}


