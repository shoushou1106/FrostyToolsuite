using System.Globalization;
using System.Text;

using Frosty.Sdk.Attributes;
using Frosty.Sdk.IO;
using Frosty.Sdk.TypeSdk.TypeInfos;

namespace Frosty.Sdk.TypeSdk.TypeInfoDatas;

internal sealed class ClassInfoData : TypeInfoData
{
    private long _superClassPtr;
    private readonly List<FieldInfo> _fieldInfos = [];

    public ClassInfo? GetSuperClassInfo()
    {
        if (_superClassPtr != 0 && TypeInfo.TypeInfoMapping!.TryGetValue(_superClassPtr, out TypeInfo? superType))
        {
            return superType as ClassInfo;
        }

        if (TypeInfoPtr != 0
            && TypeInfo.TypeInfoMapping!.TryGetValue(TypeInfoPtr, out TypeInfo? selfType)
            && selfType is ClassInfo selfClassInfo)
        {
            return selfClassInfo.GetDirectSuperClassInfo();
        }

        return null;
    }

    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        if (ProfilesLibrary.HasStrippedTypeNames && string.IsNullOrEmpty(_name))
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Class_{_nameHash:x8}");
        }

        _superClassPtr = reader.ReadInt64();
        if (TypeInfo.Version < 3)
        {
            _ = reader.ReadInt64();
        }

        long fieldInfosPtr = reader.ReadInt64();
        // methodInfosPtr (TypeInfo.Version > 5) — see MethodInfo and TODO in CreateType.
        _ = reader.ReadInt64();

        if (fieldInfosPtr != 0)
        {
            reader.Position = fieldInfosPtr;
            for (int i = 0; i < _fieldCount; i++)
            {
                FieldInfo field = new();
                field.Read(reader, _nameHash, _name);
                _fieldInfos.Add(field);
            }
        }
        
        // TODO: What to do with functions (MethodInfo)
        // Code is commented because not actually used and wasting performance
        // if (TypeInfo.Version > 5 && methodInfosPtr != 0)
        // {
        //     reader.Position = methodInfosPtr;
        //     while (true)
        //     {
        //         MethodInfo methodInfo = new();
        //         if (!methodInfo.Read(reader))
        //         {
        //             break;
        //         }
        //
        //         _methodInfos.Add(methodInfo);
        //     }
        // }
    }

    public void ReadDefaultValues(MemoryReader reader)
    {
        long curPos = reader.Position;
        foreach (FieldInfo field in _fieldInfos)
        {
            field.LoadDefaultValue(reader, curPos);
        }
    }

    public override void CreateType(StringBuilder sb)
    {
        base.CreateType(sb);

        string cleanName = CleanUpName();
        sb.Append(CultureInfo.InvariantCulture, $"public partial class {cleanName}");

        int superClassFieldCount = 0;
        ClassInfo? superClass = GetSuperClassInfo();
        if (superClass is not null && superClass.TypeInfoPtr != TypeInfoPtr)
        {
            superClassFieldCount = superClass.GetFieldCount();
            sb.Append(CultureInfo.InvariantCulture, $" : {superClass.GetFullName()}");
        }

        sb.AppendLine();
        sb.AppendLine("{");

        _fieldInfos.Sort();
        for (int i = 0; i < _fieldInfos.Count; i++)
        {
            sb.AppendLine(
                CultureInfo.InvariantCulture,
                $"[{nameof(FieldIndexAttribute)}({i + superClassFieldCount})]");
            _fieldInfos[i].CreateField(sb);
        }

        // TODO: What to do with functions (MethodInfo)
        // Code is commented because not actually used and wasting performance
        // foreach (MethodInfo method in _methodInfos)
        // {
        //     method.GetFunctionInfo().CreateType(sb);
        // }

        sb.AppendLine("}");
    }

    public int GetFieldCount() => _fieldCount;

    public override void UpdateName()
    {
        base.UpdateName();

        foreach (FieldInfo fieldInfo in _fieldInfos)
        {
            fieldInfo.UpdateName(_nameHash);
        }
    }
}
