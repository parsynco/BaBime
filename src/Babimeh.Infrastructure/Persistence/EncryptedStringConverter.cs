using Babimeh.Application.Security;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Babimeh.Infrastructure.Persistence;

public sealed class EncryptedStringConverter : ValueConverter<string?, string?>
{
    public EncryptedStringConverter(IEncryptionService encryption)
        : base(
            value => value == null ? null : encryption.Encrypt(value),
            value => value == null ? null : (encryption.IsEncrypted(value) ? encryption.Decrypt(value) : value))
    {
    }

    public static EncryptedStringConverter Create(IEncryptionService encryption) => new(encryption);
}
