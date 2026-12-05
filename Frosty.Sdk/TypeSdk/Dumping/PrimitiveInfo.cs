using Frosty.Sdk.IO;

namespace Frosty.Sdk.TypeSdk.Dumping;

internal sealed class PrimitiveInfo(PrimitiveInfoData data) : TypeInfo(data)
{
    public override string ReadDefaultValue(MemoryReader reader)
        => ((PrimitiveInfoData)_data).ReadDefaultValue(reader);
}
