using System.Globalization;
using System.Text;

using Frosty.Sdk.IO;
using Frosty.Sdk.TypeSdk.TypeInfos;

namespace Frosty.Sdk.TypeSdk;

internal sealed class ParameterInfo
{
    private long _typeInfoPtr;
    private byte _type;

    public TypeInfo GetTypeInfo() => TypeInfo.TypeInfoMapping![_typeInfoPtr];

    public void Read(MemoryReader reader)
    {
        // Parameter name pointer (not emitted into FunctionAttribute).
        _ = reader.ReadInt64();
        _typeInfoPtr = reader.ReadInt64();
        _type = reader.ReadByte();
        if (TypeInfo.Version > 3)
        {
            // Default value pointer (not emitted into FunctionAttribute).
            _ = reader.ReadInt64();
        }
    }

    public static string FormatFunctionArguments(IEnumerable<ParameterInfo> parameters)
    {
        StringBuilder argumentTypes = new();

        foreach (ParameterInfo parameterInfo in parameters)
        {
            TypeInfo type = parameterInfo.GetTypeInfo();
            string typeName = type is ArrayInfo array
                ? string.Create(CultureInfo.InvariantCulture, $"ObservableCollection<{array.GetTypeInfo().GetName()}>")
                : type.GetName();

            switch (parameterInfo._type)
            {
                case 0:
                case 1:
                    AppendArgument(argumentTypes, typeName, isPointer: false);
                    break;
                case 2:
                case 3:
                    AppendArgument(argumentTypes, typeName, isPointer: true);
                    break;
            }
        }

        return argumentTypes.ToString();
    }

    private static void AppendArgument(StringBuilder builder, string typeName, bool isPointer)
    {
        if (builder.Length > 0)
        {
            builder.Append(", ");
        }

        builder.Append(CultureInfo.InvariantCulture, $"\"{typeName}{(isPointer ? "*" : string.Empty)}\"");
    }
}
