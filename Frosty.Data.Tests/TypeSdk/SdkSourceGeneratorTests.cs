using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using Frosty.Data.TypeSdk;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Frosty.Data.Tests.TypeSdk;

internal sealed class SdkSourceGeneratorTests
{
    // TODO: Add automated test cases using real dumped Frostbite game type slices.

    private const string DefaultSampleSource = "TODO";

    [Test]
    [Explicit("Manual debug SdkSourceGenerator and write generated .g.cs files")]
    public void DumpGeneratedSources()
    {
        string? dumpPath = Environment.GetEnvironmentVariable("FROSTY_DEBUG_DUMPED_TYPES");
        string source = !string.IsNullOrEmpty(dumpPath)
            ? File.ReadAllText(dumpPath, Encoding.UTF8)
            : DefaultSampleSource;

        using MemoryStream peStream = new();
        EmitResult result = TypeSdkGenerator.CompileSdk(
            source,
            peStream,
            out Compilation outputCompilation,
            out ImmutableArray<Diagnostic> generatorDiagnostics);

        string outDir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "GeneratedSdkDebug");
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

            File.WriteAllText(path, tree.GetText().ToString(), Encoding.UTF8);
            writtenFileCount++;
        }

        TestContext.Out.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"Wrote {writtenFileCount} generated .g.cs files to: {outDir}"));

        foreach (Diagnostic diagnostic in generatorDiagnostics)
        {
            TestContext.Out.WriteLine(
                CSharpDiagnosticFormatter.Instance.Format(diagnostic, CultureInfo.InvariantCulture));
        }

        foreach (Diagnostic diagnostic in result.Diagnostics.Where(diagnostic =>
                     diagnostic.Severity >= DiagnosticSeverity.Warning))
        {
            TestContext.Out.WriteLine(
                CSharpDiagnosticFormatter.Instance.Format(diagnostic, CultureInfo.InvariantCulture));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(generatorDiagnostics, Is.Empty);
            Assert.That(result.Success, Is.True);
            Assert.That(writtenFileCount, Is.GreaterThan(0));
        }
    }
}