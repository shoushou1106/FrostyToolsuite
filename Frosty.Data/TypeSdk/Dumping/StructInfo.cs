using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class StructInfo(StructInfoData data) : TypeInfo(data)
{
    public void ReadDefaultValues(MemoryReader reader)
    {
        ((StructInfoData)_data).ReadDefaultValues(reader);
    }

    public override string ReadDefaultValue(MemoryReader reader)
    {
        return ((StructInfoData)_data).ReadDefaultValue(reader);
    }
}