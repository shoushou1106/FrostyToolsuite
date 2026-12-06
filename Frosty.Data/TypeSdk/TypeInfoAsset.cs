using Frosty.Data.Interfaces;
using Frosty.Data.Utils;

namespace Frosty.Data.TypeSdk;

/// <summary>
///     Represents a type known only from an EBX <c>TypeInfoAsset</c>, with no generated CLR type.
/// </summary>
public sealed class TypeInfoAsset : IFrostbiteType
{
    public TypeInfoAsset(Guid typeGuid, object asset)
    {
        ArgumentNullException.ThrowIfNull(asset);

        Name = asset.GetProperty<string>("TypeName");
        NameHash = asset.TryGetProperty("TypeNameHash", out uint hash) ? hash : uint.MaxValue;
        Guid = typeGuid;
        Signature = uint.MaxValue;
    }

    public TypeInfoAsset(string name, uint nameHash, Guid typeGuid)
    {
        ArgumentNullException.ThrowIfNull(name);

        Name = name;
        NameHash = nameHash;
        Guid = typeGuid;
        Signature = uint.MaxValue;
    }

    public string Name { get; }
    public uint NameHash { get; }

    // CA1720: Identifiers should not contain type names
#pragma warning disable CA1720
    public Guid Guid { get; }
#pragma warning restore CA1720

    public uint Signature { get; }

    /// <inheritdoc />
    /// I don't think these types ever get written in EBX -- 2024 by wannkunstbeikor
    public Type? Type => null;

    /// <inheritdoc />
    public TypeFlags Flags => default;

    /// <inheritdoc />
    public bool IsSubclassOf(IFrostbiteType frostbiteType)
    {
        ArgumentNullException.ThrowIfNull(frostbiteType);
        return false;
    }
}