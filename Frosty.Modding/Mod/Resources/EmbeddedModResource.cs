using System.Linq;
using Frosty.Data.Utils;
using Frosty.Toolkit.IO;

namespace Frosty.Modding.Mod.Resources;

public sealed class EmbeddedModResource : BaseModResource
{
    public override ModResourceType Type => ModResourceType.Embedded;

    public EmbeddedModResource(DataAccessor inAccessor)
        : base(inAccessor)
    {
    }
    
    public EmbeddedModResource(int inResourceIndex, string inName)
        : base(inResourceIndex, inName, Sha1.Zero, 0, 0, 0,
            string.Empty, Enumerable.Empty<int>(), Enumerable.Empty<int>())
    {
    }
}