using InsuHub.Application.Security;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace InsuHub.Infrastructure.Persistence;

public sealed class EncryptedStringConverter : ValueConverter<string?, string?>
{
    public EncryptedStringConverter(IEncryptionService encryption)
        : base(
            value => value == null ? null : (encryption.IsEncrypted(value) ? value : encryption.Encrypt(value)),
            value => value == null ? null : (encryption.IsEncrypted(value) ? encryption.Decrypt(value) : value))
    {
    }

    public static EncryptedStringConverter Create(IEncryptionService encryption) => new(encryption);
}

/// <summary>
/// Non-nullable variant for required string columns.
/// </summary>
public sealed class EncryptedNonNullableStringConverter : ValueConverter<string, string>
{
    public EncryptedNonNullableStringConverter(IEncryptionService encryption)
        : base(
            value => value == null ? string.Empty : (encryption.IsEncrypted(value) ? value : encryption.Encrypt(value)),
            value => value == null ? string.Empty : (encryption.IsEncrypted(value) ? encryption.Decrypt(value) : value))
    {
    }

    public static EncryptedNonNullableStringConverter Create(IEncryptionService encryption) => new(encryption);
}
