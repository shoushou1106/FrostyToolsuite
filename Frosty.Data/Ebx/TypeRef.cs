using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using Frosty.Data.Interfaces;
using Frosty.Data.TypeSdk;

namespace Frosty.Data.Ebx;

/// <summary>
///     A value of an EBX field that holds a type, or <c>null</c>.
/// </summary>
public readonly struct TypeRef : IEquatable<TypeRef>
{
    public string? Name => InternalType?.Name;

    // CA1720: Identifiers should not contain type names
#pragma warning disable CA1720
    public Guid Guid => InternalType?.Guid ?? Guid.Empty;
#pragma warning restore CA1720

    public Type? Type => InternalType?.Type;

    internal IFrostbiteType? InternalType { get; }

    public TypeRef()
    {
    }

    /// <param name="name">The name of the type, or <c>"null"</c> for no type.</param>
    public TypeRef(string name)
    {
        if (name == "null")
        {
            InternalType = null;
            return;
        }

        InternalType = TypeLibrary.GetType(name);
    }

    public TypeRef(Guid typeGuid)
    {
        InternalType = TypeLibrary.GetType(typeGuid);
    }

    public TypeRef(IFrostbiteType? type)
    {
        InternalType = type;
    }

    public static implicit operator string(TypeRef value)
    {
        return value.Name ?? "null";
    }

    public static implicit operator TypeRef(string value)
    {
        return new TypeRef(value);
    }

    public static implicit operator TypeRef(Guid typeGuid)
    {
        return new TypeRef(typeGuid);
    }

    public static TypeRef FromString(string value)
    {
        return new TypeRef(value);
    }

    public static TypeRef FromGuid(Guid typeGuid)
    {
        return new TypeRef(typeGuid);
    }

    public bool IsNull()
    {
        return InternalType is null;
    }

    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return obj is TypeRef other && Equals(other);
    }

    public bool Equals(TypeRef other)
    {
        if (InternalType is null || other.InternalType is null)
        {
            return InternalType is null && other.InternalType is null;
        }

        if (Guid != Guid.Empty || other.Guid != Guid.Empty)
        {
            return Guid == other.Guid;
        }

        if (Type is not null || other.Type is not null)
        {
            return Type == other.Type;
        }

        return string.Equals(Name, other.Name, StringComparison.Ordinal);
    }

    public override int GetHashCode()
    {
        if (InternalType is null)
        {
            return 0;
        }

        if (Guid != Guid.Empty)
        {
            return Guid.GetHashCode();
        }

        return Type is not null
            ? Type.GetHashCode()
            : StringComparer.Ordinal.GetHashCode(Name ?? string.Empty);
    }

    public static bool operator ==(TypeRef a, TypeRef b)
    {
        return a.Equals(b);
    }

    public static bool operator !=(TypeRef a, TypeRef b)
    {
        return !a.Equals(b);
    }

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"TypeRef '{(IsNull() ? "(null)" : Name)}'");
    }
}