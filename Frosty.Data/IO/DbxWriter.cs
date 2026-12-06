using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Xml;

using Frosty.Data.Attributes;
using Frosty.Data.Ebx;
using Frosty.Data.Interfaces;
using Frosty.Data.Managers;
using Frosty.Data.Managers.Entries;
using Frosty.Data.TypeSdk;
using Frosty.Data.Utils;

using static Frosty.Data.TypeSdk.TypeFlags;

namespace Frosty.Data.IO;

/// <summary>
///     Writes an <see cref="EbxPartition" /> as DBX, basically the XML version of EBX.
/// </summary>
/// <remarks><b>Encoding:</b> UTF-8 (the XML document)</remarks>
public sealed class DbxWriter : IDisposable
{
    private const string InstanceGuidName = "__InstanceGuid";
    private const string InstanceIdName = "__Id";

    private static readonly XmlWriterSettings Settings = new()
    {
        Indent = true, IndentChars = "\t", NewLineChars = "\n"
    };

    private readonly XmlWriter _xmlWriter;

    public DbxWriter(string filePath)
    {
        _xmlWriter = XmlWriter.Create(filePath, Settings);
    }

    public DbxWriter(Stream stream)
    {
        _xmlWriter = XmlWriter.Create(stream, Settings);
    }

    public void Dispose()
    {
        _xmlWriter.Dispose();
    }

    /// <summary>
    ///     Writes <paramref name="partition" />, or nothing if it has no instances.
    /// </summary>
    public void Write(EbxPartition partition)
    {
        ArgumentNullException.ThrowIfNull(partition);

        if (!partition.IsValid)
        {
            return;
        }

        _xmlWriter.WriteStartDocument();

        _xmlWriter.WriteStartElement("partition");
        _xmlWriter.WriteAttributeString("guid", partition.PartitionGuid.ToString());
        _xmlWriter.WriteAttributeString("primaryInstance", partition.PrimaryInstanceGuid.ToString());

        foreach (IEbxInstance instance in partition.InternalInstances)
        {
            WriteInstance(instance);
        }

        _xmlWriter.WriteEndElement();
    }

    /// <summary>
    ///     Gets the public instance properties of <paramref name="classType" /> and its base classes,
    ///     sorted by their <see cref="FieldIndexAttribute" /> (-1 without one).
    /// </summary>
    private static List<PropertyInfo> GetClassProperties(Type classType)
    {
        List<PropertyInfo> properties = [];
        for (Type? type = classType; type is not null; type = type.BaseType)
        {
            AddDeclaredProperties(type, properties);
        }

        // A stable sort, so properties without an index keep their order
        return
        [
            .. properties.OrderBy(static property => property.GetCustomAttribute<FieldIndexAttribute>()?.Index ?? -1)
        ];
    }

    private static void AddDeclaredProperties(Type type, List<PropertyInfo> properties)
    {
        properties.AddRange(type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(static property => !property.Name.Equals(InstanceGuidName, StringComparison.Ordinal) &&
                                      !property.Name.Equals(InstanceIdName, StringComparison.Ordinal)));
    }

    private void WriteInstance(IEbxInstance instance)
    {
        Type ebxType = instance.GetType();

        _xmlWriter.WriteStartElement("instance");
        AssetClassGuid guid = instance.InstanceGuid;
        _xmlWriter.WriteAttributeString("guid", guid.ToString());
        _xmlWriter.WriteAttributeString("type",
            string.Create(CultureInfo.InvariantCulture, $"{ebxType.Namespace}.{ebxType.GetName()}"));
        _xmlWriter.WriteAttributeString("exported", guid.IsExported.ToString());

        WriteProperties(GetClassProperties(ebxType), instance, static property => property.GetName());

        _xmlWriter.WriteEndElement();
    }

    private void WriteProperties(List<PropertyInfo> properties, object obj, Func<PropertyInfo, string> getName)
    {
        foreach (PropertyInfo pi in properties)
        {
            EbxFieldMetaAttribute fieldMeta = pi.GetCustomAttribute<EbxFieldMetaAttribute>()!;
            WriteField(fieldMeta.Flags.GetTypeEnum(),
                pi.GetValue(obj)!,
                pi.PropertyType,
                fieldMeta.BaseType,
                getName(pi),
                false,
                pi.GetCustomAttribute<IsTransientAttribute>() is not null,
                pi.GetCustomAttribute<IsHiddenAttribute>() is not null);
        }
    }

    #region Array Writing

    private void WriteArray(string? arrayName, object arrayObj, Type arrayType, Type? arrayBaseType)
    {
        bool isRef = arrayType.GenericTypeArguments[0].Name == "PointerRef";

        Type memberType = isRef ? arrayBaseType! : arrayType.GenericTypeArguments[0];
        TypeFlags.TypeEnum memberTypeEnum = memberType.GetCustomAttribute<EbxTypeMetaAttribute>()!.Flags.GetTypeEnum();

        string typeDisplayName = memberType.GetName();

        _xmlWriter.WriteStartElement("array");
        if (arrayName is not null)
        {
            _xmlWriter.WriteAttributeString("name", arrayName);
        }

        _xmlWriter.WriteAttributeString("type",
            isRef ? string.Create(CultureInfo.InvariantCulture, $"ref({typeDisplayName})") : typeDisplayName);

        foreach (object subValue in (IList)arrayObj)
        {
            WriteField(memberTypeEnum, subValue, subValue.GetType(), null, string.Empty, true);
        }

        _xmlWriter.WriteEndElement();
    }

