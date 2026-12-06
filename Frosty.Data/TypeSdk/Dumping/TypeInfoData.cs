using System.Globalization;
using System.Text;

using Frosty.Data.Attributes;
using Frosty.Toolkit.Diagnostics;

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging;

namespace Frosty.Data.TypeSdk.Dumping;

internal class TypeInfoData
{
    private static Dictionary<long, TypeInfo>? s_structLookupSource;
    private static HashSet<(string NameSpace, string RawName)>? s_structNames;
    protected byte _alignment;
    protected long _arrayInfoPtr;
    protected ushort _fieldCount;
    protected TypeFlags _flags;
    protected Guid _guid;

    protected string _name = string.Empty;
    protected uint _nameHash;
    protected string _nameSpace = string.Empty;
    protected uint _signature;
    protected ushort _size;

    public long TypeInfoPtr { get; set; }

    internal string NameSpace => _nameSpace;
    internal string RawName => _name;

    public static TypeInfoData ReadTypeInfoData(MemoryReader reader)
    {
        string name = string.Empty;
        if (!ProfilesLibrary.HasStrippedTypeNames)
        {
            name = reader.ReadUtf8StringFromPointer();
        }

        uint nameHash = uint.MaxValue;
        if (TypeInfo.Version > 4)
        {
            nameHash = reader.ReadUInt32();

            if (ProfilesLibrary.HasStrippedTypeNames && !TypeStringTable.HasStrings)
            {
                TypeStringTable.TypeMapping.TryAdd(nameHash, string.Empty);
            }
        }

        if (!ProfilesLibrary.HasStrippedTypeNames)
        {
            TypeStringTable.TypeNames.Add(name);
        }

        TypeFlags flags = reader.ReadUInt16();

        TypeInfoData retVal;
        switch (flags.GetTypeEnum())
        {
            case TypeFlags.TypeEnum.Struct:
                retVal = new StructInfoData();
                break;
            case TypeFlags.TypeEnum.Class:
                retVal = new ClassInfoData();
                break;
            case TypeFlags.TypeEnum.Array:
                retVal = new ArrayInfoData();
                break;
            case TypeFlags.TypeEnum.Enum:
                retVal = new EnumInfoData();
                break;
            case TypeFlags.TypeEnum.Function:
                retVal = new FunctionInfoData();
                break;
            case TypeFlags.TypeEnum.Delegate:
                retVal = new DelegateInfoData();
                break;
            case TypeFlags.TypeEnum.Interface:
                retVal = new InterfaceInfoData();
                break;
            case TypeFlags.TypeEnum.Void:
            case TypeFlags.TypeEnum.String:
            case TypeFlags.TypeEnum.CString:
            case TypeFlags.TypeEnum.FileRef:
            case TypeFlags.TypeEnum.Boolean:
            case TypeFlags.TypeEnum.Int8:
            case TypeFlags.TypeEnum.UInt8:
            case TypeFlags.TypeEnum.Int16:
            case TypeFlags.TypeEnum.UInt16:
            case TypeFlags.TypeEnum.Int32:
            case TypeFlags.TypeEnum.UInt32:
            case TypeFlags.TypeEnum.Int64:
            case TypeFlags.TypeEnum.UInt64:
            case TypeFlags.TypeEnum.Float32:
            case TypeFlags.TypeEnum.Float64:
            case TypeFlags.TypeEnum.Guid:
            case TypeFlags.TypeEnum.Sha1:
            case TypeFlags.TypeEnum.ResourceRef:
            case TypeFlags.TypeEnum.TypeRef:
            case TypeFlags.TypeEnum.BoxedValueRef:
                retVal = new PrimitiveInfoData();
                break;
            default:
                retVal = new TypeInfoData();
                FrostyLogger.Logger.LogWarning("Type not implemented: {Type}", flags.GetTypeEnum());
                break;
        }

        if (ProfilesLibrary.HasStrippedTypeNames
            && TypeStringTable.HasStrings
            && TypeStringTable.TypeMapping.TryGetValue(nameHash, out string? resolvedName))
        {
            name = resolvedName;
        }

        retVal._name = name;
        retVal._nameHash = nameHash;
        retVal._flags = flags;

        retVal.Read(reader);
        return retVal;
    }

    protected virtual void Read(MemoryReader reader)
    {
        _size = reader.ReadUInt16();

        if (TypeInfo.Version > 4)
        {
            _guid = reader.ReadGuid();
        }

        long nameSpaceOffset = reader.ReadInt64();
        if (nameSpaceOffset != 0)
        {
            long curPos = reader.Position;
            reader.Position = nameSpaceOffset;
            _nameSpace = reader.ReadUtf8StringFromPointer();
            reader.Position = curPos;
        }

        if (TypeInfo.Version > 2)
        {
            _arrayInfoPtr = reader.ReadInt64();
        }

        _alignment = reader.ReadByte();
        _fieldCount = TypeInfo.Version > 1 ? reader.ReadUInt16() : reader.ReadByte();
        if (TypeInfo.Version > 5)
        {
            _signature = reader.ReadUInt32();
        }
    }

    public void SetGuid(Guid guid)
    {
        _guid = guid;
    }

