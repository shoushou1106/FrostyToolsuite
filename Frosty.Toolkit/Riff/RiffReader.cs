using System.Globalization;

using Frosty.Toolkit.IO;

namespace Frosty.Toolkit.Riff;

/// <summary>
///     Reads a RIFF file chunk by chunk.
/// </summary>
/// <remarks>
///     Only the little-endian <c>RIFF</c> form is supported. Frosty 1.0.7 rejects <c>RIFX</c> too.
///     TODO: Implement full standard RIFF support (nested LIST sub chunks and big endian RIFX)
/// </remarks>
public sealed class RiffReader(DataAccessor accessor)
{
    private const uint ChunkHeaderSize = sizeof(uint) * 2;
    private long _endPos = -1;

    public bool Eof { get; private set; }

    /// <summary>
    ///     Reads the 12-byte RIFF container header and sets <paramref name="size" /> to the remaining chunk bytes.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     The data does not start with <c>RIFF</c>, or the container size is smaller than the 4-byte form type.
    /// </exception>
    public void ReadHeader(out FourCc fileFourCc, out uint size)
    {
        long startPos = accessor.Position;
        FourCc fourCc = accessor.ReadUInt32();

        if (fourCc != "RIFF")
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture, $"Not a RIFF file, the magic is \"{fourCc}\"."));
        }

        uint headerSize = accessor.ReadUInt32();
        if (headerSize < sizeof(uint))
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture, $"RIFF container size {headerSize} is too small."));
        }

        fileFourCc = accessor.ReadUInt32();
        size = headerSize - sizeof(uint);
        _endPos = startPos + ChunkHeaderSize + headerSize;
        Eof = size == 0 || accessor.Position >= accessor.Length;
    }

    public void ReadNextChunk(ref uint size, Action<DataAccessor, FourCc, uint> processChunkFunc)
    {
        ArgumentNullException.ThrowIfNull(processChunkFunc);

        if (_endPos < 0)
        {
            throw new InvalidOperationException("ReadHeader must be called before reading chunks.");
        }

        if (Eof)
        {
            throw new EndOfStreamException();
        }

        long chunkHeaderStart = accessor.Position;
        if (chunkHeaderStart + ChunkHeaderSize > _endPos)
        {
            throw new InvalidDataException("RIFF chunk header extends past the end of the container.");
        }

        FourCc fourCc = accessor.ReadUInt32();

        uint subSize = accessor.ReadUInt32();
        long curPos = accessor.Position;
        long payloadEnd = curPos + subSize;
        if (payloadEnd > _endPos)
        {
            throw new InvalidDataException(
                string.Create(CultureInfo.InvariantCulture,
                    $"RIFF chunk \"{fourCc}\" ({subSize} bytes) extends past the end of the container."));
        }

        uint pad = subSize % 2;
        // Allows a missing pad byte after the last chunk
        long nextPos = payloadEnd + pad <= _endPos
                       && payloadEnd + pad <= accessor.Length
            ? payloadEnd + pad
            : payloadEnd;

        ulong consumed = (ulong)(nextPos - chunkHeaderStart);
        size = consumed >= size ? 0 : (uint)(size - consumed);

        processChunkFunc(accessor, fourCc, subSize);

        accessor.Position = nextPos;

        if (accessor.Position >= _endPos
            || accessor.Position >= accessor.Length
            || size == 0)
        {
            Eof = true;
        }
    }
}