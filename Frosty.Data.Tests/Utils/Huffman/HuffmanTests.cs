using Frosty.Data.Utils.Huffman;
using Frosty.Toolkit.IO;

namespace Frosty.Data.Tests.Utils.Huffman;

[TestClass]
public sealed class HuffmanTests
{
    private static HuffmanDecoder CreateDecoderFromTree(IReadOnlyList<uint> encodingTree)
    {
        HuffmanDecoder decoder = new();

        using MemoryStream stream = new();
        using DataAccessor accessor = new(stream);

        foreach (uint value in encodingTree)
        {
            accessor.WriteUInt32(value);
        }

        accessor.Position = 0;

        decoder.ReadHuffmanTable(accessor, (uint)encodingTree.Count);

        return decoder;
    }

    private static void ReadEncodedData(HuffmanDecoder decoder, byte[] data, Endian? endian = null)
    {
        using MemoryStream stream = new();
        using DataAccessor accessor = new(stream);

        accessor.Write(data);
        accessor.Position = 0;

        if (endian.HasValue)
        {
            decoder.ReadOddSizedEncodedData(accessor, (uint)data.Length, endian.Value);
        }
        else
        {
            decoder.ReadOddSizedEncodedData(accessor, (uint)data.Length);
        }
    }

    /// <summary>
    ///     Tests the encoding and decoding of some test strings.
    ///     The argument source once encodes the strings with reusing existing entries,
    ///     and once without, leading to different result byte lengths.
    /// </summary>
    [TestMethod]
    [DataRow(false, 195, 25, Endian.Little)]
    [DataRow(false, 195, 28, Endian.Big)]
    [DataRow(true, 175, 22, Endian.Little)]
    [DataRow(true, 175, 24, Endian.Big)]
    public void EncodeThenDecode(bool compressResults, int encodedBitSize, int encodedByteSize,
        Endian endian)
    {
        string[] texts = ["These are ", "", "some ", "Test Texts", " for tests ", "some ", " these are"];

        HuffmanEncoder encoder = new();

        IReadOnlyList<uint> encodingTree = encoder.BuildHuffmanEncodingTree(texts);

        List<(int Identifier, string Text)> input =
        [
            .. texts.Select(static (text, index) => (index, text))
        ];

        // No padding here
        HuffmanEncodedTextArray<int> encodingResult = encoder.EncodeTexts(input, endian, compressResults, false);
        byte[]? encoded = encodingResult.EncodedTexts;
        Assert.IsNotNull(encoded);
        Assert.HasCount(encodedBitSize, encodingResult.EncodedTextsAsBoolList,
            "Encoded bit count does not match expected count");
        Assert.HasCount(encodedByteSize, encoded,
            "Encoded data-length does not match expected length");
        Assert.HasCount(texts.Length, encodingResult.EncodedTextPositions,
            "Encoded text position has different number of entries than the number of encoded texts!");

        HuffmanDecoder decoder = CreateDecoderFromTree(encodingTree);
        ReadEncodedData(decoder, encoded, endian);

        List<string> decoded =
        [
            .. encodingResult.EncodedTextPositions.Select(textId => decoder.ReadHuffmanEncodedString(textId.Position))
        ];

        // Assert that the texts can be decoded again
        Assert.HasCount(texts.Length, decoded,
            "Decoded number of texts does not match input number of texts!");
        Assert.AreSequenceEqual(texts, decoded,
            "Decoded texts do not match given texts to encode!");
    }

    [TestMethod]
    public void EncodeThenDecode_TextAsKey()
    {
        string[] texts =
        [
            "Some ", "more ", "Text that might be ", "stored together ", "or whatever ",
            "these are only ", "for test usage"
        ];

        HuffmanEncoder encoder = new();
        IReadOnlyList<uint> encodingTree = encoder.BuildHuffmanEncodingTree(texts);

        HuffmanEncodedTextArray<string> encodingResult =
            encoder.EncodeTexts([
                .. texts.Select(static text => (text, text))
            ], Endian.Little);

        byte[]? encoded = encodingResult.EncodedTexts;
        Assert.IsNotNull(encoded);

        HuffmanDecoder decoder = CreateDecoderFromTree(encodingTree);
        ReadEncodedData(decoder, encoded);

        Dictionary<string, int> lookupMap =
            encodingResult.EncodedTextPositions.ToDictionary(
                static t => t.Identifier, static t => t.Position);

        List<string> decoded =
        [
            .. texts.Select(text => decoder.ReadHuffmanEncodedString(lookupMap[text]))
        ];

        Assert.HasCount(texts.Length, decoded,
            "Decoded number of texts does not match input number of texts!");
        Assert.AreSequenceEqual(texts, decoded,
            "Decoded texts do not match given texts to encode!");
        Assert.AreEqual(0, encoded.Length % 4,
            "Encoded byte array is not divisible by 4 without rest!");
    }

