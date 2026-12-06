using System.Diagnostics.CodeAnalysis;

using Frosty.Data.Profiles;

namespace Frosty.Data.TypeSdk;

/// <summary>
///     Packed Frostbite type metadata flags (`Flags | TypeEnum | CategoryEnum | Unknown`).
/// </summary>
public readonly struct TypeFlags(ushort flags) : IEquatable<TypeFlags>
{
    // CA1027: Mark enums with FlagsAttribute
    // CA1711: Identifiers should not have incorrect suffix
    // CA1720: Identifiers should not contain type names
#pragma warning disable CA1027, CA1711, CA1720
    public enum TypeEnum
    {
        Void = 0x00,
        DbObject = 0x01,
        Struct = 0x02,
        Class = 0x03,
        Array = 0x04,
        String = 0x06,
        CString = 0x07,
        Enum = 0x08,
        FileRef = 0x09,
        Boolean = 0x0A,
        Int8 = 0x0B,
        UInt8 = 0x0C,
        Int16 = 0x0D,
        UInt16 = 0x0E,
        Int32 = 0x0F,
        UInt32 = 0x10,
        Int64 = 0x11,
        UInt64 = 0x12,
        Float32 = 0x13,
        Float64 = 0x14,
        Guid = 0x15,
        Sha1 = 0x16,
        ResourceRef = 0x17,
        Function = 0x18,
        TypeRef = 0x19,
        BoxedValueRef = 0x1A,
        Interface = 0x1B,
        Delegate = 0x1C
    }

    public enum CategoryEnum
    {
        None = 0,
        Class = 1,
        Struct = 2,
        Primitive = 3, // FB < 2016
        Array = 4,
        Enum = 5,
        Function = 6, // FB < 2018
        Interface = 7,
        Delegate = 8
    }
#pragma warning restore CA1027, CA1720

    // CA1069: Enums values should not be duplicated
#pragma warning disable CA1069
    [Flags]
    public enum Flags
    {
        None = 0,
        MetaData = 1 << 1,
        Homogeneous = 1 << 2,
        AlwaysPersist = 1 << 3, // Only valid on fields
        Exposed = 1 << 3, // Only valid on fields
        FlagsEnum = 1 << 3, // Enum is a bitfield only valid on enums
        LayoutImmutable = 1 << 4,
        Blittable = 1 << 5
    }
#pragma warning restore CA1069, CA1711

    private const int TypeMask = 0x1F;
    private const int FlagsShift = 0x0A;

    /// <summary>
    ///     This flag is built like this, first bit is left and last bit is right
    ///     Flags | TypeEnum | CategoryEnum | Unknown (always 1?)
    /// </summary>
    private readonly ushort _flags = flags;

    public TypeFlags(TypeEnum type, CategoryEnum category = CategoryEnum.None, Flags flags = Flags.None, int unk = 1)
        : this(type, category, flags, unk, ProfilesLibrary.FrostbiteVersion)
    {
    }

    internal TypeFlags(TypeEnum type, CategoryEnum category, Flags flags, int unk, FrostbiteVersion version)
        : this((ushort)(((ushort)flags << FlagsShift)
                        | (((ushort)type & TypeMask) << GetTypeShift(version))
                        | (((ushort)category & GetCategoryMask(version)) << GetCategoryShift(version))
                        | unk))
    {
    }

    public TypeEnum GetTypeEnum()
    {
        return GetTypeEnum(ProfilesLibrary.FrostbiteVersion);
    }

    internal TypeEnum GetTypeEnum(FrostbiteVersion version)
    {
        return (TypeEnum)((_flags >> GetTypeShift(version)) & TypeMask);
    }

    public CategoryEnum GetCategoryEnum()
    {
        return GetCategoryEnum(ProfilesLibrary.FrostbiteVersion);
    }

    internal CategoryEnum GetCategoryEnum(FrostbiteVersion version)
    {
        return (CategoryEnum)((_flags >> GetCategoryShift(version)) & GetCategoryMask(version));
    }

    // CA1024: Use properties where appropriate
    // Flags conflicts with nested enum TypeFlags.Flags and pairs with GetTypeEnum()/GetCategoryEnum()
#pragma warning disable CA1024
    public Flags GetFlags()
    {
        return (Flags)(_flags >> FlagsShift);
    }
#pragma warning restore CA1024

    public ushort ToUInt16()
    {
        return _flags;
    }

    public static TypeFlags FromUInt16(ushort value)
    {
        return new TypeFlags(value);
    }

    public bool Equals(TypeFlags other)
    {
        return _flags == other._flags;
    }

    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return obj is TypeFlags other && Equals(other);
    }

    public override int GetHashCode()
    {
        return _flags.GetHashCode();
    }

    public static bool operator ==(TypeFlags left, TypeFlags right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(TypeFlags left, TypeFlags right)
    {
        return !left.Equals(right);
    }

    public static implicit operator ushort(TypeFlags value)
    {
        return value._flags;
    }

    public static implicit operator TypeFlags(ushort value)
    {
        return new TypeFlags(value);
    }

    private static int GetCategoryShift(FrostbiteVersion version)
    {
        return version >= "2018" ? 0x01 : 0x02;
    }

    private static int GetCategoryMask(FrostbiteVersion version)
    {
        return version >= "2016" ? version >= "2018" ? 0x0F : 0x07 : 0x03;
    }

    private static int GetTypeShift(FrostbiteVersion version)
    {
        return version >= "2016" ? 0x05 : 0x04;
    }
}