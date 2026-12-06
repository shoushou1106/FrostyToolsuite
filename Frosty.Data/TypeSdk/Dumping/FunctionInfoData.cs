using System.Globalization;
using System.Text;

using Frosty.Data.Attributes;
using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class FunctionInfoData : TypeInfoData
{
    // Not used, commented out to save performance.
    // private enum Modifier
    // {
    //     None,
    //     Virtual,
    //     Override
    // }

    private readonly List<ParameterInfo> _parameterInfos = [];
    // private Modifier _modifier;

    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        if (ProfilesLibrary.HasStrippedTypeNames && string.IsNullOrEmpty(_name))
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Function_{_nameHash:x8}");
        }

        _ = reader.ReadInt64();
        _ = reader.ReadInt64();
        _ = reader.ReadInt64();
        if (TypeInfo.Version > 3)
        {
            _ = reader.ReadInt64();
            _ = reader.ReadInt64();
        }

        long parameterInfosPtr = reader.ReadInt64();
        // _modifier = (Modifier)reader.ReadInt32();
        if (parameterInfosPtr != 0)
        {
            reader.Position = parameterInfosPtr;
            for (int i = 0; i < _fieldCount; i++)
            {
                ParameterInfo parameter = new();
                parameter.Read(reader);
                _parameterInfos.Add(parameter);
            }
        }
    }

    public override void CreateType(StringBuilder sb)
    {
        base.CreateType(sb);

        string arguments = ParameterInfo.FormatFunctionArguments(_parameterInfos);
        sb.AppendLine(CultureInfo.InvariantCulture, $"[{nameof(FunctionAttribute)}({arguments})]");
        sb.AppendLine(CultureInfo.InvariantCulture, $"public readonly struct {CleanUpName()}");
        sb.AppendLine("{}");
    }
}