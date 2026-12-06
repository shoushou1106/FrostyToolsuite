using Frosty.Toolkit.IO;

namespace Frosty.Toolkit.Tests.IO;

/// <summary>
///     Tests for <see cref="FourCc" /> string conversion.
/// </summary>
[TestClass]
public sealed class FourCcTests
{
    /// <summary>
    ///     Verify that a FourCC with bytes above 0x7F survives the trip to a string and back.
    /// </summary>
    [TestMethod]
    [DataRow(0x46464952u, "RIFF")]
    [DataRow(0xFF80A900u, "\0\u00A9\u0080\u00FF")]
    [DataRow(0x00000000u, "\0\0\0\0")]
    public void String_RoundTripsEveryByte(uint value, string expectedText)
    {
        string text = FourCc.FromFourCc(value);

        Assert.AreEqual(expectedText, text);
        Assert.AreEqual(expectedText, FourCc.FromUInt32(value).ToString());
        Assert.AreEqual(value, FourCc.ToFourCc(text).ToUInt32());
    }

    /// <summary>
    ///     Verify that non-four-bytes strings are rejected instead of being truncated.
    /// </summary>
    [TestMethod]
    // ReSharper disable StringLiteralTypo
    [DataRow("RIP")]
    [DataRow("RIPEA")]
    [DataRow("RIĀF")]
    // ReSharper restore StringLiteralTypo
    public void ToFourCc_RejectsInvalid(string text)
    {
        Assert.ThrowsExactly<ArgumentException>(() => FourCc.ToFourCc(text));
    }
}