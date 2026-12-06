using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class MethodInfo
{
    private long _functionInfoPtr;
    private uint _nameHash;
    private long _unknownPtr;

    public FunctionInfo GetFunctionInfo()
    {
        return (FunctionInfo)TypeInfo.TypeInfoMapping![_functionInfoPtr];
    }

    public FunctionInfo GetFunctionInfo2()
    {
        return (FunctionInfo)TypeInfo.TypeInfoMapping![_unknownPtr];
    }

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