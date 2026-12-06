using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

using Frosty.Data.Utils;

using Microsoft.Win32.SafeHandles;

namespace Frosty.Toolkit.Diagnostics;

/// <summary>
///     Reads the memory of another process.
///     <c>ReadProcessMemory</c> on Windows,
///     <c>/proc/&lt;pid&gt;/mem</c> on Linux.
///     Both need the same rights as attaching a debugger to that process.
/// </summary>
public sealed partial class MemoryReader : IDisposable
{
    private const int ScanChunkSize = 16 * 1024 * 1024;

    private readonly Process _process;

    // Linux only, lazy load.
    private SafeFileHandle? _memoryHandle;

    public MemoryReader(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        _process = process;
    }

    public long Position { get; set; }

    public void Dispose()
    {
        _memoryHandle?.Dispose();
    }

    // ReSharper disable once MemberCanBePrivate.Global
    public void Pad(int alignment)
    {
        if (Position % alignment != 0)
        {
            Position += alignment - (Position % alignment);
        }
    }

    public byte ReadByte()
    {
        Span<byte> buffer = stackalloc byte[sizeof(byte)];
        ReadExactly(buffer);
        return buffer[0];
    }

    public short ReadInt16(bool pad = true)
    {
        if (pad)
        {
            Pad(sizeof(short));
        }

        Span<byte> buffer = stackalloc byte[sizeof(short)];
        ReadExactly(buffer);

        return BinaryPrimitives.ReadInt16LittleEndian(buffer);
    }

    public ushort ReadUInt16(bool pad = true)
    {
        return (ushort)ReadInt16(pad);
    }

    public int ReadInt32(bool pad = true)
    {
        if (pad)
        {
            Pad(sizeof(int));
        }

        Span<byte> buffer = stackalloc byte[sizeof(int)];
        ReadExactly(buffer);

        return BinaryPrimitives.ReadInt32LittleEndian(buffer);
    }

    public uint ReadUInt32(bool pad = true)
    {
        return (uint)ReadInt32(pad);
    }

    public long ReadInt64(bool pad = true)
    {
        if (pad)
        {
            Pad(sizeof(long));
        }

        Span<byte> buffer = stackalloc byte[sizeof(long)];
        ReadExactly(buffer);

        return BinaryPrimitives.ReadInt64LittleEndian(buffer);
    }

    public ulong ReadUInt64(bool pad = true)
    {
        return (ulong)ReadInt64(pad);
    }

    public float ReadSingle(bool pad = true)
    {
        if (pad)
        {
            Pad(sizeof(float));
        }

        Span<byte> buffer = stackalloc byte[sizeof(float)];
        ReadExactly(buffer);

        return BinaryPrimitives.ReadSingleLittleEndian(buffer);
    }

    public double ReadDouble(bool pad = true)
    {
        if (pad)
        {
            Pad(sizeof(double));
        }

        Span<byte> buffer = stackalloc byte[sizeof(double)];
        ReadExactly(buffer);

        return BinaryPrimitives.ReadDoubleLittleEndian(buffer);
    }

    public Guid ReadGuid(bool pad = true)
    {
        if (pad)
        {
            Pad(4);
        }

        Span<byte> buffer = stackalloc byte[Unsafe.SizeOf<Guid>()];
        ReadExactly(buffer);

        return new Guid(buffer);
    }

    public Sha1 ReadSha1()
    {
        Span<byte> buffer = stackalloc byte[Unsafe.SizeOf<Sha1>()];
        ReadExactly(buffer);

        return new Sha1(buffer);
    }

