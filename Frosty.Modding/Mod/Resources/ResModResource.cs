using System.Collections.Generic;
using Frosty.Data.Utils;
using Frosty.Toolkit.IO;

namespace Frosty.Modding.Mod.Resources;

public class ResModResource : BaseModResource
{
    public override ModResourceType Type => ModResourceType.Res;

    public uint ResType { get; }
    public ulong ResRid { get; }
    public byte[] ResMeta { get; }

    public ResModResource(DataAccessor inAccessor)
        : base(inAccessor)
    {
        ResType = inAccessor.ReadUInt32();
        ResRid = inAccessor.ReadUInt64();
        ResMeta = inAccessor.ReadBytes(inAccessor.ReadInt32());
    }
    
    public ResModResource(int inResourceIndex, string inName, Sha1 inSha1, long inOriginalSize,
        ResourceFlags inFlags, int inHandlerHash, string inUserData, IEnumerable<int> inBundlesToAdd,
        IEnumerable<int> inBundlesToRemove, uint inResType, ulong inResRid, byte[] inResMeta)
        : base(inResourceIndex, inName, inSha1, inOriginalSize, inFlags, inHandlerHash,
            inUserData, inBundlesToAdd, inBundlesToRemove)
    {
        ResType = inResType;
        ResRid = inResRid;
        ResMeta = inResMeta;
    }

    public override void Write(DataAccessor accessor)
    {
        base.Write(accessor);
        
        accessor.WriteUInt32(ResType);
        accessor.WriteUInt64(ResRid);
        accessor.WriteInt32(ResMeta.Length);
        accessor.Write(ResMeta);
    }
}