namespace Smart.CommandLine.Hosting.Generator.Tests;

public class CommandDiscoveryTests
{
    private const string Header =
        """
        #nullable enable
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

        public abstract class CommandBase : ICommandHandler
        {
            public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
        }

        public abstract class FilterBase : ICommandFilter
        {
            public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next) => next(context);
        }

        """;

    private const string FooCommand =
        """

        public sealed class FooFilter : FilterBase;

        [Filter<FooFilter>(Order = 1)]
        [Command("foo", "Foo command")]
        public sealed class FooCommand : CommandBase
        {
            [Option<string>("--name", Required = true)]
            public string Name { get; set; } = default!;
        }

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

    private const string AddNothing =
        """

        public static class Registry
        {
            public static void Configure(ICommandBuilder commands) => commands.ToString();
        }
        """;

    private const string GeneratedType =
        """

        public class GeneratedType : global::Smart.CommandLine.Hosting.ICommandFilter
        {
            public global::System.Threading.Tasks.ValueTask ExecuteAsync(global::Smart.CommandLine.Hosting.CommandContext context, global::Smart.CommandLine.Hosting.CommandDelegate next) => next(context);
        }
        """;

    //--------------------------------------------------------------------------------
    // Added
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData("commands.AddCommand<FooCommand>()")]
    [InlineData("commands?.AddCommand<FooCommand>()")]
    [InlineData("commands.AddCommand<GroupCommand>(static group => group?.AddSubCommand<FooCommand>())")]
    [InlineData("commands.ConfigureRootCommand(static root => root?.UseHandler<FooCommand>())")]
    [InlineData("commands.Add<FooCommand>().AddCommand<FooCommand>()")]
    public void AddedCommandIsRegisteredOnceAtStartup(string expression)
    {
        // Arrange
        var source = Header + FooCommand + $$"""

            [Command("group")]
            public sealed class GroupCommand;

            public static class Registry
            {
                public static void Configure(ICommandBuilder commands) => {{expression}};
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        var (startup, _) = Split(result.GeneratedSource);
        AssertRegisteredOnce("global::TestApp.FooCommand", startup);
        AssertRegisteredOnce("global::TestApp.FooCommand", result.GeneratedSource);
    }

    [Fact]
    public void AddedCommandWithAttributeAliasIsRegisteredAtStartup()
    {
        // Arrange
        const string source =
            """
            using Alias = Smart.CommandLine.Hosting.CommandAttribute;

            """ + Header +
            """

            [Alias("foo")]
            public sealed class FooCommand : CommandBase;

            """ + AddDirectly;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        var (startup, _) = Split(result.GeneratedSource);
        Assert.Contains("AddCommandMetadata<global::TestApp.FooCommand>(\"foo\");", startup, StringComparison.Ordinal);
    }