    [TestMethod]
    public void EncodeThenDecode_WithPadding()
    {
        string[] texts =
        [
            "I'm a mog, half man, half dog", "I'm my own best friend!",
            "Oh yes, now they are small and cute and cuddly",
            " and next they suddenly have teeth",
            " and there is a thousand of them"
        ];

        HuffmanEncodingResult encodingResult = HuffmanEncoder.Encode(texts);
        byte[]? encoded = encodingResult.EncodedTexts;
        Assert.IsNotNull(encoded);

        HuffmanDecoder decoder = CreateDecoderFromTree(encodingResult.EncodingTree);
        ReadEncodedData(decoder, encoded);

        IReadOnlyDictionary<string, int> lookupMap = encodingResult.GetTextPositionsDictionary();

        List<string> decoded =
        [
            .. texts.Select(text => decoder.ReadHuffmanEncodedString(lookupMap[text]))
        ];

        Assert.HasCount(texts.Length, decoded,
            "Decoded number of texts does not match input number of texts!");
        Assert.AreSequenceEqual(texts, decoded,
            "Decoded texts do not match given texts to encode!");
        Assert.AreEqual(0, encoded.Length % 4,
            "Encoded byte array is not divisible by 4 without rest!");
    }

    [TestMethod]
    [DataRow(0, false, 0)]
    [DataRow(0, true, 0)]
    [DataRow(1, false, 1)]
    [DataRow(1, true, 4)]
    [DataRow(8, false, 1)]
    [DataRow(8, true, 4)]
    [DataRow(9, false, 2)]
    [DataRow(9, true, 4)]
    [DataRow(16, false, 2)]
    [DataRow(16, true, 4)]
    [DataRow(17, false, 3)]
    [DataRow(17, true, 4)]
    [DataRow(24, false, 3)]
    [DataRow(24, true, 4)]
    [DataRow(25, false, 4)]
    [DataRow(25, true, 4)]
    [DataRow(32, false, 4)]
    [DataRow(32, true, 4)]
    [DataRow(33, false, 5)]
    [DataRow(33, true, 8)]
    [DataRow(2400, false, 300)]
    [DataRow(2400, true, 300)]
    public void GetDataLengthInBytes_WithPadding(int bitSize, bool usePadding, int expected)
    {
        Assert.AreEqual(expected, HuffmanEncoder.GetDataLengthInBytes(bitSize, usePadding));
    }

    // ReSharper disable StringLiteralTypo
    [TestMethod]
    [DataRow("TestData/Huffman/OriginalHuffman.bin", Endian.Big,
        "win32/content/common/configs/bundles/careermodestory_sba")]
    [DataRow("TestData/Huffman/NewHuffman.bin", Endian.Little,
        "win32/content/cinematic/scenes/livinghubs/f22_pap_lh_ll/f22_pap_lh_ll_set_sublevel")]
    // ReSharper enable StringLiteralTypo
    public void TestReadFirstEntryFromFile(string testFilePath, Endian endian, string expected)
    {
        using Stream stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, testFilePath));

        // Same for both test files
        const uint textLengthInBytes = 300;

        HuffmanDecoder decoder = new();
        using (DataAccessor accessor = new(stream))
        {
            // New Huffman was created when writing the string data ignored endianness and always used little endian.
            decoder.ReadOddSizedEncodedData(accessor, textLengthInBytes, endian);

            accessor.Position = textLengthInBytes;

            uint numberOfTreeNodes = (uint)(accessor.Length - accessor.Position) / 4;

            // Both test files were created with big endian as setting.
            decoder.ReadHuffmanTable(accessor, numberOfTreeNodes, Endian.Big);
        }

        Assert.AreEqual(expected, decoder.ReadHuffmanEncodedString(0));
    }
}