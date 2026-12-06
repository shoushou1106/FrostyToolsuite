namespace Frosty.Data.Attributes;

/// <summary>
///     Specifies that this property should not be saved
/// </summary>
[AttributeUsage(FrostyAttributeTargets.Field)]
public sealed class IsTransientAttribute : Attribute;