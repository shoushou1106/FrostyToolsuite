using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

using Frosty.Toolkit.Diagnostics;

namespace Frosty.Toolkit.Tests.Diagnostics;

/// <summary>
///     Tests for <see cref="MemoryReader" />, reading the test process's own memory (no extra rights needed).
/// </summary>
[TestClass]
public sealed class MemoryReaderTests
{
    /// <summary>
    ///     Verify that the platform interop reads back exactly what is in memory.
    /// </summary>
    [TestMethod]
    [OSCondition(OperatingSystems.Windows | OperatingSystems.Linux)]
    public void ReadExactly_ReadsOwnProcessMemory()
    {
        byte[] expected = GC.AllocateArray<byte>(64, true);
        RandomNumberGenerator.Fill(expected);

        using Process process = Process.GetCurrentProcess();
        using MemoryReader reader = new(process);
        long address = Marshal.UnsafeAddrOfPinnedArrayElement(expected, 0);
        reader.Position = address;

        byte[] actual = new byte[expected.Length];
        reader.ReadExactly(actual);

        Assert.AreSequenceEqual(expected, actual);
        Assert.AreEqual(address + expected.Length, reader.Position);
    }
}