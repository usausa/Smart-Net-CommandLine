namespace Smart.CommandLine.Hosting.Generator.Tests;

public class FilterReferenceTests
{
    private const string Header =
        """
        using System.Threading.Tasks;
        using Smart.CommandLine.Hosting;

        namespace TestApp;

        public static class Program
        {
            public static void Main(string[] args)
            {
                var builder = CommandHost.CreateBuilder(args);
                builder.ConfigureCommands(static commands => Registry.Configure(commands));
                _ = builder.Build();
            }
        }

        public static class CommandBuilderExtensions
        {
            public static ICommandBuilder Add<TCommand>(this ICommandBuilder commands) where TCommand : class => commands.AddCommand<TCommand>();
        }

        """;

    private const string NestedFilterCommand =
        """

        [Filter<FooFilter>]
        [Command("foo")]
        public sealed class FooCommand : ICommandHandler
        {
            public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;

            private sealed class FooFilter : ICommandFilter
            {
                public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next) => next(context);
            }
        }

        """;

    private const string FileLocalFilterCommand =
        """

        [Filter<FooFilter>]
        [Command("foo")]
        public sealed class FooCommand : ICommandHandler
        {
            public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
        }

        file sealed class FooFilter : ICommandFilter
        {
            public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next) => next(context);
        }

        """;

    private const string LibraryFilterCommand =
        """

        [Command("foo")]
        public sealed class FooCommand : Library.LibraryCommandBase;

        """;

    private const string AddDirectly =
        """

        public static class Registry
        {
            public static void Configure(ICommandBuilder commands) => commands.AddCommand<FooCommand>();
        }
        """;

    private const string AddWrapped =
        """

        public static class Registry
        {
            public static void Configure(ICommandBuilder commands) => commands.Add<FooCommand>();
        }
        """;

    private const string LibrarySource =
        """
        using System.Threading.Tasks;
        using Smart.CommandLine.Hosting;

        namespace Library;

        [Filter<LibraryFilter>]
        public abstract class LibraryCommandBase : ICommandHandler
        {
            public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
        }

        internal sealed class LibraryFilter : ICommandFilter
        {
            public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next) => next(context);
        }
        """;

    private const string NestedLibrarySource =
        """
        using System.Threading.Tasks;
        using Smart.CommandLine.Hosting;

        namespace Library;

        [Filter<LibraryFilter>]
        public abstract class LibraryCommandBase : ICommandHandler
        {
            public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;

            protected internal sealed class LibraryFilter : ICommandFilter
            {
                public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next) => next(context);
            }
        }
        """;

    //--------------------------------------------------------------------------------
    // Filter in same assembly
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData(NestedFilterCommand)]
    [InlineData(FileLocalFilterCommand)]
    public void Scl0002FilterThatCannotBeReferredToEmitsDiagnostic(string command)
    {
        // Arrange
        var source = Header + command + AddDirectly;

        // Act
        var enabled = GeneratorTestHelper.RunGenerator(source);
        var disabled = GeneratorTestHelper.RunGenerator(source, new Dictionary<string, string> { ["build_property.EnableSmartCommandLineHostingGenerator"] = "false" });

        // Assert
        var diagnostic = Assert.Single(enabled.GeneratorDiagnostics);
        Assert.Equal("SCL0002", diagnostic.Id);
        Assert.Equal("Filter<FooFilter>", source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
        Assert.Empty(enabled.CompilationErrors);
        Assert.Contains("AddActionBuilder<global::TestApp.FooCommand>(", enabled.GeneratedSource, StringComparison.Ordinal);
        Assert.Empty(disabled.GeneratorDiagnostics);
        Assert.Empty(disabled.CompilationErrors);
    }

    [Theory]
    [InlineData(NestedFilterCommand)]
    [InlineData(FileLocalFilterCommand)]
    public void WrappedCommandWithFilterThatCannotBeReferredToIsIgnored(string command)
    {
        // Arrange
        var source = Header + command + AddWrapped;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        Assert.Null(result.GeneratedSource);
    }

    //--------------------------------------------------------------------------------
    // Filter in library
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData(LibrarySource, false)]
    [InlineData(LibrarySource, true)]
    [InlineData(NestedLibrarySource, false)]
    [InlineData(NestedLibrarySource, true)]
    public void Scl0002InternalFilterOfLibraryEmitsDiagnostic(string librarySource, bool isProjectReference)
    {
        // Act
        var result = GeneratorTestHelper.RunGeneratorWithLibrary(Header + LibraryFilterCommand + AddDirectly, librarySource, isProjectReference);

        // Assert
        Assert.Equal(["SCL0002"], result.GeneratorDiagnostics.Select(static x => x.Id));
        Assert.Empty(result.CompilationErrors);
    }

    [Theory]
    [InlineData(LibrarySource, false)]
    [InlineData(LibrarySource, true)]
    [InlineData(NestedLibrarySource, false)]
    [InlineData(NestedLibrarySource, true)]
    public void WrappedCommandWithInternalFilterOfLibraryIsIgnored(string librarySource, bool isProjectReference)
    {
        // Act
        var result = GeneratorTestHelper.RunGeneratorWithLibrary(Header + LibraryFilterCommand + AddWrapped, librarySource, isProjectReference);

        // Assert
        Assert.Null(result.GeneratedSource);
        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationErrors);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InternalFilterOfFriendLibraryIsRegistered(bool isProjectReference)
    {
        // Arrange
        var librarySource = LibrarySource.Replace(
            "namespace Library;",
            """
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("TestApp")]

            namespace Library;
            """,
            StringComparison.Ordinal);

        // Act
        var result = GeneratorTestHelper.RunGeneratorWithLibrary(Header + LibraryFilterCommand + AddDirectly, librarySource, isProjectReference);

        // Assert
        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationErrors);
        Assert.Contains("AddFilterDescriptor<global::TestApp.FooCommand, global::Library.LibraryFilter>(0);", result.GeneratedSource, StringComparison.Ordinal);
    }
}