    #endregion

    #region Struct (Complex) Writing

    private void WriteStruct(string? structName, object structObj, Type structType, bool isArrayItem = false)
    {
        _xmlWriter.WriteStartElement("complex");

        // An array item has neither a type nor a name
        if (!isArrayItem)
        {
            _xmlWriter.WriteAttributeString("type", structObj.GetType().GetName());
            if (structName is not null)
            {
                _xmlWriter.WriteAttributeString("name", structName);
            }
        }

        List<PropertyInfo> structProperties = [];
        AddDeclaredProperties(structType, structProperties);
        WriteProperties(structProperties, structObj, static property => property.Name);

        _xmlWriter.WriteEndElement();
    }

    #endregion

    #region BoxedValueRef Writing

    private void WriteBoxedValueRef(string name, BoxedValueRef boxedValue)
    {
        _xmlWriter.WriteStartElement("boxed");
        _xmlWriter.WriteAttributeString("name", name);

        if (boxedValue.Value is not null)
        {
            _xmlWriter.WriteAttributeString("typeName", boxedValue.Value.GetType().GetName());

            TypeFlags.TypeEnum type = boxedValue.Type;
            if (boxedValue.Category == TypeFlags.CategoryEnum.Array)
            {
                // RIFF EBX stores array in category
                type = TypeFlags.TypeEnum.Array;
            }

            WriteField(type, boxedValue.Value, boxedValue.Value.GetType(), null);
        }

        _xmlWriter.WriteEndElement();
    }

    #endregion

    #region TypeRef Writing

    private void WriteTypeRef(string name, TypeRef typeRef)
    {
        _xmlWriter.WriteStartElement("typeref");
        _xmlWriter.WriteAttributeString("name", name);
        if (typeRef.Name is not null)
        {
            _xmlWriter.WriteAttributeString("typeName", typeRef.Name);
        }

        _xmlWriter.WriteEndElement();
    }

    #endregion

    #region Delegate Writing

    private void WriteDelegate(string name, IDelegate @delegate)
    {
        _xmlWriter.WriteStartElement("delegate");
        _xmlWriter.WriteAttributeString("name", name);
        if (@delegate.FunctionType is not null)
        {
            _xmlWriter.WriteAttributeString("typeName", @delegate.FunctionType.Name);
        }

        _xmlWriter.WriteEndElement();
    }

    #endregion

    #region Field Writing

    /// <summary>
    ///     Casts an EBX field to the requested type. Checks for IPrimitive types.
    /// </summary>
    private static T GetFieldValue<T>(object obj)
    {
        if (obj is not IPrimitive primitive)
        {
            return (T)obj;
        }

        return (T)primitive.ToActualType();
    }

    /// <param name="fieldType">The Frostbite type of the field.</param>
    /// <param name="obj">The value of the field.</param>
    /// <param name="objType">The .NET type of the field.</param>
    /// <param name="arrayBaseType">The element type of the array of pointers.</param>
    /// <param name="fieldName">
    ///     The name of the field, or <see langword="null" /> to write only the value into the current element.
    /// </param>
    /// <param name="isArrayItem">Writes an <c>item</c> element without a name instead of a <c>field</c>.</param>
    /// <param name="isTransient">Marks the field as transient.</param>
    /// <param name="isHidden">Marks the field as hidden.</param>
    private void WriteField(TypeFlags.TypeEnum fieldType,
        object obj,
        Type objType,
        Type? arrayBaseType,
        string? fieldName = null,
        bool isArrayItem = false,
        bool isTransient = false,
        bool isHidden = false)
    {
        // The other types are text, see FormatValue
        // ReSharper disable once SwitchStatementMissingSomeEnumCasesNoDefault
        switch (fieldType)
        {
            case TypeFlags.TypeEnum.Class:
                WriteFieldStart(fieldName, isArrayItem, isTransient, isHidden);
                WritePointerRef((PointerRef)obj);
                WriteFieldEnd(fieldName);
                return;
            case TypeFlags.TypeEnum.Array:
                WriteArray(fieldName, obj, objType, arrayBaseType);
                return;
            case TypeFlags.TypeEnum.Struct:
                WriteStruct(fieldName, obj, objType, isArrayItem);
                return;
            case TypeFlags.TypeEnum.TypeRef:
                WriteTypeRef(fieldName!, GetFieldValue<TypeRef>(obj));
                return;
            case TypeFlags.TypeEnum.Delegate:
                WriteDelegate(fieldName!, (IDelegate)obj);
                return;
            case TypeFlags.TypeEnum.BoxedValueRef:
                WriteBoxedValueRef(fieldName!, GetFieldValue<BoxedValueRef>(obj));
                return;
            case TypeFlags.TypeEnum.Void:
            case TypeFlags.TypeEnum.DbObject:
            case TypeFlags.TypeEnum.Function:
            case TypeFlags.TypeEnum.Interface:
                throw new NotImplementedException(
                    string.Create(CultureInfo.InvariantCulture, $"Not implemented DBX field type: {fieldType}"));
        }

        WriteFieldStart(fieldName, isArrayItem, isTransient, isHidden);
        _xmlWriter.WriteValue(FormatValue(fieldType, obj));
        WriteFieldEnd(fieldName);
    }

