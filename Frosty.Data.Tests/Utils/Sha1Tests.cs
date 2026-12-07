using System.Security.Cryptography;

using Frosty.Data.Utils;

namespace Frosty.Data.Tests.Utils;

/// <summary>
///     Tests for <see cref="Frosty.Data.Utils.Sha1" /> class to make sure it behaves as the old version and v1.
/// </summary>
[TestClass]
public sealed class Sha1Tests
{
    [TestMethod]
    public void HashData_MatchesKnownVectorAndRoundTrips()
    {
        const string expected = "a9993e364706816aba3e25717850c26c9cd0d89d";

        Sha1 hash = Sha1.HashData("abc"u8);

        Assert.AreEqual(expected, hash.ToString());
        // CA5350: Do Not Use Weak Cryptographic Algorithms
#pragma warning disable CA5350
        Assert.AreSequenceEqual(SHA1.HashData("abc"u8), hash.ToByteArray());
#pragma warning restore CA5350
        Assert.AreEqual(hash, new Sha1(expected));
        Assert.AreEqual(hash, new Sha1(expected.ToUpperInvariant()));
    }
}