using System.Collections.Immutable;
using System.Reflection;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Frosty.Data.TypeSdk.Generation;

internal sealed class MetaCollector : CSharpSyntaxWalker
{
    private readonly Dictionary<string, Dictionary<string, MetaProperty>> _meta = new(StringComparer.Ordinal);

    public static ImmutableDictionary<string, ImmutableDictionary<string, MetaProperty>> Embedded { get; } =
        LoadEmbeddedMeta();

    public override void VisitClassDeclaration(ClassDeclarationSyntax node)
    {
        VisitStructOrClassDeclaration(node);
    }

    public override void VisitStructDeclaration(StructDeclarationSyntax node)
    {
        VisitStructOrClassDeclaration(node);
    }

    public ImmutableDictionary<string, ImmutableDictionary<string, MetaProperty>> ToImmutable()
    {
        ImmutableDictionary<string, ImmutableDictionary<string, MetaProperty>>.Builder builder =
            ImmutableDictionary
                .CreateBuilder<string, ImmutableDictionary<string, MetaProperty>>(StringComparer.Ordinal);

        foreach ((string typeName, Dictionary<string, MetaProperty> properties) in _meta)
        {
            builder[typeName] = properties.ToImmutableDictionary(StringComparer.Ordinal);
        }

        return builder.ToImmutable();
    }

    private static ImmutableDictionary<string, ImmutableDictionary<string, MetaProperty>> LoadEmbeddedMeta()
    {
        MetaCollector collector = new();
        Assembly sdkAssembly = typeof(MetaCollector).Assembly;

        foreach (string resourceName in sdkAssembly.GetManifestResourceNames())
        {
            if (!resourceName.Contains(".TypeSdk.Meta.", StringComparison.Ordinal)
                || !resourceName.EndsWith(".cs", StringComparison.Ordinal))
            {
                continue;
            }

            using Stream? resourceStream = sdkAssembly.GetManifestResourceStream(resourceName);
            if (resourceStream is null)
            {
                continue;
            }

            using StreamReader streamReader = new(resourceStream, Encoding.UTF8);
            SyntaxTree syntaxTree = CSharpSyntaxTree.ParseText(streamReader.ReadToEnd());
            collector.Visit(syntaxTree.GetCompilationUnitRoot());
        }

        return collector.ToImmutable();
    }

    private void VisitStructOrClassDeclaration(TypeDeclarationSyntax node)
    {
        string name = node.Identifier.Text;

        // Just expect there to be properties
        if (!_meta.TryGetValue(name, out Dictionary<string, MetaProperty>? typeProperties))
        {
            typeProperties = new Dictionary<string, MetaProperty>(StringComparer.Ordinal);
            _meta.Add(name, typeProperties);
        }

        foreach (MemberDeclarationSyntax member in node.Members)
        {
            if (member is not PropertyDeclarationSyntax property)
            {
                continue;
            }

            string dependsOnProperty = string.Empty;
            bool isOverride = false;
            List<AttributeListSyntax> keptSyntaxLists = [];
            ImmutableArray<string>.Builder keptListTexts = ImmutableArray.CreateBuilder<string>();

            foreach (AttributeListSyntax attributeList in property.AttributeLists)
            {
                bool stripList = false;
                foreach (AttributeSyntax attribute in attributeList.Attributes)
                {
                    string attributeName = attribute.Name.ToString();
                    if (attributeName is "OverrideAttribute" or "Override")
                    {
                        isOverride = true;
                        stripList = true;
                    }
                    else if (attributeName is "DependsOnAttribute" or "DependsOn")
                    {
                        dependsOnProperty = attribute.ArgumentList?.Arguments.FirstOrDefault()?.ToString().Trim()
                                            ?? string.Empty;
                        stripList = true;
                    }
                }

                if (!stripList)
                {
                    keptSyntaxLists.Add(attributeList);
                    keptListTexts.Add(attributeList.ToString().Trim());
                }
            }

            PropertyDeclarationSyntax cleanedProperty =
                property.WithAttributeLists(SyntaxFactory.List(keptSyntaxLists));
            string content = string.Concat("    ", cleanedProperty.ToFullString().Trim());

            typeProperties[property.Identifier.Text] = new MetaProperty(
                content,
                keptListTexts.ToImmutable(),
                dependsOnProperty,
                isOverride);
        }
    }
}