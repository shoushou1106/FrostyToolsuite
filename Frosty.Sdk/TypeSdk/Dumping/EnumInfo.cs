using Frosty.Sdk.IO;

namespace Frosty.Sdk.TypeSdk.Dumping;

internal sealed class EnumInfo(EnumInfoData data) : TypeInfo(data)
{
    public override string ReadDefaultValue(MemoryReader reader) => ((EnumInfoData)_data).ReadDefaultValue(reader);
}
