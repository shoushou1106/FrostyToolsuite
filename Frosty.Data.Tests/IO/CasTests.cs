using System.Buffers.Binary;
using System.Text;

using Frosty.Data.IO;
using Frosty.Data.IO.Compression;
using Frosty.Toolkit.IO;

namespace Frosty.Data.Tests.IO;

/// <summary>
///     Tests for <see cref="Cas" /> block decompression and the managed compression formats behind it.
/// </summary>
[TestClass]
public sealed class CasTests
{
    private static readonly byte[] Plain =
    [
        .. "Frostbite CAS Test. OH NO! The Zombies broke into the EA server room and ate them. Unfortunately that means the servers are currently down. Please try again later."u8
    ];

    // Large enough that Oodle compresses it instead of storing it
    private static readonly byte[] OodlePlain =
    [
        .. Enumerable.Range(0, 2048).SelectMany(static i => Encoding.UTF8.GetBytes(
            $"Frostbite CAS block {i}. The Zombies broke into the EA server room and ate them. Unfortunately that means the servers are currently down. Please try again later.\n"))
    ];

    private static byte[] CompressWithOodle(byte[] data, CompressionOptions options)
    {
        CompressionOodle oodle = new();
        int bounds;
        bool missingOodle = false;
        try
        {
            bounds = oodle.GetCompressBounds(data.Length, options);
        }
        catch (DllNotFoundException)
        {
            missingOodle = true;
            bounds = 0;
        }

        if (missingOodle)
        {
            Assert.Inconclusive("Skipping. Oodle is not downloaded to ThirdParty/ next to the tests");
        }

        byte[] compressed = new byte[bounds];
        return compressed[..oodle.Compress(data, compressed, options)];
    }

    private static byte[] CreateBlock(CompressionType type, int decompressedSize, ReadOnlySpan<byte> payload)
    {
        // flags (8) | decompressed size (24) | compression type (8) | magic 0x7 (4) | buffer size (20), big endian
        ulong packed = ((ulong)(uint)decompressedSize << 32) | ((ulong)(byte)type << 24) | (0x7UL << 20) |
                       (uint)payload.Length;

        byte[] block = new byte[sizeof(ulong) + payload.Length];
        BinaryPrimitives.WriteUInt64BigEndian(block, packed);
        payload.CopyTo(block.AsSpan(sizeof(ulong)));
        return block;
    }

    private static byte[] DecompressBlocks(int originalSize, params byte[][] blocks)
    {
        using DataAccessor accessor = new(new MemoryStream([.. blocks.SelectMany(static b => b)]));
        return Cas.DecompressData(accessor, originalSize);
    }

    /// <summary>
    ///     Verify that blocks produced by the reference zlib, Zstd, and LZ4 encoders decode correctly.
    /// </summary>
    /// <remarks>
    ///     The payloads are encoded <see cref="Plain" />.
    /// </remarks>
    [TestMethod]
    [DataRow(CompressionType.ZLib,
        "789c258c310ec2400c04bfb27ce0fe10211015412234740e317022674bb603caefb1a09ddd99bda9c75883b1edce18d8a3a03fe0d86f303c19576d6365c768fa6254094524de7570b6371b4cb58164026522a7567091bb5a2c92645e9351a03189ffccbfe62063dc163396c8d3a41f2938cd4c9e155b410faa82391356be168839cd")]
    [DataRow(CompressionType.Zstd,
        "28b52ffd20a3dd030042491b1a706bda406c71544a22a291c6c22d2f4131e843f9bfde25a0eabc28bfa67cc918e627d757bb3218dd03193f6aef998ec24fb3ead997d79af5a3be76ce262e0e61b4be66e6cc0b319d77e4d588c06fd6b897fc06e6627d5a1626fc46312029989018ad5ef10109f89b9655cc4103005a2558281b8c5b330a")]
    [DataRow(CompressionType.Lz4,
        "f36046726f7374626974652043415320546573742e204f48204e4f2120546865205a6f6d626965732062726f6b6520696e746f207468652045412073657276657220726f6f6d20616e6420617465207468656d2e20556e666f7274756e6174656c792074686174206d65616e73207468653700f01e73206172652063757272656e746c7920646f776e2e20506c656173652074727920616761696e206c617465722e")]
    public void DecompressData_ReadsReferenceEncoderOutput(CompressionType type, string payloadHex)
    {
        byte[] block = CreateBlock(type, Plain.Length, Convert.FromHexString(payloadHex));

        Assert.AreSequenceEqual(Plain, DecompressBlocks(Plain.Length, block));
    }

    /// <summary>
    ///     Verify that compressed and uncompressed blocks in a row are decompressed one after another.
    /// </summary>
    [TestMethod]
    public void DecompressData_ReadsSeveralBlocks()
    {
        CompressionLz4 format = new();
        byte[] compressed = new byte[format.GetCompressBounds(Plain.Length)];
        int compressedSize = format.Compress(Plain, compressed);
        byte[] block = CreateBlock(CompressionType.Lz4, Plain.Length, compressed.AsSpan(0, compressedSize));
        byte[] stored = CreateBlock(CompressionType.None, Plain.Length, Plain);

        Assert.AreSequenceEqual([.. Plain, .. Plain, .. Plain],
            DecompressBlocks(Plain.Length * 3, block, stored, block));
    }

    /// <summary>
    ///     Verify that each Oodle compressor shrinks and round-trips a CAS block, using the downloaded Oodle library.
    /// </summary>
    [TestMethod]
    [DataRow(CompressionType.OodleKraken, CompressionOptions.OodleKraken)]
    [DataRow(CompressionType.OodleSelkie, CompressionOptions.OodleSelkie)]
    [DataRow(CompressionType.OodleLeviathan, CompressionOptions.OodleLeviathan)]
    public void Compress_RoundTripsOodleThroughCasBlock(CompressionType type, CompressionOptions options)
    {
        byte[] compressed = CompressWithOodle(OodlePlain, options);
        byte[] block = CreateBlock(type, OodlePlain.Length, compressed);

        Assert.IsLessThan(OodlePlain.Length, compressed.Length);
        Assert.AreSequenceEqual(OodlePlain, DecompressBlocks(OodlePlain.Length, block));
    }

    /// <summary>
    ///     Verify that a truncated Oodle block is rejected instead of being read past its end.
    /// </summary>
    [TestMethod]
    public void DecompressData_RejectsTruncatedOodleBlock()
    {
        byte[] compressed = CompressWithOodle(OodlePlain, CompressionOptions.OodleKraken);
        byte[] block = CreateBlock(CompressionType.OodleKraken, OodlePlain.Length,
            compressed.AsSpan(0, compressed.Length / 2));

        Assert.ThrowsExactly<InvalidDataException>(() => DecompressBlocks(OodlePlain.Length, block));
    }

    /// <summary>
    ///     Verify that a block decompressing to fewer bytes than its header claims is rejected.
    /// </summary>
    [TestMethod]
    public void DecompressData_RejectsBlockShorterThanHeader()
    {
        byte[] block = CreateBlock(CompressionType.ZLib, Plain.Length + 1,
            Convert.FromHexString(
                "789c258c310ec2400c04bfb27ce0fe10211015412234740e317022674bb603caefb1a09ddd99bda9c75883b1edce18d8a3a03fe0d86f303c19576d6365c768fa6254094524de7570b6371b4cb58164026522a7567091bb5a2c92645e9351a03189ffccbfe62063dc163396c8d3a41f2938cd4c9e155b410faa82391356be168839cd"));

        Assert.ThrowsExactly<InvalidDataException>(() => DecompressBlocks(Plain.Length + 1, block));
    }
}