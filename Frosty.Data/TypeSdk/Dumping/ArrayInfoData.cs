using System.Globalization;
using System.Text;

using Frosty.Data.Attributes;
using Frosty.Toolkit.Diagnostics;

using Microsoft.CodeAnalysis.CSharp;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class ArrayInfoData : TypeInfoData
{
    private long _typeInfoPtr;

    public TypeInfo GetTypeInfo()
    {
        return TypeInfo.TypeInfoMapping![_typeInfoPtr];
    }

    public long GetTypeInfoPtr()
    {
        return _typeInfoPtr;
    }

    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        if (ProfilesLibrary.HasStrippedTypeNames && string.IsNullOrEmpty(_name))
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Array_{_nameHash:x8}");
        }

        _typeInfoPtr = reader.ReadInt64();
    }

    public override void CreateType(StringBuilder sb)
    {
        if (_nameHash != uint.MaxValue)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(ArrayHashAttribute)}({_nameHash})]");
        }

        if (!_guid.Equals(Guid.Empty))
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(ArrayGuidAttribute)}(\"{_guid}\")]");
        }

        if (_signature != 0)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(ArraySignatureAttribute)}({_signature})]");
        }

        if (!string.IsNullOrEmpty(_name))
        {
            sb.AppendLine(
                CultureInfo.InvariantCulture,
                $"[{nameof(ArrayNameAttribute)}({SymbolDisplay.FormatLiteral(_name, true)})]");
        }

        sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(EbxArrayMetaAttribute)}({(ushort)_flags})]");
    }
}