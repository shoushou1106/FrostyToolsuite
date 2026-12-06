using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;

using Frosty.Data.Attributes;
using Frosty.Data.Ebx;
using Frosty.Data.Interfaces;
using Frosty.Data.Managers;
using Frosty.Toolkit.IO;

using Microsoft.Extensions.Logging;

namespace Frosty.Data.TypeSdk;

/// <summary>
///     Registry of compiled Frostbite SDK types and metadata-only <see cref="TypeInfoAsset" /> types.
/// </summary>
public static class TypeLibrary
{
    private const int TypeInfoAssetFlag = 1 << 31;

    private static readonly Dictionary<string, int> NameMapping = new(StringComparer.Ordinal);
    private static readonly Dictionary<uint, int> NameHashMapping = [];
    private static readonly Dictionary<Guid, int> GuidMapping = [];
    private static readonly List<SdkType> Types = [];
    private static readonly List<TypeInfoAsset> TypeInfoAssets = [];

    private static SdkAssemblyLoadContext? s_loadContext;

    public static bool IsInitialized { get; private set; }

    public static IReadOnlyList<IFrostbiteType> AllTypes => Types;

    public static bool Initialize()
    {
        string sdkPath = ProfilesLibrary.SdkPath;
        return !string.IsNullOrEmpty(sdkPath) && Initialize(sdkPath);
    }

    public static bool Initialize(string sdkPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(sdkPath);

        if (IsInitialized)
        {
            return true;
        }

        if (!File.Exists(sdkPath))
        {
            return false;
        }

        using FileStream peStream = File.OpenRead(sdkPath);
        string pdbPath = Path.ChangeExtension(sdkPath, ".pdb");
        using FileStream? pdbStream = File.Exists(pdbPath) ? File.OpenRead(pdbPath) : null;

        return Initialize(peStream, pdbStream);
    }

    internal static bool Initialize(Stream peStream, Stream? pdbStream = null)
    {
        ArgumentNullException.ThrowIfNull(peStream);

        if (IsInitialized)
        {
            return true;
        }

        SdkAssemblyLoadContext loadContext = new();
        try
        {
            Assembly sdk = loadContext.LoadFromStream(peStream, pdbStream);

            if ((sdk.GetCustomAttribute<SdkVersionAttribute>()?.Head ?? 0) != FileSystemManager.Head)
            {
                FrostyLogger.Logger.LogInformation("The Type SDK is outdated, please regenerate to avoid any issues");
            }

            Type[] types = sdk.GetExportedTypes();

            foreach (Type type in types)
            {
                if (type.GetCustomAttribute<EbxTypeMetaAttribute>() is null)
                {
                    // Should only happen for types that only contain another nested type
                    continue;
                }

                NameMapping.Add(type.GetName(), Types.Count);

                uint nameHash = type.GetNameHash();
                if (nameHash != uint.MaxValue)
                {
                    NameHashMapping.Add(nameHash, Types.Count);
                }

                Guid guid = type.GetGuid();
                if (guid != Guid.Empty)
                {
                    GuidMapping.Add(guid, Types.Count);
                }

                Types.Add(new SdkType(type));

                bool addArray = false;
                string? arrayName = type.GetCustomAttribute<ArrayNameAttribute>()?.Name;
                if (arrayName is not null)
                {
                    NameMapping.Add(arrayName, Types.Count);
                    addArray = true;
                }

                uint? arrayHash = type.GetCustomAttribute<ArrayHashAttribute>()?.Hash;
                if (arrayHash.HasValue)
                {
                    NameHashMapping.Add(arrayHash.Value, Types.Count);
                    addArray = true;
                }

                Guid? arrayGuid = type.GetCustomAttribute<ArrayGuidAttribute>()?.Guid;
                if (arrayGuid.HasValue)
                {
                    GuidMapping.Add(arrayGuid.Value, Types.Count);
                    addArray = true;
                }

                if (addArray)
                {
                    Types.Add(new SdkType(typeof(ObservableCollection<>).MakeGenericType(type)));
                }
            }

            s_loadContext = loadContext;
            IsInitialized = true;
            return true;
        }
        catch
        {
            ClearRegistrations();
            loadContext.Unload();
            throw;
        }
    }

    /// <summary>
    ///     Clears all registered types and initiates unloading of the active SDK assembly load context.
    /// </summary>
    public static void Unload()
    {
        IsInitialized = false;
        ClearRegistrations();

        SdkAssemblyLoadContext? loadContext = Interlocked.Exchange(ref s_loadContext, null);
        loadContext?.Unload();
    }

    public static void AddTypeInfoAsset(Guid typeGuid, object typeInfoAsset)
    {
        ArgumentNullException.ThrowIfNull(typeInfoAsset);

        TypeInfoAsset type = new(typeGuid, typeInfoAsset);
        RegisterTypeInfoAsset(type);
    }

    public static IFrostbiteType? GetType(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return NameMapping.TryGetValue(name, out int index) ? ResolveTypeByIndex(index) : null;
    }

    public static IFrostbiteType? GetType(uint nameHash)
    {
        return NameHashMapping.TryGetValue(nameHash, out int index) ? ResolveTypeByIndex(index) : null;
    }

    public static IFrostbiteType? GetType(Guid typeGuid)
    {
        return GuidMapping.TryGetValue(typeGuid, out int index) ? ResolveTypeByIndex(index) : null;
    }

    public static object? CreateObject(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return GetType(name) is SdkType sdkType ? Activator.CreateInstance(sdkType.Type) : null;
    }

    public static object? CreateObject(uint nameHash)
    {
        return GetType(nameHash) is SdkType sdkType ? Activator.CreateInstance(sdkType.Type) : null;
    }

