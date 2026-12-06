using Frosty.Toolkit.IO;

namespace Frosty.Toolkit.Tests.IO;

// ReSharper disable AccessToDisposedClosure
// Assertion delegates run synchronously before disposing captured accessors.

/// <summary>
///     Tests for <see cref="DataAccessor" /> reading, writing, and stream handling.
/// </summary>
[TestClass]
public sealed class DataAccessorTests
{
    /// <summary>
    ///     Verify that every string format round trips text with 1, 2, 3 and 4 byte UTF-8 chars.
    /// </summary>
    /// <remarks>A 4 byte char is 2 UTF-16 <see cref="char" />s, so its byte count is twice its length.</remarks>
    [TestMethod]
    [DataRow("Frosty Magic")]
    [DataRow("Magie givrée")]
    [DataRow("寒霜魔法")]
    [DataRow("❄ ❄️ 🧊🧊")]
    public void Strings_RoundTripNonAscii(string text)
    {
        using DataAccessor accessor = new(new MemoryStream());
        accessor.WriteNullTerminatedString(text);
        accessor.WriteSizedString(text);
        accessor.WriteFixedSizedString(text, 64);
        accessor.Position = 0;

        Assert.AreEqual(text, accessor.ReadNullTerminatedString());
        Assert.AreEqual(text, accessor.ReadSizedString());
        Assert.AreEqual(text, accessor.ReadFixedSizedString(64));
        Assert.AreEqual(accessor.Length, accessor.Position);
    }

    /// <summary>
    ///     Verify that single byte chars map bytes to Latin-1 and refuse chars that need more than one byte.
    /// </summary>
    [TestMethod]
    public void Latin1Char_IsOneBytePerChar()
    {
        using DataAccessor accessor = new(new MemoryStream());
        accessor.WriteLatin1Char('A');
        accessor.WriteLatin1Char('é');
        accessor.Position = 0;

        Assert.AreSequenceEqual<byte>([0x41, 0xE9], accessor.ReadBytes(2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => accessor.WriteLatin1Char('寒'));

        accessor.Position = 1;
        Assert.AreEqual('é', accessor.ReadLatin1Char());
    }

    /// <summary>
    ///     Verify that disposing leaves the underlying stream usable only when asked.
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Dispose_ClosesStreamUnlessLeftOpen(bool leaveOpen)
    {
        using MemoryStream inner = new();
        new DataAccessor(inner, leaveOpen).Dispose();

        Assert.AreEqual(leaveOpen, inner.CanRead);
    }

    /// <summary>
    ///     Verify that big endian guids keep the byte order Frostbite uses.
    /// </summary>
    [TestMethod]
    public void Guid_RoundTripsBothEndians()
    {
        Guid guid = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
        using DataAccessor accessor = new(new MemoryStream());
        accessor.WriteGuid(guid, Endian.Big);
        accessor.WriteGuid(guid);
        accessor.Position = 0;

        byte[] bigEndian = accessor.ReadBytes(16);
        accessor.Position = 0;

        Assert.AreEqual("00112233445566778899aabbccddeeff", Convert.ToHexStringLower(bigEndian));
        Assert.AreEqual(guid, accessor.ReadGuid(Endian.Big));
        Assert.AreEqual(guid, accessor.ReadGuid());
    }

    /// <summary>
    ///     Verify that copying with a count copies exactly that many bytes, and throws when fewer are left.
    /// </summary>
    [TestMethod]
    public void CopyTo_CopiesCountBytes()
    {
        using DataAccessor source = new(new MemoryStream([1, 2, 3, 4, 5]));
        using MemoryStream destination = new();
        using DataAccessor destinationAccessor = new(destination, true);

        source.Position = 1;
        source.CopyTo(destinationAccessor, 3);

        Assert.AreSequenceEqual<byte>([2, 3, 4], destination.ToArray());
        Assert.AreEqual(4, source.Position);
        Assert.ThrowsExactly<EndOfStreamException>(() => source.CopyTo(destinationAccessor, 2));
    }
}