namespace Smart.CommandLine.Hosting.Generator.Tests;

using SourceGenerateHelper.Testing;

public sealed class PipelineCacheTests
{
    private const string Source =
        """
        using Smart.CommandLine.Hosting;

        namespace TestApp;

        [Command("foo")]
        public sealed class FooCommand
        {
        }

        public static class Program
        {
            public static void Main(string[] args)
            {
                var builder = CommandHost.CreateBuilder(args);
                builder.ConfigureCommands(static commands => commands.AddCommand<FooCommand>());
                _ = builder.Build();
            }
        }
        """;

    private const string DiagnosticSource =
        """
        using Smart.CommandLine.Hosting;

        namespace TestApp;

        [Command("foo")]
        public sealed class FooCommand
        {
            [Option<string>("--name")]
            public string Name => string.Empty;
        }

        public static class Program
        {
            public static void Main(string[] args)
            {
                var builder = CommandHost.CreateBuilder(args);
                builder.ConfigureCommands(static commands => commands.AddCommand<FooCommand>());
                _ = builder.Build();
            }
        }
        """;

    private const string UnrelatedSource =
        """

        internal sealed class Unrelated;
        """;

    private const string AddedTargetSource =
        """
        using Smart.CommandLine.Hosting;

        namespace TestApp;

        [Command("bar")]
        public sealed class BarCommand
        {
        }

        public static class Runner
        {
            public static void Run(string[] args)
            {
                var builder = CommandHost.CreateBuilder(args);
                builder.ConfigureCommands(static commands => commands.AddCommand<BarCommand>());
                _ = builder.Build();
            }
        }
        """;

    // ------------------------------------------------------------
    // Cache
    // ------------------------------------------------------------

    [Fact]
    public void UnrelatedEditKeepsModelCached()
    {
        // Arrange & Act
        var result = GeneratorTestHelper.RunIncrementalEdit(Source, "\n" + Source + UnrelatedSource);

        // Assert
        Assert.Equal(result.FirstGeneratedText, result.SecondGeneratedText);
        Assert.NotEmpty(result.OutputReasons);
        Assert.DoesNotContain(result.OutputReasons, static x => x.IsChanged());
    }

    [Theory]
    [InlineData("AddCommand<FooCommand>()")]
    [InlineData("ToString()")]
    public void BodyEditKeepsModelCached(string call)
    {
        // Arrange
        var source = Source.Replace("AddCommand<FooCommand>()", call, StringComparison.Ordinal);

        // Act
        var result = GeneratorTestHelper.RunIncrementalEdit(source, source.Replace("_ = builder.Build();", "builder.Build();", StringComparison.Ordinal));

        // Assert
        Assert.Contains("FooCommand", result.FirstGeneratedText, StringComparison.Ordinal);
        Assert.NotEmpty(result.OutputReasons);
        Assert.DoesNotContain(result.OutputReasons, static x => x.IsChanged());
    }

    [Fact]
    public void EditAboveDiagnosticKeepsCodeCached()
    {
        // Arrange & Act
        var result = GeneratorTestHelper.RunIncrementalEdit(DiagnosticSource, "\n" + DiagnosticSource);

        // Assert
        Assert.Single(result.OutputReasons, static x => x.IsChanged());
        Assert.Same(result.FirstResult.Results.Single().GeneratedSources.Single().SourceText, result.SecondResult.Results.Single().GeneratedSources.Single().SourceText);
    }

    [Fact]
    public void TargetEditRebuildsModel()
    {
        // Arrange & Act
        var result = GeneratorTestHelper.RunIncremental(Source, AddedTargetSource);

        // Assert
        Assert.Contains(result.OutputReasons, static x => x.IsChanged());
    }
}