    /// <summary>
    ///     Formats a field that is written as text, in the format <see cref="DbxReader" /> parses.
    /// </summary>
    private static string? FormatValue(TypeFlags.TypeEnum fieldType, object obj)
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        return fieldType switch
        {
            TypeFlags.TypeEnum.Boolean => GetFieldValue<bool>(obj).ToString(invariant),
            TypeFlags.TypeEnum.Int8 => GetFieldValue<sbyte>(obj).ToString(invariant),
            TypeFlags.TypeEnum.Int16 => GetFieldValue<short>(obj).ToString(invariant),
            TypeFlags.TypeEnum.Int32 => GetFieldValue<int>(obj).ToString(invariant),
            TypeFlags.TypeEnum.Int64 => GetFieldValue<long>(obj).ToString(invariant),
            TypeFlags.TypeEnum.UInt8 => GetFieldValue<byte>(obj).ToString(invariant),
            TypeFlags.TypeEnum.UInt16 => GetFieldValue<ushort>(obj).ToString(invariant),
            TypeFlags.TypeEnum.UInt32 => GetFieldValue<uint>(obj).ToString(invariant),
            TypeFlags.TypeEnum.UInt64 => GetFieldValue<ulong>(obj).ToString(invariant),
            TypeFlags.TypeEnum.Float32 => GetFieldValue<float>(obj).ToString("0.0######", invariant),
            TypeFlags.TypeEnum.Float64 => GetFieldValue<double>(obj).ToString("0.0##############", invariant),
            // TODO: Temp? Remove potential garbage from strings before writing them
            TypeFlags.TypeEnum.CString or TypeFlags.TypeEnum.String =>
                GetFieldValue<string?>(obj)?.Replace("\v", string.Empty, StringComparison.Ordinal),
            TypeFlags.TypeEnum.FileRef => ((string)GetFieldValue<FileRef>(obj)).Replace("\v", string.Empty,
                StringComparison.Ordinal),
            TypeFlags.TypeEnum.Guid => GetFieldValue<Guid>(obj).ToString("D", invariant),
            // Not Enum.GetName, which returns null for a combination of flags
            TypeFlags.TypeEnum.Enum => ((Enum)GetFieldValue<object>(obj)).ToString(),
            TypeFlags.TypeEnum.ResourceRef => ((ulong)GetFieldValue<ResourceRef>(obj)).ToString("X", invariant),
            TypeFlags.TypeEnum.Sha1 => GetFieldValue<Sha1>(obj).ToString(),
            _ => throw new NotImplementedException(
                string.Create(CultureInfo.InvariantCulture, $"Not implemented DBX field type: {fieldType}"))
        };
    }

    private void WriteFieldStart(string? name, bool isArrayItem, bool isTransient, bool isHidden)
    {
        if (name is null)
        {
            return;
        }

        _xmlWriter.WriteStartElement(isArrayItem ? "item" : "field");
        if (!isArrayItem)
        {
            _xmlWriter.WriteAttributeString("name", name);
        }

        if (isTransient)
        {
            _xmlWriter.WriteAttributeString("transient", isTransient.ToString());
        }

        if (isHidden)
        {
            _xmlWriter.WriteAttributeString("hidden", isHidden.ToString());
        }
    }

    private void WriteFieldEnd(string? name)
    {
        if (name is not null)
        {
            _xmlWriter.WriteEndElement();
        }
    }

    private void WritePointerRef(PointerRef value)
    {
        switch (value.Type)
        {
            case PointerRefType.Internal:
                {
                    _xmlWriter.WriteAttributeString("ref", value.Internal!.InstanceGuid.ToString());
                    break;
                }
            case PointerRefType.External:
                {
                    EbxAssetEntry? entry = AssetManager.GetEbxAssetEntry(value.External.PartitionGuid);
                    if (entry is not null)
                    {
                        _xmlWriter.WriteAttributeString("ref",
                            string.Create(CultureInfo.InvariantCulture,
                                $"{entry.Name}\\{value.External.InstanceGuid}"));
                        _xmlWriter.WriteAttributeString("partitionGuid", entry.Guid.ToString());
                    }
                    else
                    {
                        _xmlWriter.WriteAttributeString("ref", "null");
                        _xmlWriter.WriteAttributeString("partitionGuid", "null");
                    }

                    break;
                }
            case PointerRefType.Null:
            default:
                _xmlWriter.WriteAttributeString("ref", "null");
                break;
        }
    }

    #endregion
}