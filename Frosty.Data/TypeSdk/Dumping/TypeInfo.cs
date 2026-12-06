using System.Text;

using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal class TypeInfo(TypeInfoData data)
{
    protected readonly TypeInfoData _data = data;
    private long _next;

    protected long _this;

    public static int Version
    {
        get
        {
            if (ProfilesLibrary.FrostbiteVersion <= "2014.1")
            {
                // 2013.2, 2014.1
                return 1;
            }

            if (ProfilesLibrary.FrostbiteVersion <= "2014.4.18")
            {
                // ushort FieldCount
                // 2014.4.11, 2014.4.17, 2014.4.18
                return 2;
            }

            if (ProfilesLibrary.FrostbiteVersion <= "2015.4.6")
            {
                // ArrayInfo in TypeInfoData
                // 2015.4, 2015.4.6
                return 3;
            }

            if (ProfilesLibrary.FrostbiteVersion <= "2016.4.7")
            {
                // Signature Guid in TypeInfo
                // 2016.4.1, 2016.4.4, 2016.4.7, (2018.0 (BFV), 2019-PR5 (SWBF2) -> Changed to 2016.4.4)
                return 4;
            }

            if (ProfilesLibrary.FrostbiteVersion <= "2018.2")
            {
                // Guid and NameHash in TypeInfoData
                // 2017.3, 2017.7, 2018.0, 2018.2
                return 5;
            }

            // Prev TypeInfo and Signature as uint in TypeInfoData
            // 2019.0, 2020.0, 2021.1.1, 2021.2.0, 2021.2.3
            return ProfilesLibrary.FrostbiteVersion <= "2021.2.3"
                ? 6
                // Prev TypeInfo and Signature as uint in TypeInfoData
                // 2019.0, 2020.0, 2021.1.1, 2021.2.0, 2021.2.3
                : 7;
        }
    }

    public static Dictionary<long, TypeInfo>? TypeInfoMapping { get; set; }

    internal long TypeInfoPtr => _this;

    internal TypeInfoData Data => _data;

    public static TypeInfo ReadTypeInfo(MemoryReader reader)
    {
        long startPos = reader.Position;
        long typeInfoDataOffset = reader.ReadInt64();
        long curPos = reader.Position;

        reader.Position = typeInfoDataOffset;
        TypeInfoData data = TypeInfoData.ReadTypeInfoData(reader);
        reader.Position = curPos;

        TypeInfo retVal = CreateTypeInfo(data);
        retVal._this = startPos;
        retVal.Read(reader);

        TypeInfoMapping!.Add(startPos, retVal);
        return retVal;
    }

    public static TypeInfo CreateTypeInfo(TypeInfoData data)
    {
        return data switch
        {
            StructInfoData structData => new StructInfo(structData),
            ClassInfoData classData => new ClassInfo(classData),
            ArrayInfoData arrayData => new ArrayInfo(arrayData),
            EnumInfoData enumData => new EnumInfo(enumData),
            FunctionInfoData functionData => new FunctionInfo(functionData),
            DelegateInfoData delegateData => new DelegateInfo(delegateData),
            InterfaceInfoData interfaceData => new InterfaceInfo(interfaceData),
            PrimitiveInfoData primitiveData => new PrimitiveInfo(primitiveData),
            _ => new TypeInfo(data)
        };
    }

    protected virtual void Read(MemoryReader reader)
    {
        if (Version > 5)
        {
            // Previous
            _ = reader.ReadInt64();
        }

        _next = reader.ReadInt64();

        if (Version == 4)
        {
            _data.SetGuid(reader.ReadGuid());
        }

        if (Version is 4 or 5)
        {
            // Signature
            _ = reader.ReadGuid();
        }

        _ = reader.ReadUInt16(); // ID
        _ = reader.ReadUInt16(); // Flags
    }

    public virtual string ReadDefaultValue(MemoryReader reader)
    {
        return string.Empty;
    }

    public TypeInfo? GetNextTypeInfo(MemoryReader reader)
    {
        if (_next == 0)
        {
            return null;
        }

        reader.Position = _next;
        return ReadTypeInfo(reader);
    }

    public string GetName()
    {
        return _data.CleanUpName();
    }

    public string GetFullName()
    {
        return _data.GetFullName();
    }

    public TypeFlags GetFlags()
    {
        return _data.GetFlags();
    }

    public void CreateType(StringBuilder sb)
    {
        _data.CreateNamespace(sb);
        int outerCount = _data.WriteOuterTypesOpen(sb);

        if (Version < 3 && ArrayInfo.Mapping!.TryGetValue(_this, out long arrayInfoPtr))
        {
            _data.SetArrayInfoPtr(arrayInfoPtr);
        }

        _data.TypeInfoPtr = _this;
        _data.CreateType(sb);

        TypeInfoData.WriteOuterTypesClose(sb, outerCount);
        sb.AppendLine("}");
    }

    public void UpdateName()
    {
        _data.UpdateName();
    }
}