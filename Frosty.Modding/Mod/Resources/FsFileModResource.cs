using Frosty.Toolkit.IO;

namespace Frosty.Modding.Mod.Resources;

public class FsFileModResource : BaseModResource
{
    public override ModResourceType Type => ModResourceType.FsFile;
    
    public FsFileModResource(DataAccessor inAccessor)
        : base(inAccessor)
    {
    }
}