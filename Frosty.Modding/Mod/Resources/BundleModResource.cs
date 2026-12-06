using System.Linq;
using Frosty.Data.Utils;
using Frosty.Toolkit.IO;

namespace Frosty.Modding.Mod.Resources;

public class BundleModResource : BaseModResource
{
    public override ModResourceType Type => ModResourceType.Bundle;

    public int BundleHash { get; }

    /// <summary>
    /// Fnv hash of the lowercase SuperBundle name of this bundle.
    /// </summary>
    public int SuperBundleHash { get; }

    public BundleModResource(DataAccessor inAccessor)
        : base(inAccessor)
    {
        BundleHash = inAccessor.ReadInt32();
        SuperBundleHash = inAccessor.ReadInt32();
    }

    internal BundleModResource(string inName, int inBundleHash, int inSuperBundleHash)
        : base(-1, inName, Sha1.Zero, 0, 0, 0,
            string.Empty, Enumerable.Empty<int>(), Enumerable.Empty<int>())
    {
        BundleHash = inBundleHash;
        SuperBundleHash = inSuperBundleHash;
    }

    public override void Write(DataAccessor accessor)
    {
        base.Write(accessor);

        accessor.WriteInt32(BundleHash);
        accessor.WriteInt32(SuperBundleHash);
    }
}