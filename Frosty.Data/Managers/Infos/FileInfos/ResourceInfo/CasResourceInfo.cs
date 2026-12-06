using System;
using System.IO;

using Frosty.Data.IO;
using Frosty.Data.Utils;
using Frosty.Toolkit.IO;

namespace Frosty.Data.Managers.Infos.FileInfos.ResourceInfo;

public class CasResourceInfo
{
    protected readonly string m_path;
    private readonly bool m_fileExists;
    private readonly CasFileIdentifier m_casFileIdentifier;
    private readonly uint m_offset;
    private readonly uint m_size;
    private readonly uint m_logicalOffset;

    public CasResourceInfo(CasFileIdentifier inCasFileIdentifier, uint inOffset, uint inSize, uint inLogicalOffset)
    {
        m_casFileIdentifier = inCasFileIdentifier;
        m_offset = inOffset;
        m_size = inSize;
        m_logicalOffset = inLogicalOffset;
        m_path = FileSystemManager.GetFilePath(m_casFileIdentifier);
        m_fileExists = FileSystemManager.CasFileExists(m_casFileIdentifier);
    }

    public CasResourceInfo(bool inIsPatch, uint inInstallChunkIndex, int inCasIndex, uint inOffset, uint inSize, uint inLogicalOffset)
    {
        m_casFileIdentifier = new CasFileIdentifier(inIsPatch, inInstallChunkIndex, inCasIndex);
        m_offset = inOffset;
        m_size = inSize;
        m_logicalOffset = inLogicalOffset;
        m_path = FileSystemManager.GetFilePath(m_casFileIdentifier);
        m_fileExists = FileSystemManager.CasFileExists(m_casFileIdentifier);
    }

    public bool IsComplete() => m_logicalOffset == 0;

    public bool FileExists() => m_fileExists;

    protected uint GetOffset() => m_offset;

    public uint GetSize() => m_size;

    public virtual Block<byte> GetRawData()
    {
        using (FileStream stream = new(m_path, FileMode.Open, FileAccess.Read))
        {
            stream.Position = m_offset;

            Block<byte> retVal = Block<byte>.CreateUninitialized((int)m_size);

            stream.ReadExactly(retVal);
            return retVal;
        }
    }

    public virtual Block<byte> GetData(int inOriginalSize)
    {
        using (BlockAccessor accessor = BlockAccessor.FromFile(m_path, m_offset, (int)m_size))
        {
            return Block<byte>.Wrap(Cas.DecompressData(accessor, inOriginalSize));
        }
    }

    public static bool operator ==(CasResourceInfo? a, CasResourceInfo? b)
    {
        return a?.m_casFileIdentifier == b?.m_casFileIdentifier &&
               a?.m_offset == b?.m_offset &&
               a?.m_size == b?.m_size &&
               a?.m_logicalOffset == b?.m_logicalOffset;
    }

    public static bool operator !=(CasResourceInfo? a, CasResourceInfo? b)
    {
        return a?.m_casFileIdentifier != b?.m_casFileIdentifier ||
               a?.m_offset != b?.m_offset ||
               a?.m_size != b?.m_size ||
               a?.m_logicalOffset != b?.m_logicalOffset;
    }

    public bool Equals(CasResourceInfo b)
    {
        return m_casFileIdentifier == b.m_casFileIdentifier &&
               m_offset == b.m_offset &&
               m_size == b.m_size &&
               m_logicalOffset == b.m_logicalOffset;
    }

    public override bool Equals(object? obj)
    {
        if (obj is CasResourceInfo b)
        {
            return Equals(b);
        }

        return false;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(m_casFileIdentifier, m_offset, m_size, m_logicalOffset);
    }

    public static void Serialize(DataAccessor accessor, CasResourceInfo? info)
    {
        if (info is null)
        {
            accessor.WriteByte(0);
            return;
        }

        if (info is CasCryptoResourceInfo crypto)
        {
            accessor.WriteByte(2);
            CasCryptoResourceInfo.SerializeInternal(accessor, crypto);
            return;
        }

        accessor.WriteByte(1);
        SerializeInternal(accessor, info);
    }

    public static CasResourceInfo? Deserialize(DataAccessor accessor)
    {
        byte type = accessor.ReadByte();

        switch (type)
        {
            case 0:
                return null;
            case 1:
                return DeserializeInternal(accessor);
            case 2:
                return CasCryptoResourceInfo.DeserializeInternal(accessor);
            default:
                throw new Exception("Not a valid CasResourceInfo type. Has to be 0, 1 or 2.");
        }
    }

    protected static void SerializeInternal(DataAccessor accessor, CasResourceInfo info)
    {
        accessor.WriteUInt64(CasFileIdentifier.ToFileIdentifierLong(info.m_casFileIdentifier), Endian.Big);
        accessor.WriteUInt32(info.m_offset);
        accessor.WriteUInt32(info.m_size);
        accessor.WriteUInt32(info.m_logicalOffset);
    }

    private static CasResourceInfo DeserializeInternal(DataAccessor accessor)
    {
        CasFileIdentifier file = CasFileIdentifier.FromFileIdentifier(accessor.ReadUInt32(Endian.Big), accessor.ReadUInt32(Endian.Big));
        uint offset = accessor.ReadUInt32();
        uint size = accessor.ReadUInt32();
        uint logicalOffset = accessor.ReadUInt32();

        return new CasResourceInfo(file, offset, size, logicalOffset);
    }
}