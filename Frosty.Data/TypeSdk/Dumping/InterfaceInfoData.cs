using System.Globalization;
using System.Text;

using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class InterfaceInfoData : TypeInfoData
{
    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        if (ProfilesLibrary.HasStrippedTypeNames && string.IsNullOrEmpty(_name))
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Interface_{_nameHash:x8}");
        }
    }

    public override void CreateType(StringBuilder sb)
    {
        base.CreateType(sb);

        sb.AppendLine(CultureInfo.InvariantCulture, $"public interface {CleanUpName()} {{}}");
    }
}