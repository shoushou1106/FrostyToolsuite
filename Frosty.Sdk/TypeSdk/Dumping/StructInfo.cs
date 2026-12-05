using Frosty.Sdk.IO;

namespace Frosty.Sdk.TypeSdk.Dumping;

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