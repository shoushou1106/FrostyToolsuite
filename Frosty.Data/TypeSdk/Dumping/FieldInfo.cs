using System.Diagnostics;
using System.Globalization;
using System.Text;

using Frosty.Data.Attributes;
using Frosty.Data.Utils;
using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class FieldInfo : IComparable<FieldInfo>
{
    private string? _defaultValue;
    private string _name = string.Empty;
    private uint _nameHash;
    private uint _offset;
    private long _typeInfoPtr;

    public int CompareTo(FieldInfo? other)
    {
        return other is null ? 1 : _offset.CompareTo(other._offset);
    }

    public string GetName()
    {
        return _name;
    }

    public TypeInfo GetTypeInfo()
    {
        return TypeInfo.TypeInfoMapping![_typeInfoPtr];
    }

    public int GetEnumValue()
    {
        return (int)_typeInfoPtr;
    }

    public void Read(MemoryReader reader, uint typeHash, string typeName)
    {
        if (!ProfilesLibrary.HasStrippedTypeNames)
        {
            _name = reader.ReadUtf8StringFromPointer();
        }

        if (TypeInfo.Version > 4)
        {
            _nameHash = reader.ReadUInt32();

            if (ProfilesLibrary.HasStrippedTypeNames && !TypeStringTable.HasStrings)
            {
                if (!TypeStringTable.FieldMapping.TryGetValue(typeHash, out Dictionary<uint, string>? fieldMap))
                {
                    fieldMap = [];
                    TypeStringTable.FieldMapping.Add(typeHash, fieldMap);
                }

                fieldMap.TryAdd(_nameHash, string.Empty);
            }
        }
        else
        {
            _nameHash = (uint)Fnv1.HashString(_name);
        }

        if (!ProfilesLibrary.HasStrippedTypeNames)
        {
            if (!TypeStringTable.FieldNames.TryGetValue(typeName, out HashSet<string>? names))
            {
                names = new HashSet<string>(StringComparer.Ordinal);
                TypeStringTable.FieldNames.Add(typeName, names);
            }

            names.Add(_name);
        }

        // Per-field TypeFlags
        // CreateField currently emits the field type's TypeFlags, throwing away
        _ = reader.ReadUInt16();

        _offset = TypeInfo.Version > 6 ? reader.ReadUInt32() : reader.ReadUInt16();
        _typeInfoPtr = reader.ReadInt64();

        if (!ProfilesLibrary.HasStrippedTypeNames)
        {
            return;
        }

        if (TypeStringTable.HasStrings
            && TypeStringTable.FieldMapping.TryGetValue(typeHash, out Dictionary<uint, string>? dict)
            && dict.TryGetValue(_nameHash, out string? resolvedName))
        {
            Debug.Assert(!string.IsNullOrEmpty(resolvedName));
            _name = resolvedName;
        }
        else
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Field_{_nameHash:x8}");
        }
    }

    public void LoadDefaultValue(MemoryReader reader, long instancePtr)
    {
        _defaultValue = ReadValue(reader, instancePtr);
    }

    public string ReadValue(MemoryReader reader, long instancePtr)
    {
        if (_typeInfoPtr == 0)
        {
            return string.Empty;
        }

        reader.Position = instancePtr + _offset;
        return GetTypeInfo().ReadDefaultValue(reader);
    }

    public void CreateField(StringBuilder sb)
    {
        TypeInfo type = GetTypeInfo();
        string typeName = type.GetFullName();
        TypeFlags flags = type.GetFlags();
        bool isClass = false;

        bool needInit = type is StructInfo or ArrayInfo;

        if (type is ClassInfo)
        {
            typeName = "global::Frosty.Data.Ebx.PointerRef";
            isClass = true;
        }
        else if (type is ArrayInfo arrayInfo)
        {
            type = arrayInfo.GetTypeInfo();
            typeName = type.GetFullName();
            if (type is ClassInfo)
            {
                typeName = "global::Frosty.Data.Ebx.PointerRef";
                isClass = true;
            }

            typeName = string.Create(
                CultureInfo.InvariantCulture,
                $"global::System.Collections.ObjectModel.ObservableCollection<{typeName}>");
        }

        if (string.IsNullOrEmpty(_defaultValue) && needInit)
        {
            // Force initialization for structs and arrays that does not have a default instance.
            _defaultValue = "new()";
        }

        string baseTypeArg = isClass
            ? string.Create(CultureInfo.InvariantCulture, $"typeof({type.GetFullName()})")
            : "null";

        sb.AppendLine(
            CultureInfo.InvariantCulture,
            $"[{nameof(EbxFieldMetaAttribute)}({(ushort)flags}, {_offset}, {baseTypeArg})]");
        sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(NameHashAttribute)}({_nameHash})]");

        string initializer = string.IsNullOrEmpty(_defaultValue)
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $" = {_defaultValue}");

        sb.AppendLine(CultureInfo.InvariantCulture, $"private {typeName} _{_name}{initializer};");
    }

    public void UpdateName(uint typeHash)
    {
        if (ProfilesLibrary.HasStrippedTypeNames
            && TypeStringTable.HasStrings
            && TypeStringTable.FieldMapping.TryGetValue(typeHash, out Dictionary<uint, string>? dict)
            && dict.TryGetValue(_nameHash, out string? resolvedName))
        {
            Debug.Assert(!string.IsNullOrEmpty(resolvedName));
            _name = resolvedName;
        }
    }
}