    [Fact]
    public void AddedRootHandlerWithOtherCommandAttributeIsRegisteredAtStartup()
    {
        // Arrange
        const string source = Header +
            """

            public static class Other
            {
                public sealed class CommandAttribute : System.Attribute;
            }

            [Other.Command]
            public sealed class FooHandler : CommandBase;

            public static class Registry
            {
                public static void Configure(ICommandBuilder commands) => commands.ConfigureRootCommand(static root => root.UseHandler<FooHandler>());
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        var (startup, _) = Split(result.GeneratedSource);
        Assert.Contains("AddActionBuilder<global::TestApp.FooHandler>(", startup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("GenericCommand<int>")]
    [InlineData("Outer<int>.NestedCommand")]
    public void ConstructedCommandIsRegisteredOnceAtStartup(string type)
    {
        // Arrange
        var source = Header + $$"""

            [Command("generic")]
            public sealed class GenericCommand<T> : CommandBase;

            public static class Outer<T>
            {
                [Command("nested")]
                public sealed class NestedCommand : CommandBase;
            }

            public static class Registry
            {
                public static void Configure(ICommandBuilder commands) => commands.AddCommand<{{type}}>().AddCommand<{{type}}>();
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        var (startup, declared) = Split(result.GeneratedSource);
        Assert.Single(startup.Split('\n'), x => x.Contains($"AddActionBuilder<global::TestApp.{type}>(", StringComparison.Ordinal));
        Assert.Null(declared);
    }

    [Theory]
    [InlineData("GenericCommand<T>")]
    [InlineData("GenericCommand<T[]>")]
    [InlineData("Outer<T>.NestedCommand")]
    public void CommandWithTypeParameterIsIgnored(string type)
    {
        // Arrange
        var source = Header + $$"""

            [Command("generic")]
            public sealed class GenericCommand<T> : CommandBase;

            public static class Outer<T>
            {
                [Command("nested")]
                public sealed class NestedCommand : CommandBase;
            }

            public static class Registry
            {
                public static void Configure(ICommandBuilder commands) => Registry<int>.Configure(commands);
            }

            public static class Registry<T>
            {
                public static void Configure(ICommandBuilder commands) => commands.AddCommand<{{type}}>();
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        Assert.Null(result.GeneratedSource);
    }

    [Theory]
    [InlineData("commands.ConfigureRootCommand(static root => root.UseHandler<>())")]
    [InlineData("commands.AddCommand<GenericCommand<int, >>()")]
    public void CommandWithoutTypeNameIsIgnored(string call)
    {
        // Arrange
        var source = Header + $$"""

            [Command("generic")]
            public sealed class GenericCommand<T1, T2> : CommandBase;

            public static class Registry
            {
                public static void Configure(ICommandBuilder commands) => {{call}};
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Null(result.GeneratedSource);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CommandOfLibraryIsRegisteredAtStartup(bool isProjectReference)
    {
        // Arrange
        const string source = Header +
            """

            public static class Registry
            {
                public static void Configure(ICommandBuilder commands) => commands.AddCommand<Library.LibraryCommand>();
            }
            """;
        const string librarySource =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace Library;

            [Command("library")]
            public sealed class LibraryCommand : ICommandHandler
            {
                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunGeneratorWithLibrary(source, librarySource, isProjectReference);

        // Assert
        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompilationErrors);
        var (startup, declared) = Split(result.GeneratedSource);
        Assert.Contains("AddActionBuilder<global::Library.LibraryCommand>(", startup, StringComparison.Ordinal);
        Assert.Null(declared);
    }

    //--------------------------------------------------------------------------------
    // Declared
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData(AddWrapped)]
    [InlineData(AddNothing)]
    public void DeclaredCommandIsRegisteredWhenReflectionIsNotSupported(string registry)
    {
        // Arrange
        var source = Header + FooCommand + registry;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        var (startup, declared) = Split(result.GeneratedSource);
        Assert.DoesNotContain("FooCommand", startup, StringComparison.Ordinal);
        Assert.Matches(@"if \(!global::Smart\.CommandLine\.Hosting\.CommandMetadataProvider\.IsReflectionSupported\)\s+\{\s+InitializeDeclared\(\);\s+\}", startup);
        AssertRegisteredOnce("global::TestApp.FooCommand", declared);
    }

    [Theory]
    [InlineData("Command")]
    [InlineData("CommandAttribute")]
    [InlineData("Smart.CommandLine.Hosting.Command")]
    [InlineData("global::Smart.CommandLine.Hosting.CommandAttribute")]
    [InlineData("Alias::Command")]
    public void DeclaredRecordCommandIsFoundByAttributeName(string attribute)
    {
        // Arrange
        var source =
            """
            using Alias = Smart.CommandLine.Hosting;

            """ + Header + $$"""

            [{{attribute}}("foo")]
            public sealed record FooCommand : ICommandHandler
            {
                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }

            """ + AddNothing;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        var (_, declared) = Split(result.GeneratedSource);
        Assert.Contains("AddActionBuilder<global::TestApp.FooCommand>(", declared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Command(\"foo\")] internal sealed class FooCommand : CommandBase;")]
    [InlineData("public class Outer { [Command(\"foo\")] internal sealed class FooCommand : CommandBase; }")]
    [InlineData("public class Outer { [Command(\"foo\")] protected internal sealed class FooCommand : CommandBase; }")]
    public void DeclaredCommandVisibleInAssemblyIsRegisteredWhenReflectionIsNotSupported(string declaration)
    {
        // Arrange
        var source = Header + declaration + AddNothing;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        var (_, declared) = Split(result.GeneratedSource);
        Assert.Contains("FooCommand>(static context =>", declared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[System.Obsolete(\"Use other\", true)]", "")]
    [InlineData("[System.Diagnostics.CodeAnalysis.Experimental(\"EXP0001\")]", "")]
    [InlineData("", "[System.Obsolete(\"Use other\", true)]")]
    [InlineData("", "[System.Diagnostics.CodeAnalysis.Experimental(\"EXP0001\")]")]
    public void DeclaredObsoleteOrExperimentalTargetCompiles(string commandAttribute, string optionAttribute)
    {
        // Arrange
        var source = Header + $$"""

            {{commandAttribute}}
            [Command("foo")]
            public sealed class FooCommand : CommandBase
            {
                {{optionAttribute}}
                [Option<string>("--name")]
                public string Name { get; set; } = default!;
            }

            """ + AddNothing;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        var (_, declared) = Split(result.GeneratedSource);
        Assert.Contains("AddActionBuilder<global::TestApp.FooCommand>(", declared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public static class Outer { [Command(\"foo\")] private sealed class FooCommand : CommandBase; }")]
    [InlineData("public class Outer { [Command(\"foo\")] protected sealed class FooCommand : CommandBase; }")]
    [InlineData("public class Outer { [Command(\"foo\")] private protected sealed class FooCommand : CommandBase; }")]
    [InlineData("[Command(\"foo\")] file sealed class FooCommand : CommandBase;")]
    [InlineData("[Command(\"foo\")] public static class FooCommand;")]
    [InlineData("public class CommandAttribute(string name) : System.Attribute { public string Name => name; } [Command(\"foo\")] public sealed class FooCommand : CommandBase;")]
    [InlineData("[Command(\"foo\")] public sealed class FooCommand<T> : CommandBase;")]
    [InlineData("public static class Outer<T> { [Command(\"foo\")] public sealed class FooCommand : CommandBase; }")]
    [InlineData("[Command(\"foo\")] public sealed class FooCommand : CommandBase { [Option<string>(\"--name\")] public string Name => string.Empty; }")]
    [InlineData("[Command(\"foo\")] public sealed class FooCommand : CommandBase { [Option<string>(\"--size\", DefaultValue = \"abc\")] public int Size { get; set; } }")]
    public void DeclaredCommandThatCannotBeWrittenIsIgnored(string declaration)
    {
        // Arrange
        var source = Header + declaration + AddNothing;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        Assert.Null(result.GeneratedSource);
    }

    //--------------------------------------------------------------------------------
    // Type of other generator
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData("[Command(\"foo\")] public sealed class FooCommand : CommandBase { [Option<string>(\"--name\")] public GeneratedType? Name { get; set; } }")]
    [InlineData("[Command(\"foo\")] public sealed class FooCommand : CommandBase { [Option<string>(\"--name\")] public System.Collections.Generic.List<GeneratedType>? Name { get; set; } }")]
    [InlineData("[Filter<GeneratedType>] [Command(\"foo\")] public sealed class FooCommand : CommandBase;")]
    [InlineData("[Command(\"foo\")] public sealed class FooCommand : GeneratedType { public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask; }")]
    public void DeclaredCommandWithTypeOfOtherGeneratorIsIgnored(string declaration)
    {
        // Arrange
        var source = Header + declaration + AddWrapped;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source, otherGeneratedSource: "namespace TestApp;" + GeneratedType);

        // Assert
        Assert.Empty(result.Problems);
        Assert.Null(result.GeneratedSource);
    }

    [Theory]
    [InlineData("[Command(\"foo\")] public sealed class FooCommand : CommandBase { [Option<string>(\"--name\")] public GeneratedType? Name { get; set; } }")]
    [InlineData("[Filter<GeneratedType>] [Command(\"foo\")] public sealed class FooCommand : CommandBase;")]
    public void AddedCommandWithTypeOfOtherGeneratorIsRegistered(string declaration)
    {
        // Arrange
        var source = Header + declaration + AddDirectly;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source, otherGeneratedSource: GeneratedType);

        // Assert
        Assert.Empty(result.Problems);
        Assert.Contains("GeneratedType", result.GeneratedSource, StringComparison.Ordinal);
    }

    //--------------------------------------------------------------------------------
    // Helper
    //--------------------------------------------------------------------------------

    private static (string Startup, string? Declared) Split(string? generatedSource)
    {
        Assert.NotNull(generatedSource);
        var parts = generatedSource.Split("private static void InitializeDeclared()");

        return (parts[0], parts.ElementAtOrDefault(1));
    }

    private static void AssertRegisteredOnce(string type, string? generatedSource)
    {
        Assert.NotNull(generatedSource);
        Assert.Single(generatedSource.Split('\n'), x => x.Contains($"AddCommandMetadata<{type}>(\"foo\", \"Foo command\");", StringComparison.Ordinal));
        Assert.Single(generatedSource.Split('\n'), x => x.Contains($"AddFilterDescriptor<{type}, global::TestApp.FooFilter>(1);", StringComparison.Ordinal));
        Assert.Single(generatedSource.Split('\n'), x => x.Contains($"AddActionBuilder<{type}>(static context =>", StringComparison.Ordinal));
    }
}
