using System.Globalization;
using System.Text;

using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class EnumInfoData : TypeInfoData
{
    private readonly List<FieldInfo> _fieldInfos = [];

    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        if (ProfilesLibrary.HasStrippedTypeNames && string.IsNullOrEmpty(_name))
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Enum_{_nameHash:x8}");
        }

        if (TypeInfo.Version > 6)
        {
            // Repeated name
            _ = reader.ReadInt64();
        }

        long fieldInfosPtr = reader.ReadInt64();
        if (fieldInfosPtr == 0)
        {
            return;
        }

        reader.Position = fieldInfosPtr;
        for (int i = 0; i < _fieldCount; i++)
        {
            FieldInfo field = new();
            field.Read(reader, _nameHash, _name);
            _fieldInfos.Add(field);
        }
    }

    public string ReadDefaultValue(MemoryReader reader)
    {
        int value = reader.ReadInt32();
        string? strValue = _fieldInfos.FirstOrDefault(field => field.GetEnumValue() == value)?.GetName();
        if (string.IsNullOrEmpty(strValue))
        {
            return string.Create(CultureInfo.InvariantCulture, $"({GetFullName()})({value})");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{GetFullName()}.{EscapeIdentifier(strValue)}");
    }

    public override void CreateType(StringBuilder sb)
    {
        base.CreateType(sb);

        // TODO:
        // Warning: Written by AI
        // Verify against real Frostbite dumps and DBX files whether TypeFlags.Flags.FlagsEnum should emit
        // [global::System.FlagsAttribute] (affects Enum.ToString() formatting in DbxWriter).
        sb.AppendLine(CultureInfo.InvariantCulture, $"public enum {CleanUpName()}");
        sb.AppendLine("{");

        foreach (FieldInfo fieldInfo in _fieldInfos)
        {
            sb.AppendLine(
                CultureInfo.InvariantCulture,
                $"{EscapeIdentifier(fieldInfo.GetName())} = {fieldInfo.GetEnumValue()},");
        }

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