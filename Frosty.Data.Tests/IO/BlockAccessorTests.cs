using Frosty.Data.IO;
using Frosty.Data.Utils;

namespace Frosty.Data.Tests.IO;

/// <summary>
///     Tests for the deprecated <see cref="BlockAccessor" /> until all callers are removed.
/// </summary>
// ReSharper disable AccessToDisposedClosure
// Assertion delegates run synchronously before disposing saved accessors
internal sealed class BlockAccessorTests
{
    /// <summary>
    ///     Verify that the in-memory string read of <see cref="BlockAccessor" /> matches the byte by byte one.
    /// </summary>
    [Test]
    public void BlockAccessor_ReadNullTerminatedString_MatchesDataAccessor()
    {
        using Block<byte> data = new("Frosty Magic ❄️\0Magie givrée ❄️\0寒霜魔法 ❄️🧊\0"u8);
        using BlockAccessor accessor = new(data, true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(accessor.ReadNullTerminatedString(), Is.EqualTo("Frosty Magic ❄️"));
            Assert.That(accessor.ReadNullTerminatedString(), Is.EqualTo("Magie givrée ❄️"));
            Assert.That(accessor.ReadNullTerminatedString(), Is.EqualTo("寒霜魔法 ❄️🧊"));
            Assert.Throws<EndOfStreamException>(() => accessor.ReadNullTerminatedString());
        }
    }

    /// <summary>
    ///     Verify that disposing more than once is harmless, and the block stays trimmed
    /// </summary>
    [Test]
    public void BlockAccessor_DisposeTwice_KeepsTrimmedBlock()
    {
        using Block<byte> block = new(0);
        BlockAccessor accessor = new(block, true);
        accessor.WriteInt32(46);
        accessor.Dispose();

        Assert.DoesNotThrow(accessor.Dispose);
        Assert.DoesNotThrow(accessor.Dispose);
        Assert.That(block.Size, Is.EqualTo(sizeof(int)));
    }
}