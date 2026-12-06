using System.Globalization;
using System.Text;

using Frosty.Data.Interfaces;
using Frosty.Data.Utils;
using Frosty.Toolkit.Diagnostics;

using Microsoft.CodeAnalysis.CSharp;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class PrimitiveInfoData : TypeInfoData
{
    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        if (ProfilesLibrary.HasStrippedTypeNames && string.IsNullOrEmpty(_name))
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Primitive_{_nameHash:x8}");
        }
    }

    public string ReadDefaultValue(MemoryReader reader)
    {
        switch (_flags.GetTypeEnum())
        {
            case TypeFlags.TypeEnum.Void:
            case TypeFlags.TypeEnum.String:
                break;
            case TypeFlags.TypeEnum.CString:
                return SymbolDisplay.FormatLiteral(reader.ReadUtf8StringFromPointer(), true);
            case TypeFlags.TypeEnum.FileRef:
                // TODO: Verify FileRef memory layout, not sure about this.
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"new global::Frosty.Data.Ebx.FileRef({SymbolDisplay.FormatLiteral(reader.ReadUtf8StringFromPointer(), true)})");
            case TypeFlags.TypeEnum.Boolean:
                return reader.ReadByte() != 0 ? "true" : "false";
            case TypeFlags.TypeEnum.Int8:
                return ((sbyte)reader.ReadByte()).ToString(CultureInfo.InvariantCulture);
            case TypeFlags.TypeEnum.UInt8:
                return reader.ReadByte().ToString(CultureInfo.InvariantCulture);
            case TypeFlags.TypeEnum.Int16:
                return reader.ReadInt16().ToString(CultureInfo.InvariantCulture);
            case TypeFlags.TypeEnum.UInt16:
                return reader.ReadUInt16().ToString(CultureInfo.InvariantCulture);
            case TypeFlags.TypeEnum.Int32:
                return reader.ReadInt32().ToString(CultureInfo.InvariantCulture);
            case TypeFlags.TypeEnum.UInt32:
                return reader.ReadUInt32().ToString(CultureInfo.InvariantCulture);
            case TypeFlags.TypeEnum.Int64:
                return reader.ReadInt64().ToString(CultureInfo.InvariantCulture);
            case TypeFlags.TypeEnum.UInt64:
                return reader.ReadUInt64().ToString(CultureInfo.InvariantCulture);
            case TypeFlags.TypeEnum.Float32:
                {
                    float value = reader.ReadSingle();
                    if (float.IsNaN(value))
                    {
                        return "float.NaN";
                    }

                    if (float.IsPositiveInfinity(value))
                    {
                        return "float.PositiveInfinity";
                    }

                    if (float.IsNegativeInfinity(value))
                    {
                        return "float.NegativeInfinity";
                    }

                    return string.Create(CultureInfo.InvariantCulture, $"{value}f");
                }
            case TypeFlags.TypeEnum.Float64:
                {
                    double value = reader.ReadDouble();
                    if (double.IsNaN(value))
                    {
                        return "double.NaN";
                    }

                    if (double.IsPositiveInfinity(value))
                    {
                        return "double.PositiveInfinity";
                    }

                    if (double.IsNegativeInfinity(value))
                    {
                        return "double.NegativeInfinity";
                    }

                    return string.Create(CultureInfo.InvariantCulture, $"{value}d");
                }
            case TypeFlags.TypeEnum.Guid:
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"global::System.Guid.Parse(\"{reader.ReadGuid()}\")");
            case TypeFlags.TypeEnum.Sha1:
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"new global::Frosty.Data.Utils.Sha1(\"{reader.ReadSha1()}\")");
            case TypeFlags.TypeEnum.ResourceRef:
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"new global::Frosty.Data.Ebx.ResourceRef({reader.ReadUInt64()})");
            case TypeFlags.TypeEnum.TypeRef:
                {
                    long ptr = reader.ReadInt64();
                    if (ptr == 0 || !TypeInfo.TypeInfoMapping!.TryGetValue(ptr, out TypeInfo? type))
                    {
                        return string.Empty;
                    }

                    string targetTypeName = type is ArrayInfo arrayInfo
                        ? FormatArrayTypeName(arrayInfo)
                        : type.GetFullName();

                    return string.Create(
                        CultureInfo.InvariantCulture,
                        $"new global::Frosty.Data.Ebx.TypeRef(new global::Frosty.Data.TypeSdk.SdkType(typeof({targetTypeName})))");
                }
            case TypeFlags.TypeEnum.BoxedValueRef:
                {
                    long ptr = reader.ReadInt64();
                    long valuePtr = reader.ReadInt64();
                    if (ptr == 0 || valuePtr == 0 || !TypeInfo.TypeInfoMapping!.ContainsKey(ptr))
                    {
                        return string.Empty;
                    }

                    // TODO: Read default BoxedValueRef
                    // reader.Position = valuePtr;
                    // string defaultValue = TypeInfo.TypeInfoMapping[ptr].ReadDefaultValue(reader);

                    return "new global::Frosty.Data.Ebx.BoxedValueRef()";
                }
        }

        return string.Empty;
    }

    public override void CreateType(StringBuilder sb)
    {
        base.CreateType(sb);

        string cleanName = CleanUpName();
        string actualType;
        bool isString = false;

        switch (_flags.GetTypeEnum())
        {
            case TypeFlags.TypeEnum.Void:
                sb.AppendLine(CultureInfo.InvariantCulture, $$"""
                                                              public struct {{cleanName}}
                                                              {
                                                              }
                                                              """);
                return;
            case TypeFlags.TypeEnum.String:
            case TypeFlags.TypeEnum.CString:
                actualType = "global::System.String";
                isString = true;
                break;
            case TypeFlags.TypeEnum.FileRef:
                actualType = "global::Frosty.Data.Ebx.FileRef";
                break;
            case TypeFlags.TypeEnum.Boolean:
                actualType = "global::System.Boolean";
                break;
            case TypeFlags.TypeEnum.Int8:
                actualType = "global::System.SByte";
                break;
            case TypeFlags.TypeEnum.UInt8:
                actualType = "global::System.Byte";
                break;
            case TypeFlags.TypeEnum.Int16:
                actualType = "global::System.Int16";
                break;
            case TypeFlags.TypeEnum.UInt16:
                actualType = "global::System.UInt16";
                break;
            case TypeFlags.TypeEnum.Int32:
                actualType = "global::System.Int32";
                break;
            case TypeFlags.TypeEnum.UInt32:
                actualType = "global::System.UInt32";
                break;
            case TypeFlags.TypeEnum.Int64:
                actualType = "global::System.Int64";
                break;
            case TypeFlags.TypeEnum.UInt64:
                actualType = "global::System.UInt64";
                break;
            case TypeFlags.TypeEnum.Float32:
                actualType = "global::System.Single";
                break;
            case TypeFlags.TypeEnum.Float64:
                actualType = "global::System.Double";
                break;
            case TypeFlags.TypeEnum.Guid:
                actualType = "global::System.Guid";
                break;
            case TypeFlags.TypeEnum.Sha1:
                actualType = "global::Frosty.Data.Utils.Sha1";
                break;
            case TypeFlags.TypeEnum.ResourceRef:
                actualType = "global::Frosty.Data.Ebx.ResourceRef";
                break;
            case TypeFlags.TypeEnum.TypeRef:
                actualType = "global::Frosty.Data.Ebx.TypeRef";
                break;
            case TypeFlags.TypeEnum.BoxedValueRef:
                actualType = "global::Frosty.Data.Ebx.BoxedValueRef";
                break;
            default:
                return;
        }

        string fieldType = isString ? string.Create(CultureInfo.InvariantCulture, $"{actualType}?") : actualType;
        string equalsExpr = isString
            ? "global::System.String.Equals(_value ?? string.Empty, other._value ?? string.Empty, global::System.StringComparison.Ordinal)"
            : "_value.Equals(other._value)";
        string hashExpr = isString
            ? "(_value ?? string.Empty).GetHashCode(global::System.StringComparison.Ordinal)"
            : "_value.GetHashCode()";
        string eqLeftActual = isString
            ? "global::System.String.Equals(left._value ?? string.Empty, right ?? string.Empty, global::System.StringComparison.Ordinal)"
            : "left._value == right";
        string eqActualLeft = isString
            ? "global::System.String.Equals(left ?? string.Empty, right._value ?? string.Empty, global::System.StringComparison.Ordinal)"
            : "left == right._value";

        sb.AppendLine(CultureInfo.InvariantCulture, $$"""
                                                      public struct {{cleanName}} : global::Frosty.Data.Interfaces.{{nameof(IPrimitive)}}, global::System.IEquatable<{{cleanName}}>
                                                      {
                                                          private {{fieldType}} _value;

                                                          public {{cleanName}}()
                                                          {
                                                          }

                                                          public object {{nameof(IPrimitive.ToActualType)}}() => _value{{(isString ? " ?? string.Empty" : string.Empty)}};

                                                          public void {{nameof(IPrimitive.FromActualType)}}(object value)
                                                          {
                                                              if (value is not {{actualType}} typedValue)
                                                              {
                                                                  throw new global::System.ArgumentException("Parameter needs to be of type {{actualType}}", nameof(value));
                                                              }

                                                              _value = typedValue;
                                                          }

                                                          public bool Equals({{cleanName}} other) => {{equalsExpr}};

                                                          public override bool Equals(object? obj) => obj is {{cleanName}} other && Equals(other);

                                                          public override int GetHashCode() => {{hashExpr}};

                                                          public static bool operator ==({{cleanName}} left, {{cleanName}} right) => left.Equals(right);

                                                          public static bool operator !=({{cleanName}} left, {{cleanName}} right) => !left.Equals(right);

                                                          public static bool operator ==({{cleanName}} left, {{fieldType}} right) => {{eqLeftActual}};

                                                          public static bool operator !=({{cleanName}} left, {{fieldType}} right) => !({{eqLeftActual}});

                                                          public static bool operator ==({{fieldType}} left, {{cleanName}} right) => {{eqActualLeft}};

                                                          public static bool operator !=({{fieldType}} left, {{cleanName}} right) => !({{eqActualLeft}});

                                                          public static implicit operator {{actualType}}({{cleanName}} value) => value._value{{(isString ? " ?? string.Empty" : string.Empty)}};

                                                          public static implicit operator {{cleanName}}({{fieldType}} value) => new() { _value = value };
                                                      }
                                                      """);
    }

    private static string FormatArrayTypeName(ArrayInfo arrayInfo)
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"global::System.Collections.ObjectModel.ObservableCollection<{arrayInfo.GetTypeInfo().GetFullName()}>");
    }
}