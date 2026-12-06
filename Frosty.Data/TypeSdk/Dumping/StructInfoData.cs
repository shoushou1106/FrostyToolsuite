using System.Globalization;
using System.Text;

using Frosty.Data.Attributes;
using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class StructInfoData : TypeInfoData
{
    private readonly List<FieldInfo> _fieldInfos = [];
    private long _defaultValuePtr;

    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        if (ProfilesLibrary.HasStrippedTypeNames && string.IsNullOrEmpty(_name))
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Struct_{_nameHash:x8}");
        }

        if (TypeInfo.Version > 2)
        {
            _ = reader.ReadInt64();
            _ = reader.ReadInt64();
            if (TypeInfo.Version > 3)
            {
                _ = reader.ReadInt64();
                _ = reader.ReadInt64();
                if (TypeInfo.Version > 4)
                {
                    _ = reader.ReadInt64();
                }
            }
        }

        _defaultValuePtr = reader.ReadInt64();
        long fieldInfosPtr = reader.ReadInt64();

        if (fieldInfosPtr != 0)
        {
            reader.Position = fieldInfosPtr;
            for (int i = 0; i < _fieldCount; i++)
            {
                FieldInfo field = new();
                field.Read(reader, _nameHash, _name);
                _fieldInfos.Add(field);
            }
        }
    }

    public void ReadDefaultValues(MemoryReader reader)
    {
        if (_defaultValuePtr == 0)
        {
            return;
        }

        foreach (FieldInfo fieldInfo in _fieldInfos)
        {
            fieldInfo.LoadDefaultValue(reader, _defaultValuePtr);
        }
    }

    public string ReadDefaultValue(MemoryReader reader)
    {
        StringBuilder sb = new();
        sb.AppendLine("new()");
        sb.AppendLine("{");

        long curPos = reader.Position;
        foreach (FieldInfo fieldInfo in _fieldInfos)
        {
            string defaultValue = fieldInfo.ReadValue(reader, curPos);
            if (!string.IsNullOrEmpty(defaultValue))
            {
                sb.AppendLine(
                    CultureInfo.InvariantCulture,
                    $"{EscapeIdentifier(fieldInfo.GetName())} = {defaultValue},");
            }
        }

        sb.Append('}');

        return sb.ToString();
    }

    public override void CreateType(StringBuilder sb)
    {
        base.CreateType(sb);

        string name = CleanUpName();
        sb.AppendLine(CultureInfo.InvariantCulture, $"public partial struct {name}");
        sb.AppendLine("{");

        _fieldInfos.Sort();
        for (int i = 0; i < _fieldInfos.Count; i++)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(FieldIndexAttribute)}({i})]");
            _fieldInfos[i].CreateField(sb);
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"public {name}() {{}}");
        sb.AppendLine("}");
    }

    public override void UpdateName()
    {
        base.UpdateName();

        foreach (FieldInfo fieldInfo in _fieldInfos)
        {
            fieldInfo.UpdateName(_nameHash);
        }
    }
}