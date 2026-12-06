using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using Frosty.Data.TypeSdk.Dumping;

using Microsoft.CodeAnalysis;

namespace Frosty.Data.TypeSdk.Generation;

internal sealed partial class SdkSourceGenerator
{
    private static void CreateINotifyPropertyChanged(SourceProductionContext context, TypeContext typeContext)
    {
        string typeKind = typeContext.IsValueType ? "struct" : "class";
        string modifier = typeContext.IsValueType ? "private" : "protected";
        string header = BuildHeader(typeContext);

        string source = string.Create(CultureInfo.InvariantCulture, $$"""
                                                                      {{header}}public partial {{typeKind}} {{typeContext.Name}} : global::System.ComponentModel.INotifyPropertyChanged
                                                                      {
                                                                          public event global::System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

                                                                          {{modifier}} void OnPropertyChanged([global::System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
                                                                          {
                                                                              PropertyChanged?.Invoke(this, new global::System.ComponentModel.PropertyChangedEventArgs(propertyName));
                                                                          }

                                                                          {{modifier}} bool SetField<T>(ref T field, T value, [global::System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
                                                                          {
                                                                              if (global::System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, value))
                                                                              {
                                                                                  return false;
                                                                              }

                                                                              field = value;
                                                                              OnPropertyChanged(propertyName);
                                                                              return true;
                                                                          }
                                                                      }{{GetContainingTypesEnd(typeContext)}}
                                                                      """);

        context.AddSource(
            string.Create(CultureInfo.InvariantCulture, $"{GetQualifiedName(typeContext)}.INotifyPropertyChanged.g.cs"),
            source);
    }

    private static void CreateProperties(
        SourceProductionContext context,
        TypeContext typeContext,
        ImmutableDictionary<string, ImmutableDictionary<string, MetaProperty>> metaMap)
    {
        metaMap.TryGetValue(typeContext.Name, out ImmutableDictionary<string, MetaProperty>? typeMeta);
        if (typeContext.Fields.IsEmpty && typeMeta is null)
        {
            return;
        }

        string header = BuildHeader(
            typeContext,
            "using Frosty.Data.Attributes;",
            "using Frosty.Data.TypeSdk;");

        string typeName = TypeInfoData.EscapeIdentifier(typeContext.Name);
        StringBuilder sb = new();
        sb.Append(header);
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"public partial {(typeContext.IsValueType ? "struct" : "class")} {typeName}");
        sb.Append('{');

        HashSet<string> existingProperties = new(
            typeContext.Fields.Length + typeContext.BasePropertyNames.Length,
            StringComparer.Ordinal);
        foreach (string baseProp in typeContext.BasePropertyNames)
        {
            existingProperties.Add(baseProp);
        }

