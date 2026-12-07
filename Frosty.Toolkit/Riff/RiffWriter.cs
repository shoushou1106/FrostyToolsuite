using Frosty.Toolkit.IO;

namespace Frosty.Toolkit.Riff;

/// <summary>
///     Writes a RIFF file chunk by chunk, then <see cref="Fixup" /> writes the size into the header.
///     TODO: Implement full standard RIFF support (nested LIST sub chunks and big endian RIFX)
/// </summary>
public sealed class RiffWriter(DataAccessor accessor)
{
    private long _startPos = -1;

    public void WriteHeader(FourCc fileFourCc)
    {
        _startPos = accessor.Position;

        FourCc riff = "RIFF";
        accessor.WriteUInt32(riff);

        // Fixup after all chunks are written
        accessor.WriteUInt32(0xdeadbeef);

        accessor.WriteUInt32(fileFourCc);
    }

    public void WriteChunk(FourCc fourCc, ReadOnlySpan<byte> data)
    {
        accessor.WriteUInt32(fourCc);
        accessor.WriteInt32(data.Length);
        accessor.Write(data);

        // Written instead of skipped, so the last chunk keeps its pad byte too
        if (data.Length % 2 != 0)
        {
            accessor.WriteByte(0);
        }
    }

    public void Fixup()
    {
        if (_startPos < 0)
        {
            throw new InvalidOperationException("WriteHeader must be called before Fixup.");
        }

        long endPos = accessor.Position;
        long sizeOffset = _startPos + sizeof(uint);
        long contentStart = sizeOffset + sizeof(uint);

        accessor.Position = sizeOffset;
        accessor.WriteUInt32(checked((uint)(endPos - contentStart)));
        accessor.Position = endPos;
    }
}