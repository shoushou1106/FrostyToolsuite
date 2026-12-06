using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Frosty.Data.Managers;
using Frosty.Data.TypeSdk.Dumping;
using Frosty.Data.TypeSdk.Generation;
using Frosty.Toolkit.Diagnostics;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.Extensions.Logging;

using TypeInfo = Frosty.Data.TypeSdk.Dumping.TypeInfo;

namespace Frosty.Data.TypeSdk;

using Dumping_TypeInfo = Dumping.TypeInfo;

/// <summary>
///     Extracts Frostbite type information from a running game process and compiles it into an SDK assembly.
/// </summary>
public static class TypeSdkGenerator
{
    // TODO: Remove this once all games have their correct pattern
    private static readonly string[] FallbackPatterns =
    [
        "48 8b 05 ?? ?? ?? ?? 48 89 05 ?? ?? ?? ?? 48 8d 05 ?? ?? ?? ?? 48 89 05 ?? ?? ?? ?? E9",
        "48 8b 05 ?? ?? ?? ?? 48 89 41 08 48 89 0d ?? ?? ?? ?? 48 ?? ?? C3",
        "48 8b 05 ?? ?? ?? ?? 48 89 41 08 48 89 0d ?? ?? ?? ?? C3",
        "48 8b 05 ?? ?? ?? ?? 48 89 41 08 48 89 0d ?? ?? ?? ??",
        "48 39 1D ?? ?? ?? ?? ?? ?? 48 8b 43 10" // New games
    ];

    public static bool DumpTypes(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);

        using MemoryReader reader = new(process);
        long typeInfoOffset = FindTypeInfoOffset(reader);
        if (typeInfoOffset <= 0)
        {
            FrostyLogger.Logger.LogError("Offset for TypeInfo not found. Try using a different TypeInfoSignature.");
            return false;
        }

        FrostyLogger.Logger.LogInformation("Dumping types at offset {Offset:X8}", typeInfoOffset);

        string stringsDir = Path.Combine(AppContext.BaseDirectory, "Sdk", "Strings");
        string typeNamesPath = Path.Combine(
            stringsDir,
            string.Create(CultureInfo.InvariantCulture, $"{ProfilesLibrary.InternalName}_types.json"));
        string fieldNamesPath = Path.Combine(
            stringsDir,
            string.Create(CultureInfo.InvariantCulture, $"{ProfilesLibrary.InternalName}_fields.json"));

        TypeStringTable.Reset();

        try
        {
            if (ProfilesLibrary.HasStrippedTypeNames
                && File.Exists(typeNamesPath)
                && File.Exists(fieldNamesPath))
            {
                // Load previously created string file
                HashSet<string>? typeNames = JsonSerializer.Deserialize<HashSet<string>>(
                    File.ReadAllText(typeNamesPath, Encoding.UTF8));
                if (typeNames is null)
                {
                    return false;
                }

                // Create our type mapping
                foreach (string name in typeNames)
                {
                    TypeStringTable.TypeMapping[HashTypeName(name)] = name;
                }

                Dictionary<string, HashSet<string>>? fieldNames =
                    JsonSerializer.Deserialize<Dictionary<string, HashSet<string>>>(
                        File.ReadAllText(fieldNamesPath, Encoding.UTF8));
                if (fieldNames is null)
                {
                    return false;
                }

                // Create our field mapping
                foreach ((string typeKey, HashSet<string> fields) in fieldNames)
                {
                    Dictionary<uint, string> dict = [];
                    foreach (string name in fields)
                    {
                        dict.TryAdd(HashTypeName(name), name);
                    }

                    TypeStringTable.FieldMapping[HashTypeName(typeKey)] = dict;
                }

                TypeStringTable.HasStrings = true;
            }

            reader.Position = typeInfoOffset;
            Dumping.TypeInfo.TypeInfoMapping = [];
            ArrayInfo.Mapping = [];

            Dumping_TypeInfo? typeInfo = Dumping_TypeInfo.ReadTypeInfo(reader);
            do
            {
                typeInfo = typeInfo.GetNextTypeInfo(reader);
            } while (typeInfo is not null);

            Directory.CreateDirectory(stringsDir);

            if (ProfilesLibrary.HasStrippedTypeNames && !TypeStringTable.HasStrings)
            {
                ResolveStrippedNames(stringsDir, typeNamesPath, fieldNamesPath);
            }
            else if (!ProfilesLibrary.HasStrippedTypeNames)
            {
                File.WriteAllText(typeNamesPath, JsonSerializer.Serialize(TypeStringTable.TypeNames), Encoding.UTF8);
                File.WriteAllText(fieldNamesPath, JsonSerializer.Serialize(TypeStringTable.FieldNames), Encoding.UTF8);
            }
        }
        catch
        {
            Dumping_TypeInfo.TypeInfoMapping = null;
            ArrayInfo.Mapping = null;
            TypeInfoData.ResetStructLookupCache();
            throw;
        }
        finally
        {
            TypeStringTable.Reset();
        }

