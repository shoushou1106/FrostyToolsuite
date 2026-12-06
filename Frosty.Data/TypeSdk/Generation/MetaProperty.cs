using System.Collections.Immutable;

namespace Frosty.Data.TypeSdk.Generation;

internal readonly record struct MetaProperty(
    string Content,
    ImmutableArray<string> KeptAttributeLists,
    string DependsOnProperty,
    bool IsOverride
);