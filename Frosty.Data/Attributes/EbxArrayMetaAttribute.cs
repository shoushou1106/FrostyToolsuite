using Frosty.Data.TypeSdk;

namespace Frosty.Data.Attributes;

[AttributeUsage(FrostyAttributeTargets.Type, Inherited = false)]
public sealed class EbxArrayMetaAttribute(ushort flags) : Attribute
{
    public TypeFlags Flags { get; } = flags;
}