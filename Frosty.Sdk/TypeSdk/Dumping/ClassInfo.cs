using Frosty.Sdk.IO;
using Frosty.Sdk.TypeSdk.TypeInfoDatas;
using Microsoft.Extensions.Logging;

namespace Frosty.Sdk.TypeSdk.TypeInfos;

internal sealed class ClassInfo(ClassInfoData data) : TypeInfo(data)
{
    private long _superClassPtr;
    private long _defaultInstancePtr;

    public ClassInfo? GetSuperClassInfo()
        => GetDirectSuperClassInfo() ?? ((ClassInfoData)_data).GetSuperClassInfo();

    internal ClassInfo? GetDirectSuperClassInfo()
        => _superClassPtr != 0 && TypeInfoMapping!.TryGetValue(_superClassPtr, out TypeInfo? superType)
            ? superType as ClassInfo
            : null;

    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        _superClassPtr = reader.ReadInt64();
        _defaultInstancePtr = reader.ReadInt64();
    }

    public override string ReadDefaultValue(MemoryReader reader)
    {
        long ptr = reader.ReadInt64();
        if (ptr != 0)
        {
            FrostyLogger.Logger.LogWarning("Ignored default value for class in another struct/class");
        }

        return string.Empty;
    }

    public void ReadDefaultValues(MemoryReader reader)
    {
        if (_defaultInstancePtr == 0)
        {
            return;
        }

        reader.Position = _defaultInstancePtr;
        ((ClassInfoData)_data).ReadDefaultValues(reader);
    }

    public int GetFieldCount()
    {
        int fieldCount = ((ClassInfoData)_data).GetFieldCount();
        ClassInfo? superClass = GetSuperClassInfo();
        if (superClass is not null && !ReferenceEquals(superClass, this))
        {
            fieldCount += superClass.GetFieldCount();
        }

        return fieldCount;
    }
}
