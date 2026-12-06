namespace Frosty.Data.Attributes;

[AttributeUsage(FrostyAttributeTargets.Type, Inherited = false)]
public sealed class ArrayHashAttribute(uint hash) : Attribute
{
    public uint Hash { get; } = hash;
}