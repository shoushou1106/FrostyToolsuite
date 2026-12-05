using Frosty.Sdk.IO;
using Frosty.Sdk.TypeSdk.TypeInfos;

namespace Frosty.Sdk.TypeSdk;

internal sealed class MethodInfo
{
    private uint _nameHash;
    private long _unknownPtr;
    private long _functionInfoPtr;

    public FunctionInfo GetFunctionInfo() => (FunctionInfo)TypeInfo.TypeInfoMapping![_functionInfoPtr];

    public FunctionInfo GetFunctionInfo2() => (FunctionInfo)TypeInfo.TypeInfoMapping![_unknownPtr];

    public bool Read(MemoryReader reader)
    {
        _nameHash = reader.ReadUInt32();
        if (_nameHash == 0)
        {
            return false;
        }

        _unknownPtr = reader.ReadInt64();
        _functionInfoPtr = reader.ReadInt64();
        return true;
    }
}
