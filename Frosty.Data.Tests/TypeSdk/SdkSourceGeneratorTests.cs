using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using Frosty.Data.TypeSdk;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Frosty.Data.Tests.TypeSdk;

[TestClass]
public sealed class SdkSourceGeneratorTests(TestContext testContext)
{
    // TODO: Add automated test cases using real dumped Frostbite game type slices.
    private const string DefaultSampleSource = "TODO";

    [TestMethod]
    [Ignore("Manual debug SdkSourceGenerator and write generated .g.cs files")] // Comment this line to run test
    public void DumpGeneratedSources()
    {
        // ReSharper disable once CommentTypo
        string? dumpPath = testContext.Properties["DumpedTypesPath"] as string // --test-parameter or .runsettings file
                           ?? Environment.GetEnvironmentVariable("FROSTY_DEBUG_DUMPED_TYPES"); // Env var
        string source = !string.IsNullOrEmpty(dumpPath)
            ? File.ReadAllText(dumpPath, Encoding.UTF8)
            : DefaultSampleSource;

        using MemoryStream peStream = new();
        EmitResult result = TypeSdkGenerator.CompileSdk(
            source,
            peStream,
            out Compilation outputCompilation,
            out ImmutableArray<Diagnostic> generatorDiagnostics);

        string outDir = Path.Combine(testContext.TestRunDirectory ?? AppContext.BaseDirectory, "GeneratedSdkDebug");
        if (Directory.Exists(outDir))
        {
            Directory.Delete(outDir, true);
        }

        int writtenFileCount = 0;
        foreach (SyntaxTree tree in outputCompilation.SyntaxTrees)
        {
            if (string.IsNullOrEmpty(tree.FilePath))
            {
                continue;
            }

            string path = Path.Combine(outDir, tree.FilePath);
            string? directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, tree.GetText(testContext.CancellationToken).ToString(), Encoding.UTF8);
            writtenFileCount++;
        }

        testContext.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"Wrote {writtenFileCount} generated .g.cs files to: {outDir}"));

        foreach (Diagnostic diagnostic in generatorDiagnostics)
        {
            testContext.WriteLine(
                CSharpDiagnosticFormatter.Instance.Format(diagnostic, CultureInfo.InvariantCulture));
        }

        foreach (Diagnostic diagnostic in result.Diagnostics.Where(diagnostic =>
                     diagnostic.Severity >= DiagnosticSeverity.Warning))
        {
            testContext.WriteLine(
                CSharpDiagnosticFormatter.Instance.Format(diagnostic, CultureInfo.InvariantCulture));
        }

        Assert.IsEmpty(generatorDiagnostics);
        Assert.IsTrue(result.Success);
        Assert.IsGreaterThan(0, writtenFileCount);
    }
}