    public TypeFlags GetFlags()
    {
        return _flags;
    }

    public void CreateNamespace(StringBuilder sb)
    {
        if (string.IsNullOrEmpty(_nameSpace))
        {
            sb.AppendLine("namespace Frostbite");
        }
        else
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"namespace Frostbite.{_nameSpace}");
        }

        sb.AppendLine("{");
    }

    public int WriteOuterTypesOpen(StringBuilder sb)
    {
        if (!_name.Contains("::", StringComparison.Ordinal))
        {
            return 0;
        }

        string[] segments = _name.Split("::");
        int outerCount = segments.Length - 1;
        for (int i = 0; i < outerCount; i++)
        {
            string outerRawName = string.Join("::", segments.AsSpan(0, i + 1));
            string typeKeyword = IsStructContainer(_nameSpace, outerRawName) ? "struct" : "class";
            sb.AppendLine(CultureInfo.InvariantCulture, $"public partial {typeKeyword} {SanitizeSegment(segments[i])}");
            sb.AppendLine("{");
        }

        return outerCount;
    }

    public static void WriteOuterTypesClose(StringBuilder sb, int outerCount)
    {
        for (int i = 0; i < outerCount; i++)
        {
            sb.AppendLine("}");
        }
    }

    public virtual void CreateType(StringBuilder sb)
    {
        sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(TypeOffsetAttribute)}(0x{TypeInfoPtr:X})]");
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"[{nameof(EbxTypeMetaAttribute)}({(ushort)_flags}, {_alignment}, {_size})]");
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"[{nameof(DisplayNameAttribute)}({SymbolDisplay.FormatLiteral(_name, true)})]");

        if (_nameHash != uint.MaxValue)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(NameHashAttribute)}({_nameHash})]");
        }

        if (!_guid.Equals(Guid.Empty))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(GuidAttribute)}(\"{_guid}\")]");
        }

        if (_signature != 0)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(SignatureAttribute)}({_signature})]");
        }

        if (_arrayInfoPtr != 0
            && TypeInfo.TypeInfoMapping!.TryGetValue(_arrayInfoPtr, out TypeInfo? value)
            && value is ArrayInfo arrayInfo)
        {
            arrayInfo.CreateArrayAttributes(sb);
        }
    }

    public string CleanUpName()
    {
        return CleanUpString(_name);
    }

    internal static string EscapeIdentifier(string identifier)
    {
        return SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None
            ? string.Create(CultureInfo.InvariantCulture, $"@{identifier}")
            : identifier;
    }

    internal static void ResetStructLookupCache()
    {
        s_structLookupSource = null;
        s_structNames = null;
    }

    protected static string CleanUpString(string name)
    {
        int lastSeparator = name.LastIndexOf("::", StringComparison.Ordinal);
        string leaf = lastSeparator >= 0 ? name[(lastSeparator + 2)..] : name;
        return SanitizeSegment(leaf);
    }

    public void SetArrayInfoPtr(long arrayInfoPtr)
    {
        _arrayInfoPtr = arrayInfoPtr;
    }

    public string GetFullName()
    {
        string qualifiedType = _name.Contains("::", StringComparison.Ordinal)
            ? string.Join('.', Array.ConvertAll(_name.Split("::"), SanitizeSegment))
            : SanitizeSegment(_name);

        return string.IsNullOrEmpty(_nameSpace)
            ? string.Create(CultureInfo.InvariantCulture, $"global::Frostbite.{qualifiedType}")
            : string.Create(CultureInfo.InvariantCulture, $"global::Frostbite.{_nameSpace}.{qualifiedType}");
    }

    private static string SanitizeSegment(string segment)
    {
        if (segment == "char")
        {
            return "Char";
        }

        // Delegate/function syntax
        string cleaned = segment
            .Replace("(", "_", StringComparison.Ordinal)
            .Replace(" ", "_", StringComparison.Ordinal)
            .Replace(")", string.Empty, StringComparison.Ordinal)
            .Replace("[]", "_Array", StringComparison.Ordinal)
            .Replace(",", "_", StringComparison.Ordinal)
            .Replace(':', '_')
            .Replace('<', '_')
            .Replace('>', '_');

        return EscapeIdentifier(cleaned);
    }

    private static bool IsStructContainer(string nameSpace, string rawOuterName)
    {
        Dictionary<long, TypeInfo>? mapping = TypeInfo.TypeInfoMapping;
        if (mapping is null)
        {
            return false;
        }

        if (!ReferenceEquals(s_structLookupSource, mapping) || s_structNames is null)
        {
            HashSet<(string NameSpace, string RawName)> structNames = [];
            foreach (TypeInfo info in mapping.Values)
            {
                if (info is StructInfo)
                {
                    structNames.Add((info.Data.NameSpace, info.Data.RawName));
                }
            }

            s_structNames = structNames;
            s_structLookupSource = mapping;
        }

        return s_structNames.Contains((nameSpace, rawOuterName));
    }

    public virtual void UpdateName()
    {
        if (ProfilesLibrary.HasStrippedTypeNames
            && TypeStringTable.HasStrings
            && TypeStringTable.TypeMapping.TryGetValue(_nameHash, out string? resolvedName))
        {
            _name = resolvedName;
        }
    }
}