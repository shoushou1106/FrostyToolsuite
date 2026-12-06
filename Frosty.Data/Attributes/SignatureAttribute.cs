namespace Frosty.Data.Attributes;

[AttributeUsage(FrostyAttributeTargets.Type, Inherited = false)]
public sealed class SignatureAttribute(uint signature) : Attribute
{
    public uint Signature { get; } = signature;
}