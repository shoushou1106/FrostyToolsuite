using Frosty.Sdk.IO;
using Frosty.Sdk.TypeSdk.TypeInfoDatas;

namespace Frosty.Sdk.TypeSdk.TypeInfos;

internal sealed class StructInfo(StructInfoData data) : TypeInfo(data)
{
    public void ReadDefaultValues(MemoryReader reader) => ((StructInfoData)_data).ReadDefaultValues(reader);

    public override string ReadDefaultValue(MemoryReader reader)
        => ((StructInfoData)_data).ReadDefaultValue(reader);
}
