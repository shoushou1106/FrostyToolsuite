using System;
using System.IO;

using Frosty.Data.Interfaces;
using Frosty.Data.IO;
using Frosty.Data.Utils;
using Frosty.Toolkit.IO;

namespace Frosty.Data.Managers.Infos.FileInfos;

public class KelvinFileInfo : IFileInfo
{
    private readonly string m_path;
    private readonly int m_casIndex;
    private readonly uint m_offset;
    private readonly uint m_size;
    private readonly uint m_logicalOffset;

    public KelvinFileInfo(int inCasIndex, uint inOffset, uint inSize, uint inLogicalOffset)
    {
        m_casIndex = inCasIndex;
        m_offset = inOffset;
        m_size = inSize;
        m_logicalOffset = inLogicalOffset;
        m_path = FileSystemManager.GetFilePath(m_casIndex);
    }

    public bool IsDelta() => false;

    public bool IsComplete() => m_logicalOffset != 0;

    public bool FileExists() => true;

    public long GetOriginalSize()
    {
        using (BlockAccessor accessor = BlockAccessor.FromFile(m_path, m_offset, (int)m_size))
        {
            return Cas.GetOriginalSize(accessor);
        }
    }

    public Block<byte> GetRawData()
    {
        using (FileStream stream = new(m_path, FileMode.Open, FileAccess.Read))
        {
            stream.Position = m_offset;

            Block<byte> retVal = Block<byte>.CreateUninitialized((int)m_size);

            stream.ReadExactly(retVal);
            return retVal;
        }
    }

    public Block<byte> GetData(int originalSize)
    {
        using (BlockAccessor accessor = BlockAccessor.FromFile(m_path, m_offset, (int)m_size))
        {
            return Block<byte>.Wrap(Cas.DecompressData(accessor, originalSize));
        }
    }

    void IFileInfo.SerializeInternal(DataAccessor accessor)
    {
        accessor.WriteInt32(m_casIndex);
        accessor.WriteUInt32(m_offset);
        accessor.WriteUInt32(m_size);
        accessor.WriteUInt32(m_logicalOffset);
    }

    internal static KelvinFileInfo DeserializeInternal(DataAccessor accessor)
    {
        return new KelvinFileInfo(accessor.ReadInt32(), accessor.ReadUInt32(), accessor.ReadUInt32(),
            accessor.ReadUInt32());
    }

    public bool Equals(KelvinFileInfo b)
    {
        return m_casIndex == b.m_casIndex &&
               m_offset == b.m_offset &&
               m_size == b.m_size &&
               m_logicalOffset == b.m_logicalOffset;
    }

    public override bool Equals(object? obj)
    {
        if (obj is KelvinFileInfo b)
        {
            return Equals(b);
        }

        return false;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(m_casIndex, m_offset, m_size, m_logicalOffset);
    }
}