using System.Runtime.InteropServices;

using Frosty.Data.Utils;

namespace Frosty.Data.Tests.Utils;

// Assertion delegates run synchronously before disposing captured blocks.

// Temporary, will go away with Block and BlockAccessor.
// FrostyTempBlockIsDeprecated: Block<T> will be removed.
#pragma warning disable FrostyTempBlockIsDeprecated
// CA1861: Avoid constant arrays as arguments
#pragma warning disable CA1861
// Code inspection: Access to disposed captured variable
// ReSharper disable AccessToDisposedClosure
/// <summary>
///     Tests for <see cref="Frosty.Data.Utils.Block{T}" /> class to make sure it behaves as the old version.
/// </summary>
[TestClass]
public sealed class BlockTests
{
    /// <summary>
    ///     Create sequence looks like this: [0, 1, 2, 3, ..., inSize - 1]
    /// </summary>
    private static Block<int> CreateSequence(int inSize)
    {
        Block<int> block = new(inSize);
        for (int i = 0; i < inSize; i++)
        {
            block[i] = i;
        }

        return block;
    }

    /// <summary>
    ///     Verify that views created from a block share memory with each other.
    /// </summary>
    [TestMethod]
    public void Views_ShareMemoryWithSource()
    {
        // [0, 1, 2, 3, 4, 5, 6, 7]
        using Block<int> source = CreateSequence(8);
        // 0, 1, [2, 3, 4, 5, 6, 7]
        source.Shift(2);

        // 0, 1, [2, 3, 4], 5, 6, 7
        using Block<int> fromShift = new(source, 3);
        // 0, 1, 2, 3, 4, 5, [6, 7]
        using Block<int> fromBase = new(source, 6, 2);

        // ReSharper disable once GrammarMistakeInComment
        // 0, 1,  2, 3, 4, 5, 6,  7
        // Modify item 2 to -1
        fromShift[0] = -1;
        // Modify item 7 to -2
        fromBase[1] = -2;
        // 0, 1, -1, 3, 4, 5, 6, -2

        Assert.AreSequenceEqual([-1, 3, 4], fromShift.ToArray());
        Assert.AreSequenceEqual([-1, 3, 4, 5, 6, -2], source.ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new Block<int>(source, 7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new Block<int>(source, 7, 2));
    }

    /// <summary>
    ///     Verify that shifting a block moves the window within bounds. Throws exceptions when out of bounds.
    /// </summary>
    [TestMethod]
    public void Shift_MovesWindowWithinBounds()
    {
        using Block<int> block = CreateSequence(4);

        // Shift the block and test
        block.Shift(3);
        Assert.AreEqual(1, block.Size);
        Assert.AreEqual(3, block[0]);
        Assert.AreSequenceEqual([1, 2, 3], [.. block.ToReadOnlySpan(-2)]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => block.Shift(-4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => block.Shift(2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = block[1]);

        // Reset the block and test
        block.ResetShift();
        Assert.AreEqual(4, block.Size);
    }

    /// <summary>
    ///     Verify that ToBlock{TOther} reinterprets a shifted window in place.
    /// </summary>
    [TestMethod]
    public void ToBlock_ReinterpretsShiftedWindowInPlace()
    {
        using Block<int> block = CreateSequence(3);
        block[1] = 0x01020304;
        block.Shift(1);

        using Block<byte> bytes = block.ToBlock<byte>();
        Assert.AreSequenceEqual([.. MemoryMarshal.AsBytes(block.ToReadOnlySpan())], bytes.ToArray());

        bytes.Clear();
        Assert.AreSequenceEqual([0, 0], block.ToArray());
    }

    /// <summary>
    ///     Verify that resizing a block keeps data, zeroes growth, and create new memory.
    /// </summary>
    [TestMethod]
    public void Resize_KeepsDataZeroesGrowthAndDetachesViews()
    {
        // 0, 1, 2, 3
        using Block<int> block = CreateSequence(4);
        using Block<int> view = new(block, 4);

        block.Resize(6);
        view[0] = -1;

        Assert.AreSequenceEqual([0, 1, 2, 3, 0, 0], block.ToArray());
        Assert.AreEqual(-1, view[0]);

        block.Resize(2);
        Assert.AreSequenceEqual([0, 1], block.ToArray());
    }

    /// <summary>
    ///     Verify that resizing keeps the shift, rejects a size below it, and allows an empty block.
    /// </summary>
    [TestMethod]
    public void Resize_KeepsShiftAndAllowsEmpty()
    {
        // 0, 1, 2, 3
        using Block<int> block = CreateSequence(4);
        block.Shift(2);

        block.Resize(3);
        Assert.AreEqual(2, block.ShiftAmount);
        Assert.AreSequenceEqual([2], block.ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => block.Resize(1));

        block.ResetShift();
        block.Resize(0);
        Assert.AreEqual(0, block.Size);
    }

    /// <summary>
    ///     Verify that ToStream returns a stream that spans the whole block, support shifting.
    /// </summary>
    [TestMethod]
    public void ToStream_SpansWholeBlockFromShiftWithFixedCapacity()
    {
        using Block<ushort> block = new(4);
        block.Shift(1);

        using Stream stream = block.ToStream();
        Assert.AreEqual(8, stream.Length);
        Assert.AreEqual(2, stream.Position);

        stream.Write([0xFF, 0xFF]);
        Assert.AreEqual(ushort.MaxValue, block[0]);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Write(new byte[7]));
    }

    [TestMethod]
    [DataRow(new byte[] { 0x61, 0x62, 0x63, 0x00, 0x64 }, "abc")]
    [DataRow(new byte[] { 0x61, 0x62, 0x63 }, "abc")]
    public void ExplicitString_StopsAtTerminatorOrBlockEnd(byte[] inData, string inExpected)
    {
        using Block<byte> block = new(inData);
        Assert.AreEqual(inExpected, (string)block);
    }

    [TestMethod]
    public void CopyTo_CopiesFromShiftedWindow()
    {
        using Block<int> source = CreateSequence(5);
        using Block<int> dest = new(3);
        source.Shift(2);

        source.CopyTo(dest, 2);

        Assert.AreSequenceEqual([2, 3, 0], dest.ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => source.CopyTo(dest, 4));
    }

    /// <summary>
    ///     Verify that disposing block does not invalidate views created from it (shared memory).
    /// </summary>
    [TestMethod]
    public void Dispose_LeavesViewsUsable()
    {
        Block<int> block = CreateSequence(3);
        using Block<int> view = new(block, 3);

        block.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = block[0]);
        Assert.ThrowsExactly<ObjectDisposedException>(block.ToStream);
        Assert.AreSequenceEqual([0, 1, 2], view.ToArray());
    }
}