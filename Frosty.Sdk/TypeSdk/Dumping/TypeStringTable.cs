namespace Frosty.Sdk.TypeSdk.Dumping;

internal static class TypeStringTable
{
    public static bool HasStrings { get; set; }

    public static HashSet<string> TypeNames { get; } = new(StringComparer.Ordinal);

    public static Dictionary<string, HashSet<string>> FieldNames { get; } = new(StringComparer.Ordinal);

    public static Dictionary<uint, string> TypeMapping { get; } = [];

    public static Dictionary<uint, Dictionary<uint, string>> FieldMapping { get; } = [];

    public static void Reset()
    {
        HasStrings = false;
        TypeNames.Clear();
        FieldNames.Clear();
        TypeMapping.Clear();
        FieldMapping.Clear();
    }
}
