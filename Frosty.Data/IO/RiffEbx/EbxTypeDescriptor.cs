using Frosty.Data.TypeSdk;

namespace Frosty.Data.IO.RiffEbx;

internal struct EbxTypeDescriptor
{
    public uint NameHash;
    public int FieldIndex;
    public ushort FieldCount;
    public TypeFlags Flags;
    public ushort Size;
    public ushort Alignment;
}