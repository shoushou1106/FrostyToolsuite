using System.Globalization;
using System.Text;

using Frosty.Data.Attributes;
using Frosty.Data.Interfaces;
using Frosty.Toolkit.Diagnostics;

namespace Frosty.Data.TypeSdk.Dumping;

internal sealed class DelegateInfoData : TypeInfoData
{
    private readonly List<ParameterInfo> _parameterInfos = [];

    protected override void Read(MemoryReader reader)
    {
        base.Read(reader);

        if (ProfilesLibrary.HasStrippedTypeNames && string.IsNullOrEmpty(_name))
        {
            _name = string.Create(CultureInfo.InvariantCulture, $"Delegate_{_nameHash:x8}");
        }

        long parameterInfosPtr = reader.ReadInt64();
        if (parameterInfosPtr == 0)
        {
            return;
        }

        reader.Position = parameterInfosPtr;
        for (int i = 0; i < _fieldCount; i++)
        {
            ParameterInfo parameter = new();
            parameter.Read(reader);
            _parameterInfos.Add(parameter);
        }
    }

    public override void CreateType(StringBuilder sb)
    {
        base.CreateType(sb);

        string arguments = ParameterInfo.FormatFunctionArguments(_parameterInfos);
        string cleanName = CleanUpName();
        sb.AppendLine(CultureInfo.InvariantCulture, $$"""
                                                      [{{nameof(FunctionAttribute)}}({{arguments}})]
                                                      public struct {{cleanName}} : global::Frosty.Data.Interfaces.{{nameof(IDelegate)}}, global::System.IEquatable<{{cleanName}}>
                                                      {
                                                          public global::Frosty.Data.Interfaces.IFrostbiteType? {{nameof(IDelegate.FunctionType)}} { get; set; }

                                                          public override bool Equals(object? obj) => obj is {{cleanName}} other && Equals(other);

                                                          public bool Equals({{cleanName}} other)
                                                          {
                                                              return global::System.Collections.Generic.EqualityComparer<global::Frosty.Data.Interfaces.IFrostbiteType?>.Default.Equals(
                                                                  {{nameof(IDelegate.FunctionType)}},
                                                                  other.{{nameof(IDelegate.FunctionType)}});
                                                          }

                                                          public static bool operator ==({{cleanName}} left, {{cleanName}} right) => left.Equals(right);

                                                          public static bool operator !=({{cleanName}} left, {{cleanName}} right) => !left.Equals(right);

                                                          public override int GetHashCode()
                                                          {
                                                              return {{nameof(IDelegate.FunctionType)}}?.GetHashCode() ?? 0;
                                                          }
                                                      }
                                                      """);
    }
}