        if (Dumping_TypeInfo.TypeInfoMapping.Count > 0)
        {
            foreach (Dumping_TypeInfo type in Dumping_TypeInfo.TypeInfoMapping.Values)
            {
                if (type is ClassInfo classInfo)
                {
                    classInfo.ReadDefaultValues(reader);
                }
                else if (type is StructInfo structInfo)
                {
                    structInfo.ReadDefaultValues(reader);
                }
            }

            FrostyLogger.Logger.LogInformation("Found {Count} types in game's memory", Dumping_TypeInfo.TypeInfoMapping.Count);
            return true;
        }

        Dumping_TypeInfo.TypeInfoMapping = null;
        ArrayInfo.Mapping = null;
        TypeInfoData.ResetStructLookupCache();
        FrostyLogger.Logger.LogError("No types found in game's memory. The pattern might be wrong.");
        return false;
    }

    public static bool CreateSdk(string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);

        FrostyLogger.Logger.LogInformation("Creating SDK");

        if (Dumping_TypeInfo.TypeInfoMapping is null)
        {
            FrostyLogger.Logger.LogError("No dumped types. Run {Method} before creating the SDK.", nameof(DumpTypes));
            return false;
        }

        string source;
        try
        {
            StringBuilder sb = new();
            sb.AppendLine("#nullable enable");
            sb.AppendLine("using Frosty.Data.Attributes;");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"[assembly: SdkVersion({FileSystemManager.Head})]");
            sb.AppendLine();

            foreach (Dumping_TypeInfo typeInfo in Dumping_TypeInfo.TypeInfoMapping.Values)
            {
                switch (typeInfo)
                {
                    case ClassInfo:
                    case StructInfo:
                    case EnumInfo:
                    case InterfaceInfo:
                    case DelegateInfo:
                    case FunctionInfo:
                    case PrimitiveInfo:
                        typeInfo.CreateType(sb);
                        break;
                }
            }

            source = sb.ToString();
        }
        finally
        {
            Dumping_TypeInfo.TypeInfoMapping = null;
            ArrayInfo.Mapping = null;
            TypeInfoData.ResetStructLookupCache();
        }

        using MemoryStream stream = new();
        EmitResult result = CompileSdk(
            source,
            stream,
            out Compilation outputCompilation,
            out ImmutableArray<Diagnostic> generatorDiagnostics);

        if (!result.Success)
        {
            string baseDir = AppContext.BaseDirectory;
            File.WriteAllLines(
                Path.Combine(baseDir, "Errors.txt"),
                result.Diagnostics.Select(static d =>
                    CSharpDiagnosticFormatter.Instance.Format(d, CultureInfo.InvariantCulture)),
                Encoding.UTF8);
            File.WriteAllLines(
                Path.Combine(baseDir, "Errors_gen.txt"),
                generatorDiagnostics.Select(static d =>
                    CSharpDiagnosticFormatter.Instance.Format(d, CultureInfo.InvariantCulture)),
                Encoding.UTF8);
            FrostyLogger.Logger.LogError("Unable to compile SDK. Check Errors.txt for details.");

            // Write types
            foreach (SyntaxTree tree in outputCompilation.SyntaxTrees)
            {
                if (string.IsNullOrEmpty(tree.FilePath))
                {
                    File.WriteAllText(
                        Path.Combine(baseDir, "DumpedTypes.cs"),
                        tree.GetText().ToString(),
                        Encoding.UTF8);
#if DEBUG
                    continue;
#else
                    break;
#endif
                }

                string generatedPath = Path.Combine(baseDir, tree.FilePath);
                string? generatedDir = Path.GetDirectoryName(generatedPath);
                if (!string.IsNullOrEmpty(generatedDir))
                {
                    Directory.CreateDirectory(generatedDir);
                }

                File.WriteAllText(generatedPath, tree.GetText().ToString(), Encoding.UTF8);
            }

            return false;
        }

        string? directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using (FileStream fileStream = File.Create(filePath))
        {
            fileStream.Write(stream.GetBuffer().AsSpan(0, (int)stream.Length));
        }

        FrostyLogger.Logger.LogInformation("SDK compile successful.");
        return true;
    }

    internal static EmitResult CompileSdk(
        string source,
        Stream peStream,
        out Compilation outputCompilation,
        out ImmutableArray<Diagnostic> generatorDiagnostics)
    {
        SyntaxTree syntaxTree = CSharpSyntaxTree.ParseText(source, encoding: Encoding.UTF8);
        IEnumerable<MetadataReference> references = GetMetadataReferences();

#if DEBUG
        const OptimizationLevel level = OptimizationLevel.Debug;
#else
        const OptimizationLevel level = OptimizationLevel.Release;
#endif

        CSharpCompilation compilation = CSharpCompilation.Create(
            "EbxTypes",
            [syntaxTree],
            references,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                allowUnsafe: false,
                optimizationLevel: level,
                nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(new SdkSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(
            compilation,
            out outputCompilation,
            out generatorDiagnostics);

        return outputCompilation.Emit(peStream);
    }

    /// <summary>
    ///     Computes the 32-bit truncated SHA-256 hash used for stripped Frostbite type and field names.
    /// </summary>
    /// <remarks><b>Encoding:</b> ASCII (lowercased with <see cref="CultureInfo.InvariantCulture" /> plus seed).</remarks>
    public static uint HashTypeName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        Span<byte> hash = stackalloc byte[32];
        // CA1308: Normalize strings to uppercase
#pragma warning disable CA1308
        byte[] bytes = Encoding.ASCII.GetBytes(string.Concat(name.ToLowerInvariant(), ProfilesLibrary.TypeHashSeed));
#pragma warning restore CA1308
        SHA256.HashData(bytes, hash);
        return BinaryPrimitives.ReadUInt32BigEndian(hash[28..]);
    }

    private static long FindTypeInfoOffset(MemoryReader reader)
    {
        nint offset = nint.Zero;

        if (!string.IsNullOrEmpty(ProfilesLibrary.TypeInfoSignature))
        {
            offset = reader.ScanPattern(ProfilesLibrary.TypeInfoSignature);
        }
        else
        {
            // TODO: Remove this once all games have their correct pattern
            foreach (string sig in FallbackPatterns)
            {
                offset = reader.ScanPattern(sig);
                if (offset != nint.Zero)
                {
                    FrostyLogger.Logger.LogInformation(
                        "The TypeInfoSignature is missing, found offset for \"{Signature}\"",
                        sig);
                    break;
                }
            }
        }

        if (offset == nint.Zero)
        {
            return -1;
        }

        reader.Position = offset + 3;
        int newValue = reader.ReadInt32(false);
        reader.Position = offset + 3 + newValue + 4;
        return reader.ReadInt64(false);
    }

    private static void ResolveStrippedNames(string stringsDir, string typeNamesPath, string fieldNamesPath)
    {
        // Try to resolve type hashes from other games.
        foreach (string file in Directory.EnumerateFiles(stringsDir, "*_types.json"))
        {
            HashSet<string>? types = JsonSerializer.Deserialize<HashSet<string>>(
                File.ReadAllText(file, Encoding.UTF8));
            if (types is null)
            {
                continue;
            }

            foreach (string name in types)
            {
                uint hash = HashTypeName(name);
                
                // Continue of type is not used
                if (!TypeStringTable.TypeMapping.TryGetValue(hash, out string? currentName))
                {
                    continue;
                }

                // Add type to our mapping if we haven't resolved it already
                if (string.IsNullOrEmpty(currentName))
                {
                    TypeStringTable.TypeMapping[hash] = name;
                }
                else if (!currentName.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    // A type with this hash was already added, check if it's the same (ignore case)
                    FrostyLogger.Logger.LogInformation(
                        "Duplicate type hash {Hash:X8}. Using \"{CurrentName}\" instead of \"{CandidateName}\".",
                        hash,
                        currentName,
                        name);
                }
            }
        }

        // Try to resolve field hashes from other games.
        foreach (string file in Directory.EnumerateFiles(stringsDir, "*_fields.json"))
        {
            Dictionary<string, HashSet<string>>? mapping =
                JsonSerializer.Deserialize<Dictionary<string, HashSet<string>>>(
                    File.ReadAllText(file, Encoding.UTF8));
            if (mapping is null)
            {
                continue;
            }

            foreach ((string typeKey, HashSet<string> candidateFields) in mapping)
            {
                uint typeHash = HashTypeName(typeKey);
                
                // Only continue if type is used
                if (!TypeStringTable.FieldMapping.TryGetValue(typeHash, out Dictionary<uint, string>? dict))
                {
                    continue;
                }

                foreach (string field in candidateFields)
                {
                    uint fieldHash = HashTypeName(field);
                    
                    // If we haven't already resolved this hash set it
                    if (!dict.TryGetValue(fieldHash, out string? name))
                    {
                        continue;
                    }

                    if (string.IsNullOrEmpty(name))
                    {
                        dict[fieldHash] = field;
                    }
                    else if (!name.Equals(field, StringComparison.OrdinalIgnoreCase))
                    {
                        // A field with this hash was already added, check if it's the same (ignore case)
                        FrostyLogger.Logger.LogInformation(
                            "Duplicate field hash {Hash:X8}. Using \"{CurrentName}\" instead of \"{CandidateName}\".",
                            fieldHash,
                            name,
                            field);
                    }
                }
            }
        }

        TypeStringTable.HasStrings = true;

        List<uint> toRemove = [];
        foreach ((uint key, string value) in TypeStringTable.TypeMapping)
        {
            if (string.IsNullOrEmpty(value))
            {
                toRemove.Add(key);
            }
        }

        FrostyLogger.Logger.LogInformation("Resolved {Count} type names", TypeStringTable.TypeMapping.Count - toRemove.Count);
        FrostyLogger.Logger.LogInformation("{Count} unresolved type names remain", toRemove.Count);

        foreach (uint key in toRemove)
        {
            // Remove entry from dict
            TypeStringTable.TypeMapping.Remove(key);
            TypeStringTable.FieldMapping.Remove(key);
        }

        int totalFieldNames = 0;
        int unresolvedFieldNames = 0;

        foreach (Dictionary<uint, string> mapping in TypeStringTable.FieldMapping.Values)
        {
            toRemove.Clear();

            foreach ((uint key, string value) in mapping)
            {
                totalFieldNames++;
                if (string.IsNullOrEmpty(value))
                {
                    unresolvedFieldNames++;
                    toRemove.Add(key);
                }
            }

            foreach (uint key in toRemove)
            {
                // Remove entry from dict
                mapping.Remove(key);
            }
        }

        FrostyLogger.Logger.LogInformation(
            "Resolved {Count} field names",
            totalFieldNames - unresolvedFieldNames);
        FrostyLogger.Logger.LogInformation("{Count} unresolved field names remain", unresolvedFieldNames);

        TypeStringTable.TypeNames.UnionWith(TypeStringTable.TypeMapping.Values);
        foreach ((uint typeHash, Dictionary<uint, string> fields) in TypeStringTable.FieldMapping)
        {
            TypeStringTable.FieldNames[TypeStringTable.TypeMapping[typeHash]] = [with(StringComparer.Ordinal), .. fields.Values];
        }

        // Save file and reload TypeInfo
        File.WriteAllText(typeNamesPath, JsonSerializer.Serialize(TypeStringTable.TypeNames), Encoding.UTF8);
        File.WriteAllText(fieldNamesPath, JsonSerializer.Serialize(TypeStringTable.FieldNames), Encoding.UTF8);

        // Update the TypeInfo with now hopefully more type names
        foreach (Dumping_TypeInfo typeInfo in Dumping_TypeInfo.TypeInfoMapping!.Values)
        {
            typeInfo.UpdateName();
        }
    }

    private static List<MetadataReference> GetMetadataReferences()
    {
        // Ensure System.ObjectModel (ObservableCollection<>) and System.Linq (SequenceEqual) are loaded.
        _ = typeof(ObservableCollection<>).Assembly;
        _ = typeof(Enumerable).Assembly;

        Assembly[] domainAssemblies = AppDomain.CurrentDomain.GetAssemblies();
        List<MetadataReference> references = new(domainAssemblies.Length);
        HashSet<string> seenLocations = new(StringComparer.OrdinalIgnoreCase);

        // References are read from the file of each loaded assembly.
        // Assemblies without a file are skipped, so single file publish does not work.
        foreach (Assembly assembly in domainAssemblies)
        {
            if (assembly.IsDynamic
                || string.IsNullOrEmpty(assembly.Location)
                || string.Equals(assembly.GetName().Name, "EbxTypes", StringComparison.Ordinal))
            {
                continue;
            }

            if (seenLocations.Add(assembly.Location))
            {
                references.Add(MetadataReference.CreateFromFile(assembly.Location));
            }
        }

        return references;
    }
}
