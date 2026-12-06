using Frosty.Data.Utils;

namespace Frosty.Data.Managers.CatResources;

public struct CatPatchEntry
{
    public Sha1 Sha1;
    public Sha1 BaseSha1;
    public Sha1 DeltaSha1;
}