        foreach (FieldContext field in typeContext.Fields)
        {
            // Generated fields are the Frostbite name with one _ prefix, which itself may start with _
            string rawName = field.Name[1..];
            existingProperties.Add(rawName);
            string escapedPropertyName = TypeInfoData.EscapeIdentifier(rawName);
            string escapedFieldName = TypeInfoData.EscapeIdentifier(field.Name);

            sb.AppendLine();
            foreach (string attr in field.Attributes)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"    [{attr}]");
            }

            if (typeMeta is not null && typeMeta.TryGetValue(rawName, out MetaProperty metaProp) && metaProp.IsOverride)
            {
                foreach (string attrList in metaProp.KeptAttributeLists)
                {
                    sb.AppendLine(CultureInfo.InvariantCulture, $"    {attrList}");
                }
            }

            sb.AppendLine(CultureInfo.InvariantCulture, $$"""
                                                              public {{field.Type}} {{escapedPropertyName}}
                                                              {
                                                                  get => {{escapedFieldName}};
                                                                  set => SetField(ref {{escapedFieldName}}, value);
                                                              }
                                                          """);
        }

        if (typeMeta is not null)
        {
            foreach (MetaProperty addedProp in typeMeta.Values)
            {
                if (addedProp.IsOverride)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(addedProp.DependsOnProperty)
                    && !existingProperties.Contains(addedProp.DependsOnProperty))
                {
                    // Dependent property does not exist in this game
                    continue;
                }

                sb.AppendLine();
                sb.Append(addedProp.Content);
            }
        }

        sb.AppendLine();
        sb.Append('}');
        sb.Append(GetContainingTypesEnd(typeContext));

        context.AddSource(
            string.Create(CultureInfo.InvariantCulture, $"{GetQualifiedName(typeContext)}.Properties.g.cs"),
            sb.ToString());
    }

    private static void CreateStructOverrides(SourceProductionContext context, TypeContext structContext)
    {
        bool hasCollectionField = structContext.Fields.Any(static field => field.IsCollection);
        string header = hasCollectionField
            ? BuildHeader(structContext, "using System.Linq;")
            : BuildHeader(structContext);

        string equalsExpression = string.Join(" && ", structContext.Fields.Select(static field =>
            field.IsCollection
                ? string.Create(CultureInfo.InvariantCulture, $"{field.Name}.SequenceEqual(other.{field.Name})")
                : string.Create(CultureInfo.InvariantCulture, $"{field.Name} == other.{field.Name}")));

        StringBuilder hashBody = new();
        foreach (FieldContext field in structContext.Fields)
        {
            if (field.IsCollection)
            {
                hashBody.AppendLine(CultureInfo.InvariantCulture, $"        foreach (var item in {field.Name})");
                hashBody.AppendLine("        {");
                hashBody.AppendLine("            hash.Add(item);");
                hashBody.AppendLine("        }");
            }
            else
            {
                hashBody.AppendLine(CultureInfo.InvariantCulture, $"        hash.Add({field.Name});");
            }
        }

        string structName = TypeInfoData.EscapeIdentifier(structContext.Name);
        string source = string.Create(CultureInfo.InvariantCulture, $$"""
                                                                      {{header}}public partial struct {{structName}} : global::System.IEquatable<{{structName}}>
                                                                      {
                                                                          public bool Equals({{structName}} other)
                                                                          {
                                                                              return {{equalsExpression}};
                                                                          }

                                                                          public override bool Equals(object? obj)
                                                                          {
                                                                              return obj is {{structName}} other && Equals(other);
                                                                          }

                                                                          public static bool operator ==({{structName}} left, {{structName}} right) => left.Equals(right);

                                                                          public static bool operator !=({{structName}} left, {{structName}} right) => !left.Equals(right);

                                                                          public override int GetHashCode()
                                                                          {
                                                                              global::System.HashCode hash = new();
                                                                      {{hashBody}}        return hash.ToHashCode();
                                                                          }
                                                                      }{{GetContainingTypesEnd(structContext)}}
                                                                      """);

        context.AddSource(
            string.Create(CultureInfo.InvariantCulture, $"{GetQualifiedName(structContext)}.EqualOverride.g.cs"),
            source);
    }

    private static void CreateEmptyStructOverrides(SourceProductionContext context, TypeContext structContext)
    {
        string header = BuildHeader(structContext);
        string structName = TypeInfoData.EscapeIdentifier(structContext.Name);
        string source = string.Create(CultureInfo.InvariantCulture, $$"""
                                                                      {{header}}public partial struct {{structName}} : global::System.IEquatable<{{structName}}>
                                                                      {
                                                                          public bool Equals({{structName}} other) => true;

                                                                          public override bool Equals(object? obj) => obj is {{structName}};

                                                                          public static bool operator ==({{structName}} left, {{structName}} right) => true;

                                                                          public static bool operator !=({{structName}} left, {{structName}} right) => false;

                                                                          public override int GetHashCode() => 0;
                                                                      }{{GetContainingTypesEnd(structContext)}}
                                                                      """);

        context.AddSource(
            string.Create(CultureInfo.InvariantCulture, $"{GetQualifiedName(structContext)}.EmptyEqualOverride.g.cs"),
            source);
    }

    private static void CreateInstanceGuid(SourceProductionContext context, TypeContext classContext)
    {
        string header = BuildHeader(classContext, "using Frosty.Data.Attributes;");
        string className = TypeInfoData.EscapeIdentifier(classContext.Name);

        string source = string.Create(CultureInfo.InvariantCulture, $$"""
                                                                      {{header}}public partial class {{className}} : global::Frosty.Data.Interfaces.IEbxInstance
                                                                      {
                                                                          [IsTransientAttribute]
                                                                          [IsReadOnlyAttribute]
                                                                          [DisplayNameAttribute("Guid")]
                                                                          [CategoryAttribute("Annotations")]
                                                                          [EbxFieldMetaAttribute(global::Frosty.Data.TypeSdk.TypeFlags.TypeEnum.Guid, 1u)]
                                                                          [FieldIndexAttribute(-1)]
                                                                          public global::Frosty.Data.Ebx.AssetClassGuid __InstanceGuid => __Guid;

                                                                          protected global::Frosty.Data.Ebx.AssetClassGuid __Guid;

                                                                          global::Frosty.Data.Ebx.AssetClassGuid global::Frosty.Data.Interfaces.IEbxInstance.InstanceGuid
                                                                          {
                                                                              get => __Guid;
                                                                              set => __Guid = value;
                                                                          }
                                                                      }{{GetContainingTypesEnd(classContext)}}
                                                                      """);

        context.AddSource(
            string.Create(CultureInfo.InvariantCulture, $"{GetQualifiedName(classContext)}.InstanceGuid.g.cs"),
            source);
    }

    private static void CreateId(SourceProductionContext context, TypeContext classContext)
    {
        string header = BuildHeader(classContext, "using Frosty.Data.Attributes;");
        string className = TypeInfoData.EscapeIdentifier(classContext.Name);

        FieldContext? nameField = null;
        if (classContext.Name != "Asset")
        {
            foreach (FieldContext field in classContext.Fields)
            {
                if (field.Name.Equals("_Name", StringComparison.OrdinalIgnoreCase) && field.IsCString)
                {
                    nameField = field;
                    break;
                }
            }
        }

        StringBuilder sb = new();
        sb.Append(header);
        sb.AppendLine(CultureInfo.InvariantCulture,
            $$"""
              public partial class {{className}}
              {
                  [IsTransientAttribute]
              """);

        if (classContext.Name == "Asset")
        {
            sb.AppendLine("    [IsHiddenAttribute]");
        }

        sb.AppendLine("""
                          [DisplayNameAttribute("TransientId")]
                          [CategoryAttribute("Annotations")]
                          [EbxFieldMetaAttribute(global::Frosty.Data.TypeSdk.TypeFlags.TypeEnum.CString, 8u)]
                          [FieldIndexAttribute(-2)]
                          public string __Id
                          {
                              get => GetId();
                              set => __id = value;
                          }
                          protected string __id = string.Empty;

                          protected virtual string GetId()
                          {
                              if (!string.IsNullOrEmpty(__id))
                              {
                                  return __id;
                              }
                      """);

        if (nameField is not null)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $$"""
                                                                  string fieldName = (string){{nameField.Value.Name}}.ToActualType();
                                                                  if (!string.IsNullOrEmpty(fieldName))
                                                                  {
                                                                      return fieldName;
                                                                  }
                                                          """);
        }

        sb.AppendLine("""
                              if (GlobalAttributes.DisplayModuleInClassId)
                              {
                                  string? @namespace = GetType().Namespace;
                                  if (!string.IsNullOrEmpty(@namespace))
                                  {
                                      return string.Concat(@namespace, ".", GetType().Name);
                                  }
                              }

                              return GetType().Name;
                          }
                      """);
        sb.Append('}');
        sb.Append(GetContainingTypesEnd(classContext));

        context.AddSource(
            string.Create(CultureInfo.InvariantCulture, $"{GetQualifiedName(classContext)}.Id.g.cs"),
            sb.ToString());
    }

    private static void CreateIdOverride(SourceProductionContext context, TypeContext classContext)
    {
        FieldContext? field = null;
        foreach (FieldContext candidate in classContext.Fields)
        {
            if (candidate.Name.Equals("_Name", StringComparison.OrdinalIgnoreCase) && candidate.IsCString)
            {
                field = candidate;
                break;
            }
        }

        if (field is null)
        {
            return;
        }

        string header = BuildHeader(classContext);
        string className = TypeInfoData.EscapeIdentifier(classContext.Name);

        string source = string.Create(CultureInfo.InvariantCulture, $$"""
                                                                      {{header}}public partial class {{className}}
                                                                      {
                                                                          protected override string GetId()
                                                                          {
                                                                              if (!string.IsNullOrEmpty(__id))
                                                                              {
                                                                                  return __id;
                                                                              }

                                                                              string fieldName = (string){{field.Value.Name}}.ToActualType();
                                                                              if (!string.IsNullOrEmpty(fieldName))
                                                                              {
                                                                                  return fieldName;
                                                                              }

                                                                              return base.GetId();
                                                                          }
                                                                      }{{GetContainingTypesEnd(classContext)}}
                                                                      """);

        context.AddSource(
            string.Create(CultureInfo.InvariantCulture, $"{GetQualifiedName(classContext)}.OverrideId.g.cs"),
            source);
    }
}