    public static object? CreateObject(Guid typeGuid)
    {
        return GetType(typeGuid) is SdkType sdkType ? Activator.CreateInstance(sdkType.Type) : null;
    }

    /// <summary>
    ///     Determines whether <paramref name="frostbiteType" /> is the same type as or derives from
    ///     <paramref name="baseTypeName" />.
    /// </summary>
    public static bool IsSameOrSubclassOf(IFrostbiteType frostbiteType, string baseTypeName)
    {
        ArgumentNullException.ThrowIfNull(frostbiteType);
        ArgumentNullException.ThrowIfNull(baseTypeName);

        IFrostbiteType? checkType = GetType(baseTypeName);
        if (checkType is null)
        {
            return false;
        }

        return ReferenceEquals(frostbiteType, checkType)
               || string.Equals(frostbiteType.Name, checkType.Name, StringComparison.Ordinal)
               || frostbiteType.IsSubclassOf(checkType);
    }

    /// <summary>
    ///     Determines whether <paramref name="typeName" /> is the same type as or derives from
    ///     <paramref name="baseTypeName" />.
    /// </summary>
    public static bool IsSameOrSubclassOf(string typeName, string baseTypeName)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        ArgumentNullException.ThrowIfNull(baseTypeName);

        return GetType(typeName) is { } sourceType && IsSameOrSubclassOf(sourceType, baseTypeName);
    }

    extension(MemberInfo type)
    {
        public string GetName()
        {
            ArgumentNullException.ThrowIfNull(type);

            if (TryGetCollectionElementType(type, out Type? elementType))
            {
                return elementType.GetCustomAttribute<ArrayNameAttribute>()?.Name
                       ?? string.Create(CultureInfo.InvariantCulture, $"{elementType.GetName()}-Array");
            }

            return type.GetCustomAttribute<DisplayNameAttribute>()?.Name ?? type.Name;
        }

        public Guid GetGuid()
        {
            ArgumentNullException.ThrowIfNull(type);

            if (TryGetCollectionElementType(type, out Type? elementType))
            {
                return elementType.GetCustomAttribute<ArrayGuidAttribute>()?.Guid ?? Guid.Empty;
            }

            return type.GetCustomAttribute<GuidAttribute>()?.Guid ?? Guid.Empty;
        }

        public uint GetSignature()
        {
            ArgumentNullException.ThrowIfNull(type);

            if (TryGetCollectionElementType(type, out Type? elementType))
            {
                return elementType.GetCustomAttribute<ArraySignatureAttribute>()?.Signature ?? uint.MaxValue;
            }

            return type.GetCustomAttribute<SignatureAttribute>()?.Signature ?? uint.MaxValue;
        }

        public uint GetNameHash()
        {
            ArgumentNullException.ThrowIfNull(type);

            if (TryGetCollectionElementType(type, out Type? elementType))
            {
                return elementType.GetCustomAttribute<ArrayHashAttribute>()?.Hash ?? uint.MaxValue;
            }

            return type.GetCustomAttribute<NameHashAttribute>()?.Hash ?? uint.MaxValue;
        }
    }

    /// <remarks><b>Encoding:</b> UTF-8</remarks>
    internal static void ReadCache(DataAccessor accessor)
    {
        int count = accessor.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            TypeInfoAsset type = new(accessor.ReadNullTerminatedString(), accessor.ReadUInt32(), accessor.ReadGuid());
            RegisterTypeInfoAsset(type);
        }
    }

    /// <remarks><b>Encoding:</b> UTF-8.</remarks>
    internal static void WriteCache(DataAccessor accessor)
    {
        accessor.WriteInt32(TypeInfoAssets.Count);
        foreach (TypeInfoAsset type in TypeInfoAssets)
        {
            accessor.WriteNullTerminatedString(type.Name);
            accessor.WriteUInt32(type.NameHash);
            accessor.WriteGuid(type.Guid);
        }
    }

    private static IFrostbiteType ResolveTypeByIndex(int index)
    {
        return (index & TypeInfoAssetFlag) != 0 ? TypeInfoAssets[index & ~TypeInfoAssetFlag] : Types[index];
    }

    private static void RegisterTypeInfoAsset(TypeInfoAsset type)
    {
        if (type.Guid != Guid.Empty && GuidMapping.ContainsKey(type.Guid))
        {
            return;
        }

        int index = TypeInfoAssets.Count | TypeInfoAssetFlag;

        if (!string.IsNullOrEmpty(type.Name))
        {
            NameMapping.TryAdd(type.Name, index);
        }

        if (type.Guid != Guid.Empty)
        {
            GuidMapping.TryAdd(type.Guid, index);
        }

        if (type.NameHash != uint.MaxValue)
        {
            NameHashMapping.TryAdd(type.NameHash, index);
        }

        TypeInfoAssets.Add(type);
    }

    private static bool TryGetCollectionElementType(MemberInfo member, [NotNullWhen(true)] out Type? elementType)
    {
        if (member is Type { IsConstructedGenericType: true } collectionType
            && collectionType.GetGenericTypeDefinition() == typeof(ObservableCollection<>))
        {
            Type arg = collectionType.GenericTypeArguments[0];
            elementType = arg == typeof(PointerRef) ? GetType("DataContainer")?.Type : arg;
            return elementType is not null;
        }

        elementType = null;
        return false;
    }

    private static void ClearRegistrations()
    {
        NameMapping.Clear();
        NameHashMapping.Clear();
        GuidMapping.Clear();
        Types.Clear();
        TypeInfoAssets.Clear();
    }

    private sealed class SdkAssemblyLoadContext() : AssemblyLoadContext("FrostbiteSdk", true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            return null;
        }
    }
}