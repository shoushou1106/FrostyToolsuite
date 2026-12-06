using Frosty.Data.TypeSdk;

namespace Frosty.Data.IO.RiffEbx;

internal struct EbxExtra
{
    public uint Offset;
    public int Count;
    public uint Hash;
    public TypeFlags Flags;
    public ushort TypeDescriptorRef;
}