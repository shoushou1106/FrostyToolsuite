using System.Security.Cryptography;

using Frosty.Toolkit.Diagnostics;
using Frosty.Toolkit.IO;

namespace Frosty.Data.Utils;

/// <summary>
///     <see cref="Sha1" /> read and write extensions for <see cref="DataAccessor" /> and <see cref="MemoryReader" />.
/// </summary>
public static class Sha1Extensions
{
    extension(DataAccessor accessor)
    {
        public Sha1 ReadSha1()
        {
            ArgumentNullException.ThrowIfNull(accessor);

            Span<byte> buffer = stackalloc byte[SHA1.HashSizeInBytes];
            accessor.ReadExactly(buffer);

            return new Sha1(buffer);
        }

        public void WriteSha1(Sha1 value)
        {
            ArgumentNullException.ThrowIfNull(accessor);

            Span<byte> buffer = stackalloc byte[SHA1.HashSizeInBytes];
            value.TryWriteBytes(buffer);

            accessor.Write(buffer);
        }
    }

    extension(MemoryReader reader)
    {
        public Sha1 ReadSha1()
        {
            ArgumentNullException.ThrowIfNull(reader);

            Span<byte> buffer = stackalloc byte[SHA1.HashSizeInBytes];
            reader.ReadExactly(buffer);

            return new Sha1(buffer);
        }
    }
}