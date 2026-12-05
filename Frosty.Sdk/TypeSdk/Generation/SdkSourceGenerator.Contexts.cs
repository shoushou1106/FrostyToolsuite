using System.Collections.Immutable;

namespace Frosty.Sdk.TypeSdk.Generation;

internal sealed partial class SdkSourceGenerator
{
    private enum ClassRole : byte
    {
        None = 0,
        RootBaseClass = 1,
        DirectDataContainerSubclass = 2,
        DerivedDataContainerSubclass = 3
    }

    private sealed record TypeContext(
        string? Namespace,
        string Name,
        bool IsValueType,
        ClassRole ClassRole,
        ImmutableArray<FieldContext> Fields,
        ImmutableArray<string> BasePropertyNames,
        TypeContext? ContainingType);

    private readonly record struct FieldContext(
        string Name,
        string Type,
        bool IsCollection,
        bool IsCString,
        ImmutableArray<string> Attributes);

    private sealed class TypeContextEqualityComparer : IEqualityComparer<TypeContext>
    {
        private TypeContextEqualityComparer() { }

        public static TypeContextEqualityComparer Instance { get; } = new();

        public bool Equals(TypeContext? x, TypeContext? y)
        {
            if (ReferenceEquals(x, y))
            {
                return true;
            }

            if (x is null || y is null)
            {
                return false;
            }

            return string.Equals(x.Namespace, y.Namespace, StringComparison.Ordinal)
                   && string.Equals(x.Name, y.Name, StringComparison.Ordinal)
                   && x.IsValueType == y.IsValueType
                   && x.ClassRole == y.ClassRole
                   && Equals(x.ContainingType, y.ContainingType)
                   && x.Fields.SequenceEqual(y.Fields, FieldContextEqualityComparer.Instance)
                   && x.BasePropertyNames.SequenceEqual(y.BasePropertyNames, StringComparer.Ordinal);
        }

        /// <remarks>
        ///     Not actually in use.
        ///     TODO:
        ///     Drop IIncrementalGenerator or switch to another method (like PersistedAssemblyBuilder or JSON Schema)
        ///     SdkSourceGenerator use IIncrementalGenerator,
        ///     but does not use any incremental feature and regenerates full file everytime.
        ///     So the comparer was a correct example but not in use.
        /// </remarks>
        public int GetHashCode(TypeContext obj)
        {
            ArgumentNullException.ThrowIfNull(obj);

            HashCode hash = new();
            hash.Add(obj.Namespace, StringComparer.Ordinal);
            hash.Add(obj.Name, StringComparer.Ordinal);
            hash.Add(obj.IsValueType);
            hash.Add(obj.ClassRole);
            if (obj.ContainingType is not null)
            {
                hash.Add(GetHashCode(obj.ContainingType));
            }

            foreach (FieldContext field in obj.Fields)
            {
                hash.Add(field, FieldContextEqualityComparer.Instance);
            }

            foreach (string baseProperty in obj.BasePropertyNames)
            {
                hash.Add(baseProperty, StringComparer.Ordinal);
            }

            return hash.ToHashCode();
        }
    }

    private sealed class FieldContextEqualityComparer : IEqualityComparer<FieldContext>
    {
        private FieldContextEqualityComparer() { }

        public static FieldContextEqualityComparer Instance { get; } = new();

        public bool Equals(FieldContext x, FieldContext y)
        {
            return string.Equals(x.Name, y.Name, StringComparison.Ordinal)
                   && string.Equals(x.Type, y.Type, StringComparison.Ordinal)
                   && x.IsCollection == y.IsCollection
                   && x.IsCString == y.IsCString
                   && x.Attributes.SequenceEqual(y.Attributes, StringComparer.Ordinal);
        }

        /// <remarks>
        ///     Not actually in use.
        ///     TODO:
        ///     Drop IIncrementalGenerator or switch to another method (like PersistedAssemblyBuilder or JSON Schema)
        ///     SdkSourceGenerator use IIncrementalGenerator,
        ///     but does not use any incremental feature and regenerates full file everytime.
        ///     So the comparer was a correct example but not in use.
        /// </remarks>
        public int GetHashCode(FieldContext obj)
        {
            HashCode hash = new();
            hash.Add(obj.Name, StringComparer.Ordinal);
            hash.Add(obj.Type, StringComparer.Ordinal);
            hash.Add(obj.IsCollection);
            hash.Add(obj.IsCString);

            foreach (string attribute in obj.Attributes)
            {
                hash.Add(attribute, StringComparer.Ordinal);
            }

            return hash.ToHashCode();
        }
    }
}
