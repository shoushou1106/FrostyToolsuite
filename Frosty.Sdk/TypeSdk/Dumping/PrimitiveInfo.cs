using Frosty.Sdk.IO;

namespace Frosty.Sdk.TypeSdk.Dumping;

internal sealed class PrimitiveInfo(PrimitiveInfoData data) : TypeInfo(data)
{
    public override string ReadDefaultValue(MemoryReader reader)
    {
        return ((PrimitiveInfoData)_data).ReadDefaultValue(reader);
    }
}