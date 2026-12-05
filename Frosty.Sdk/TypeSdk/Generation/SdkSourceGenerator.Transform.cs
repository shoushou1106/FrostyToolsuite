using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Frosty.Sdk.TypeSdk.Generation;

internal sealed partial class SdkSourceGenerator
{
    private static bool AttributedPartialTypePredicate(SyntaxNode node, CancellationToken cancellationToken)
    {
        return node is (ClassDeclarationSyntax or StructDeclarationSyntax)
                   and TypeDeclarationSyntax { AttributeLists.Count: > 0 } typeDeclarationSyntax
               && typeDeclarationSyntax.Modifiers.Any(SyntaxKind.PartialKeyword)
               && !typeDeclarationSyntax.Modifiers.Any(SyntaxKind.StaticKeyword);
    }

    private static TypeContext? TransformAttributedType(
        GeneratorSyntaxContext syntaxContext,
        CancellationToken cancellationToken)
    {
        if (syntaxContext.Node is not TypeDeclarationSyntax candidate)
        {
            return null;
        }

        if (ModelExtensions.GetDeclaredSymbol(syntaxContext.SemanticModel, candidate, cancellationToken)
            is not INamedTypeSymbol symbol)
        {
            return null;
        }

        if (!symbol.GetAttributes().Any(static attr =>
                attr.AttributeClass?.ToDisplayString() == "Frosty.Sdk.Attributes.EbxTypeMetaAttribute"))
        {
            return null;
        }

        SyntaxNode? primarySyntax = symbol.DeclaringSyntaxReferences
            .Select(r => r.GetSyntax(cancellationToken))
            .FirstOrDefault(static node => node is TypeDeclarationSyntax { AttributeLists.Count: > 0 });
        if (primarySyntax != candidate)
        {
            return null;
        }

        return TransformType(symbol, cancellationToken);
    }

    private static TypeContext TransformType(INamedTypeSymbol type, CancellationToken cancellationToken)
    {
        string? @namespace = type.ContainingNamespace.IsGlobalNamespace
            ? null
            : type.ContainingNamespace.ToDisplayString();

        string name = type.Name;
        bool isValueType = type.IsValueType;
        ClassRole classRole = isValueType ? ClassRole.None : ClassifyClassRole(type);

        ImmutableArray<FieldContext> fields =
        [
            .. type.GetMembers()
                .OfType<IFieldSymbol>()
                .Where(static field => field is { IsStatic: false, IsImplicitlyDeclared: false }
                                       && field.Name.StartsWith('_', StringComparison.Ordinal))
                .Select(field => TransformField(field, cancellationToken))
        ];

        ImmutableArray<string> basePropertyNames = isValueType
            ? []
            : CollectBasePropertyNames(type.BaseType);

        return new TypeContext(
            @namespace,
            name,
            isValueType,
            classRole,
            fields,
            basePropertyNames,
            type.ContainingType is null ? null : TransformContainingType(type.ContainingType));
    }

    private static TypeContext TransformContainingType(INamedTypeSymbol type)
    {
        string? @namespace = type.ContainingNamespace.IsGlobalNamespace
            ? null
            : type.ContainingNamespace.ToDisplayString();

        return new TypeContext(
            @namespace,
            type.Name,
            type.IsValueType,
            ClassRole.None,
            [],
            [],
            type.ContainingType is null ? null : TransformContainingType(type.ContainingType));
    }

    private static ClassRole ClassifyClassRole(INamedTypeSymbol type)
    {
        INamedTypeSymbol? baseType = type.BaseType;
        if (baseType is null || baseType.SpecialType == SpecialType.System_Object)
        {
            return ClassRole.RootBaseClass;
        }

        if (baseType.Name == "DataContainer")
        {
            return ClassRole.DirectDataContainerSubclass;
        }

        for (INamedTypeSymbol? current = baseType.BaseType; current is not null; current = current.BaseType)
        {
            if (current.Name == "DataContainer")
            {
                return ClassRole.DerivedDataContainerSubclass;
            }
        }

        return ClassRole.None;
    }

    private static ImmutableArray<string> CollectBasePropertyNames(INamedTypeSymbol? baseType)
    {
        if (baseType is null || baseType.SpecialType == SpecialType.System_Object)
        {
            return [];
        }

        ImmutableArray<string>.Builder builder = ImmutableArray.CreateBuilder<string>();
        for (INamedTypeSymbol? current = baseType;
             current is not null && current.SpecialType != SpecialType.System_Object;
             current = current.BaseType)
        {
            foreach (ISymbol member in current.GetMembers())
            {
                if (member is IFieldSymbol { IsStatic: false, IsImplicitlyDeclared: false, Name.Length: > 1 } field
                    && field.Name[0] == '_')
                {
                    builder.Add(field.Name[1..]);
                }
            }
        }

        return builder.ToImmutable();
    }

    private static FieldContext TransformField(IFieldSymbol field, CancellationToken cancellationToken)
    {
        string name = field.Name;
        string type = field.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        bool isCollection = field.Type is INamedTypeSymbol { IsGenericType: true } namedType
                            && namedType.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
                               == "global::System.Collections.ObjectModel.ObservableCollection<T>";
        bool isCString = field.Type.Name == "CString"
                         && !isCollection;
        ImmutableArray<string> attributes =
        [
            .. field.GetAttributes()
                .Select(attr =>
                    attr.ApplicationSyntaxReference?.GetSyntax(cancellationToken).ToString()
                    ?? attr.ToString()
                    ?? string.Empty)
        ];

        return new FieldContext(name, type, isCollection, isCString, attributes);
    }
}
