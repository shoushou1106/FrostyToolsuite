using Frosty.Data.TypeSdk;

namespace Frosty.Data.Interfaces;

/// <summary>
///     A Frostbite type, either a type of the generated SDK or a type that is only known from a <c>TypeInfoAsset</c>.
/// </summary>
public interface IFrostbiteType
{
    /// <summary>
    ///     The Frostbite name of the type.
    /// </summary>
    string Name { get; }

    /// <summary>
    ///     The hash of <see cref="Name" /> that EBX files store.
    /// </summary>
    uint NameHash { get; }

    /// <summary>
    ///     The GUID of the type info.
    /// </summary>
    // CA1720: Identifiers should not contain type names
#pragma warning disable CA1720
    Guid Guid { get; }
#pragma warning restore CA1720

    /// <summary>
    ///     The signature that RIFF EBX files store for the type, or <see cref="uint.MaxValue" /> if unknown.
    /// </summary>
    uint Signature { get; }

    /// <summary>
    ///     The .NET type of the generated SDK, or <see langword="null" /> if this is a <see cref="TypeInfoAsset" />.
    /// </summary>
    Type? Type { get; }

    /// <summary>
    ///     Determines whether the current type derives from the specified <paramref name="frostbiteType" />, like
    ///     <see cref="System.Type.IsSubclassOf" />.
    /// </summary>
    /// <remarks>
    ///     <see cref="TypeInfoAsset" /> does not carries inheritance hierarchy and always returns <see langword="false" />.
    /// </remarks>
    /// <returns><see langword="false" /> if both are the same type.</returns>
    bool IsSubclassOf(IFrostbiteType frostbiteType);

    /// <summary>
    ///     Gets the flags of the type, including its <see cref="TypeFlags.TypeEnum" />.
    /// </summary>
    TypeFlags Flags { get; }
}