using Frosty.Data.TypeSdk;

namespace Frosty.Data.Attributes;

/// <summary>
///     Mandatory attribute for all Ebx based classes
/// </summary>
[AttributeUsage(FrostyAttributeTargets.Type, Inherited = false)]
public sealed class EbxTypeMetaAttribute : Attribute
{
    public EbxTypeMetaAttribute(ushort flags, byte alignment, ushort size)
    {
        Flags = flags;
        Alignment = alignment;
        Size = size;
    }

    public EbxTypeMetaAttribute(
        TypeFlags.TypeEnum typeEnum,
        TypeFlags.CategoryEnum categoryEnum = TypeFlags.CategoryEnum.None)
    {
        Flags = new TypeFlags(typeEnum, categoryEnum);
    }

    public TypeFlags.TypeEnum TypeEnum => Flags.GetTypeEnum();
    public TypeFlags.CategoryEnum CategoryEnum => Flags.GetCategoryEnum();
    public TypeFlags Flags { get; }
    public byte Alignment { get; }
    public ushort Size { get; }
}