namespace Smart.CommandLine.Hosting.Generator.Tests;

using System.Collections.Generic;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using Smart.CommandLine.Hosting;

using SourceGenerateHelper.Testing;

internal static class GeneratorTestHelper
{
    private const string InitializerHintName = "CommandInitializer.g.cs";

    private static GeneratorTestRunner CreateRunner(IReadOnlyDictionary<string, string>? globalOptions)
    {
        var runner = GeneratorTestRunner
            .For<CommandGenerator>()
            .WithReference(typeof(CommandAttribute).Assembly)
            .WithAssemblyName("TestApp")
            .WithOutputKind(OutputKind.ConsoleApplication);

        if (globalOptions is not null)
        {
            foreach (var option in globalOptions)
            {
                runner.WithGlobalOption(option.Key, option.Value);
            }
        }

        return runner;
    }

    public static GeneratorResult RunGenerator(
        string source,
        IReadOnlyDictionary<string, string>? globalOptions = null,
        params IIncrementalGenerator[] generators)
    {
        var runner = CreateRunner(globalOptions);
        foreach (var generator in generators)
        {
            runner.Add(generator);
        }

        var result = runner.Run(source);

        return new GeneratorResult
        {
            GeneratedSource = result.FindGeneratedSource(InitializerHintName),
            GeneratorDiagnostics = result.GeneratorDiagnostics,
            CompilationErrors = result.CompilationErrors,
            Problems = result.Problems
        };
    }

    public static GeneratorResult RunGeneratorWithLibrary(string source, string librarySource, bool isProjectReference)
    {
        var (driver, compilation) = CreateRunner(null).CreateDriver(source);
        var library = compilation
            .RemoveAllSyntaxTrees()
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(librarySource, (CSharpParseOptions)compilation.SyntaxTrees.First().Options, cancellationToken: TestContext.Current.CancellationToken))
            .WithAssemblyName("Library")
            .WithOptions(compilation.Options.WithOutputKind(OutputKind.DynamicallyLinkedLibrary));
        Assert.Empty(library.GetDiagnostics(TestContext.Current.CancellationToken));

        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation.AddReferences(isProjectReference ? library.ToMetadataReference() : EmitReference(library)),
            out var output,
            out var diagnostics,
            TestContext.Current.CancellationToken);

        return new GeneratorResult
        {
            GeneratedSource = driver.GetRunResult().GeneratedTrees.SingleOrDefault()?.ToString(),
            GeneratorDiagnostics = diagnostics,
            CompilationErrors = [.. output.GetDiagnostics(TestContext.Current.CancellationToken).Where(static x => x.Severity == DiagnosticSeverity.Error)]
        };
    }

    public static IReadOnlyList<string> GetProblemIds(string source) =>
        [.. CreateRunner(null).GetProblems(source).Select(static x => x.Id)];

    public static IncrementalRunResult RunIncremental(string source, string addedSource) =>
        CreateRunner(null).WithTracking().RunIncremental(source, addedSource);

    public static IncrementalRunResult RunIncrementalEdit(string source, string editedSource) =>
        CreateRunner(null).WithTracking().RunIncrementalEdit(source, editedSource);

    private static PortableExecutableReference EmitReference(Compilation compilation)
    {
        using var stream = new MemoryStream();
        compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);

        return MetadataReference.CreateFromImage(stream.ToArray());
    }

    internal sealed class GeneratorResult
    {
        public string? GeneratedSource { get; init; }

        public IReadOnlyList<Diagnostic> GeneratorDiagnostics { get; init; } = [];

        public IReadOnlyList<Diagnostic> CompilationErrors { get; init; } = [];

        public IReadOnlyList<Diagnostic> Problems { get; init; } = [];
    }
}
