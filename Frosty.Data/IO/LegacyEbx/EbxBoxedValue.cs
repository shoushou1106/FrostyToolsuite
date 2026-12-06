namespace Frosty.Data.IO.LegacyEbx;

internal struct EbxBoxedValue
{
    public uint Offset;
    public ushort TypeDescriptorRef;
    public ushort Type;
}