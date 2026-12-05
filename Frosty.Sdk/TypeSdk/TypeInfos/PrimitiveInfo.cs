using Frosty.Sdk.IO;
using Frosty.Sdk.TypeSdk.TypeInfoDatas;

namespace Frosty.Sdk.TypeSdk.TypeInfos;

internal sealed class PrimitiveInfo(PrimitiveInfoData data) : TypeInfo(data)
{
    public override string ReadDefaultValue(MemoryReader reader)
        => ((PrimitiveInfoData)_data).ReadDefaultValue(reader);
}
