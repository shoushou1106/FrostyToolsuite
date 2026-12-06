using Frosty.Data.TypeSdk;

namespace Frosty.Data.IO.RiffEbx;

internal struct EbxFieldDescriptor
{
    public uint NameHash;
    public uint DataOffset;
    public TypeFlags Flags;
    public ushort TypeDescriptorRef;
}