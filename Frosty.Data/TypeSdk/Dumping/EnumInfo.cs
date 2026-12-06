using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class EnumInfo(EnumInfoData data) : TypeInfo(data)
{
    public override string ReadDefaultValue(MemoryReader reader)
    {
        return ((EnumInfoData)_data).ReadDefaultValue(reader);
    }
}