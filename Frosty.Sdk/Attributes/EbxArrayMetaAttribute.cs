using Frosty.Sdk.TypeSdk;

namespace Frosty.Sdk.Attributes;

[AttributeUsage(FrostyAttributeTargets.Type, Inherited = false)]
public sealed class EbxArrayMetaAttribute(ushort flags) : Attribute
{
    public TypeFlags Flags { get; } = flags;
}