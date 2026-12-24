namespace Smart.CommandLine.Hosting.Generator.Tests;

using System.Collections.Generic;

using Microsoft.CodeAnalysis;

using Smart.CommandLine.Hosting;

using SourceGenerateHelper.Testing;

internal static class GeneratorTestHelper
{
    private const string InitializerHintName = "CommandInitializer.g.cs";

    private static GeneratorTestRunner CreateRunner(IReadOnlyDictionary<string, string>? globalOptions = null)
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
        string? otherGeneratedSource = null)
    {
        var runner = CreateRunner(globalOptions);
        if (otherGeneratedSource is not null)
        {
            runner.WithGeneratedSource(otherGeneratedSource);
        }

        return CreateResult(runner.Run(source));
    }

    public static GeneratorResult RunGeneratorWithLibrary(string source, string librarySource, bool isProjectReference)
    {
        var library = CreateRunner()
            .WithAssemblyName("Library")
            .WithOutputKind(OutputKind.DynamicallyLinkedLibrary)
            .Run(librarySource);
        Assert.Empty(library.Problems);

        return CreateResult(CreateRunner()
            .WithReference(isProjectReference ? library.OutputCompilation.ToMetadataReference() : library.CreateReference())
            .Run(source));
    }

    private static GeneratorResult CreateResult(GeneratorTestResult result) =>
        new()
        {
            GeneratedSource = result.FindGeneratedSource(InitializerHintName),
            GeneratorDiagnostics = result.GeneratorDiagnostics,
            CompilationErrors = result.CompilationErrors,
            Problems = result.Problems
        };

    public static IReadOnlyList<string> GetProblemIds(string source) =>
        [.. CreateRunner().GetProblems(source).Select(static x => x.Id)];

    public static IncrementalRunResult RunIncremental(string source, string addedSource) =>
        CreateRunner().WithTracking().RunIncremental(source, addedSource);

    public static IncrementalRunResult RunIncrementalEdit(string source, string editedSource) =>
        CreateRunner().WithTracking().RunIncrementalEdit(source, editedSource);

    internal sealed class GeneratorResult
    {
        public string? GeneratedSource { get; init; }

        public IReadOnlyList<Diagnostic> GeneratorDiagnostics { get; init; } = [];

        public IReadOnlyList<Diagnostic> CompilationErrors { get; init; } = [];

        public IReadOnlyList<Diagnostic> Problems { get; init; } = [];
    }
}
