using System.Buffers.Binary;

using Frosty.Toolkit.IO;
using Frosty.Toolkit.Riff;

namespace Frosty.Toolkit.Tests.Riff;

/// <summary>
///     Tests for <see cref="RiffReader" /> and <see cref="RiffWriter" /> container boundaries and padding.
/// </summary>
[TestClass]
public sealed class RiffTests
{
    [TestMethod]
    public void RoundTrip_EmbeddedInsideLargerStream_RespectsContainerBounds()
    {
        byte[] prefix = [0x11, 0x22, 0x33, 0x44, 0x55];
        byte[] suffix = [0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF];
        byte[] oddChunk = [1, 2, 3];
        byte[] evenChunk = [4, 5, 6, 7];

        // Pre-populate a stream larger than the RIFF payload so accessor.Length != RIFF end
        byte[] backing = new byte[prefix.Length + 64];
        prefix.CopyTo(backing, 0);

        using MemoryStream stream = new(backing);
        using DataAccessor accessor = new(stream, true);

        accessor.Position = prefix.Length;
        RiffWriter writer = new(accessor);
        writer.WriteHeader("TEST");
        writer.WriteChunk("ODD1", oddChunk);
        writer.WriteChunk("EVN2", evenChunk);
        writer.Fixup();

        long riffEnd = accessor.Position;
        accessor.Write(suffix);

        // Read back from the embedded offset
        accessor.Position = prefix.Length;
        RiffReader reader = new(accessor);
        reader.ReadHeader(out FourCc formType, out uint remaining);

        Assert.AreEqual((FourCc)"TEST", formType);
        Assert.AreEqual((uint)(riffEnd - prefix.Length - 12), remaining);
        Assert.IsFalse(reader.Eof);

        List<(FourCc Id, byte[] Data)> chunks = [];
        while (!reader.Eof)
        {
            reader.ReadNextChunk(ref remaining, (chunkAccessor, id, length) =>
                chunks.Add((id, chunkAccessor.ReadBytes((int)length))));
        }

        Assert.AreEqual(0u, remaining);
        Assert.AreEqual(riffEnd, accessor.Position);
        Assert.HasCount(2, chunks);
        Assert.AreEqual((FourCc)"ODD1", chunks[0].Id);
        Assert.AreSequenceEqual(oddChunk, chunks[0].Data);
        Assert.AreEqual((FourCc)"EVN2", chunks[1].Id);
        Assert.AreSequenceEqual(evenChunk, chunks[1].Data);
        Assert.AreSequenceEqual(suffix, accessor.ReadBytes(suffix.Length));
        Assert.ThrowsExactly<EndOfStreamException>(() => reader.ReadNextChunk(ref remaining, static (_, _, _) => { }));
    }

    [TestMethod]
    public void ReadNextChunk_AllowsMissingTrailingPadByteAtContainerEnd()
    {
        byte[] payload = [0x0A, 0x0B, 0x0C];
        byte[] buffer = new byte[12 + 8 + payload.Length];
        "RIFF"u8.CopyTo(buffer);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(4), (uint)(4 + 8 + payload.Length));
        "EBX\0"u8.CopyTo(buffer.AsSpan(8));
        "LAST"u8.CopyTo(buffer.AsSpan(12));
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(16), (uint)payload.Length);
        payload.CopyTo(buffer, 20);

        using DataAccessor accessor = new(new MemoryStream(buffer));
        RiffReader reader = new(accessor);
        reader.ReadHeader(out FourCc formType, out uint remaining);

        byte[]? readPayload = null;
        reader.ReadNextChunk(ref remaining, (chunkAccessor, id, length) =>
        {
            Assert.AreEqual((FourCc)"LAST", id);
            readPayload = chunkAccessor.ReadBytes((int)length);
        });

        Assert.AreEqual((FourCc)"EBX\0", formType);
        Assert.AreEqual(0u, remaining);
        Assert.IsTrue(reader.Eof);
        Assert.IsNotNull(readPayload);
        Assert.AreSequenceEqual(payload, readPayload);
    }

    [TestMethod]
    public void ReadHeader_EmptyContainer_SetsEof()
    {
        using MemoryStream stream = new();
        using DataAccessor accessor = new(stream, true);

        RiffWriter writer = new(accessor);
        // ReSharper disable once StringLiteralTypo
        writer.WriteHeader("EMPT");
        writer.Fixup();

        accessor.Position = 0;
        RiffReader reader = new(accessor);
        reader.ReadHeader(out FourCc formType, out uint remaining);

        // ReSharper disable once StringLiteralTypo
        Assert.AreEqual((FourCc)"EMPT", formType);
        Assert.AreEqual(0u, remaining);
        Assert.IsTrue(reader.Eof);
    }
}