using System.Collections.ObjectModel;
using System.Reflection;

using Frosty.Data.Attributes;
using Frosty.Data.Interfaces;

namespace Frosty.Data.TypeSdk;

/// <summary>
///     A compiled SDK type based on a CLR <see cref="System.Type" />.
/// </summary>
public sealed class SdkType : IFrostbiteType
{
    private Guid? _guid;
    private uint? _nameHash;
    private uint? _signature;

    public SdkType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        Type = type;
    }

    public string Name => field ??= Type.GetName();

    public uint NameHash => _nameHash ??= Type.GetNameHash();

    // CA1720: Identifiers should not contain type names
#pragma warning disable CA1720
    public Guid Guid => _guid ??= Type.GetGuid();
#pragma warning restore CA1720

    public uint Signature => _signature ??= Type.GetSignature();

    public Type Type { get; }

    public TypeFlags Flags
    {
        get
        {
            bool isCollection = Type.IsConstructedGenericType
                                && Type.GetGenericTypeDefinition() == typeof(ObservableCollection<>);
            Type targetType = isCollection ? Type.GenericTypeArguments[0] : Type;
            TypeFlags? flags = targetType.GetCustomAttribute<EbxTypeMetaAttribute>()?.Flags;

            // Should only be null for PointerRef when writing boxed class values
            TypeFlags.TypeEnum typeEnum = flags?.GetTypeEnum() ?? TypeFlags.TypeEnum.Class;
            if (isCollection)
            {
                return ProfilesLibrary.FrostbiteVersion >= "2016"
                    ? new TypeFlags(typeEnum, TypeFlags.CategoryEnum.Array)
                    : new TypeFlags(TypeFlags.TypeEnum.Array);
            }

            TypeFlags.CategoryEnum categoryEnum = flags?.GetCategoryEnum() ?? TypeFlags.CategoryEnum.Class;
            return new TypeFlags(typeEnum, categoryEnum);
        }
    }

    public bool IsSubclassOf(IFrostbiteType frostbiteType)
    {
        ArgumentNullException.ThrowIfNull(frostbiteType);
        return frostbiteType.Type is not null && Type.IsSubclassOf(frostbiteType.Type);
    }
}