    /// <summary>
    ///     Reads a pointer to a null-terminated string and the string it points to.
    /// </summary>
    /// <remarks><b>Encoding:</b> UTF-8 (all languages).</remarks>
    public string ReadUtf8StringFromPointer(bool pad = true)
    {
        long offset = ReadInt64(pad);
        if (offset == 0)
        {
            return string.Empty;
        }

        long orig = Position;
        Position = offset;

        List<byte> bytes = [];
        for (byte b = ReadByte(); b != 0; b = ReadByte())
        {
            bytes.Add(b);
        }

        Position = orig;
        return Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(bytes));
    }

    public void ReadExactly(Span<byte> buffer)
    {
        int bytesRead = ReadMemory((nint)Position, buffer);
        if (bytesRead != buffer.Length)
        {
            throw new EndOfStreamException();
        }

        Position += bytesRead;
    }

    public nint ScanPattern(string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);

        string[] parts = pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return nint.Zero;
        }

        byte[] patternBytes = new byte[parts.Length];
        bool[] isWildcard = new bool[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            isWildcard[i] = parts[i].Contains('?', StringComparison.Ordinal);
            patternBytes[i] = isWildcard[i]
                ? (byte)0
                : byte.Parse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        nuint overlap = (nuint)(patternBytes.Length - 1);
        byte[] buffer = [];
        foreach ((nint regionAddress, nuint regionSize) in GetRegions())
        {
            if (regionSize < (nuint)patternBytes.Length)
            {
                continue;
            }

            nuint offset = 0;
            while (offset < regionSize)
            {
                nuint remaining = regionSize - offset;
                int toRead = (int)nuint.Min(remaining, ScanChunkSize);
                if (buffer.Length < toRead)
                {
                    buffer = GC.AllocateUninitializedArray<byte>(toRead);
                }

                nint chunkAddress = regionAddress + (nint)offset;
                int bytesRead = ReadMemory(chunkAddress, buffer.AsSpan(0, toRead));
                if (bytesRead < patternBytes.Length)
                {
                    break;
                }

                int index = IndexOfPattern(buffer.AsSpan(0, bytesRead), patternBytes, isWildcard);
                if (index != -1)
                {
                    return chunkAddress + index;
                }

                if ((nuint)bytesRead >= remaining)
                {
                    break;
                }

                offset += (nuint)bytesRead - overlap;
            }
        }

        return nint.Zero;
    }

    private static int IndexOfPattern(ReadOnlySpan<byte> buffer,
        ReadOnlySpan<byte> pattern, ReadOnlySpan<bool> isWildcard)
    {
        for (int i = 0; i <= buffer.Length - pattern.Length; i++)
        {
            int x = 0;
            while (x < pattern.Length && (isWildcard[x] || buffer[i + x] == pattern[x]))
            {
                x++;
            }

            if (x == pattern.Length)
            {
                return i;
            }
        }

        return -1;
    }

    private IEnumerable<(nint Address, nuint Size)> GetRegions()
    {
        if (OperatingSystem.IsWindows())
        {
            nint currentAddress = _process.MainModule?.BaseAddress ?? 0;

            while (true)
            {
                if (NativeMethods.VirtualQueryEx(_process.SafeHandle, currentAddress,
                        out MemoryBasicInformation64 region, (nuint)Unsafe.SizeOf<MemoryBasicInformation64>()) == 0)
                {
                    int error = Marshal.GetLastPInvokeError();
                    if (error == ErrorInvalidParameter)
                    {
                        break;
                    }

                    throw new Win32Exception(error);
                }

                if (region.State.HasFlag(AllocationType.Commit) &&
                    region.Protect != ProtectionType.NoAccess &&
                    !region.Protect.HasFlag(ProtectionType.Guard))
                {
                    yield return (currentAddress, region.RegionSize);
                }

                currentAddress = (nint)region.BaseAddress + (nint)region.RegionSize;
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            foreach (string region in File.ReadLines(
                         string.Create(CultureInfo.InvariantCulture, $"/proc/{_process.Id}/maps")))
            {
                string[] columns = region.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string range = columns[0];
                int separator = range.IndexOf('-', StringComparison.Ordinal);
                nuint start = nuint.Parse(range.AsSpan(0, separator), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);
                nuint end = nuint.Parse(range.AsSpan(separator + 1), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture);

                string permissions = columns[1];
                if (permissions[0] == '-'
                    // || permissions[1] == '-'
                    || permissions[2] != 'x')
                {
                    continue;
                }

                yield return ((nint)start, end - start);
            }
        }
        else
        {
            throw new PlatformNotSupportedException("MemoryReader only supports Windows or Linux right now.");
        }
    }

    private int ReadMemory(nint address, Span<byte> data)
    {
        if (OperatingSystem.IsWindows())
        {
            if (!NativeMethods.ReadProcessMemory(_process.SafeHandle, address, data, (nuint)data.Length,
                    out nuint bytesRead))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return (int)bytesRead;
        }

        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("MemoryReader only supports Windows or Linux right now.");
        }

        _memoryHandle ??= File.OpenHandle(
            string.Create(CultureInfo.InvariantCulture, $"/proc/{_process.Id}/mem"), FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite);
        return RandomAccess.Read(_memoryHandle, data, address);
    }

    #region -- Windows --

    private const int ErrorInvalidParameter = 0x57;

    [Flags]
    private enum AllocationType : uint
    {
        Commit = 0x1000
    }

    [Flags]
    private enum ProtectionType : uint
    {
        NoAccess = 0x1,
        Guard = 0x100
    }

    [StructLayout(LayoutKind.Explicit, Size = 48)]
    private readonly struct MemoryBasicInformation64
    {
        [FieldOffset(0x0)]
        internal readonly long BaseAddress;

        [FieldOffset(0x18)]
        internal readonly nuint RegionSize;

        [FieldOffset(0x20)]
        internal readonly AllocationType State;

        [FieldOffset(0x24)]
        internal readonly ProtectionType Protect;
    }

    private static partial class NativeMethods
    {
        [LibraryImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static partial bool ReadProcessMemory(SafeProcessHandle hProcess, nint lpBaseAddress,
            Span<byte> lpBuffer, nuint nSize, out nuint lpNumberOfBytesRead);

        [LibraryImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static partial nuint VirtualQueryEx(SafeProcessHandle hProcess, nint lpAddress,
            out MemoryBasicInformation64 lpBuffer, nuint dwLength);
    }

    #endregion
}