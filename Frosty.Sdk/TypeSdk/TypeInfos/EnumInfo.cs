using Frosty.Sdk.IO;
using Frosty.Sdk.TypeSdk.TypeInfoDatas;

namespace Frosty.Sdk.TypeSdk.TypeInfos;

internal sealed class EnumInfo(EnumInfoData data) : TypeInfo(data)
{
    public override string ReadDefaultValue(MemoryReader reader) => ((EnumInfoData)_data).ReadDefaultValue(reader);
}
