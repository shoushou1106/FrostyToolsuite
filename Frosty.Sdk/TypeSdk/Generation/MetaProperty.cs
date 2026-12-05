using System.Collections.Immutable;

namespace Frosty.Sdk.TypeSdk.Generation;

internal readonly record struct MetaProperty
(
    string Content,
    ImmutableArray<string> KeptAttributeLists,
    string DependsOnProperty,
    bool IsOverride
);