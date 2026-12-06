using System.Text;

using Frosty.Toolkit.Diagnostics;

using Microsoft.Extensions.Logging;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class ArrayInfo(ArrayInfoData data) : TypeInfo(data)
{
    public static Dictionary<long, long>? Mapping { get; set; }

    public TypeInfo GetTypeInfo()
    {
        return ((ArrayInfoData)_data).GetTypeInfo();
    }

    protected override void Read(MemoryReader reader)
    {
        if (Version < 3)
        {
            long ptr = ((ArrayInfoData)_data).GetTypeInfoPtr();
            if (ptr != 0)
            {
                Mapping!.TryAdd(ptr, _this);
            }
        }

        base.Read(reader);
    }

    public override string ReadDefaultValue(MemoryReader reader)
    {
        long ptr = reader.ReadInt64();
        if (ptr != 0)
        {
            long origPos = reader.Position;
            reader.Position = ptr - 4;
            int count = reader.ReadInt32();
            reader.Position = origPos;
            if (count != 0)
            {
                FrostyLogger.Logger.LogInformation("The default value for the array is not an empty array");
            }
        }

        return "new()";
    }

    public void CreateArrayAttributes(StringBuilder sb)
    {
        _data.CreateType(sb);
    }
}