namespace Smart.CommandLine.Hosting.Generator.Tests;

using System.Globalization;
using System.Reflection;

using Microsoft.CodeAnalysis;

public class OptionDeclarationTests
{
    private const string Program =
        """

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

    [Fact]
    public void OptionOfHiddenBasePropertyIsBoundThroughCast()
    {
        // Arrange
        const string source =
            """
            #nullable enable
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            public abstract class FooCommandBase
            {
                [Option<string>("--level")]
                public string Level { get; set; } = string.Empty;
            }

            [Command("foo", "Foo command")]
            public sealed class FooCommand : FooCommandBase, ICommandHandler
            {
                [Option<int>("--level-value")]
                public new int Level { get; set; }

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(GeneratorTestHelper.GetProblemIds(source));
        Assert.Contains("\"--level-value\"", result.GeneratedSource, StringComparison.Ordinal);
        Assert.Contains("\"--level\"", result.GeneratedSource, StringComparison.Ordinal);
        Assert.Contains("((global::TestApp.FooCommandBase)target).Level = ", result.GeneratedSource, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Option<LogLevel>(\"--level\", DefaultValue = (LogLevel)99)]", "public LogLevel Level { get; set; }", "(global::TestApp.LogLevel)(99)")]
    [InlineData("[Option<int>(\"--size\", DefaultValue = 1)]", "public long Size { get; set; }", "static _ => 1;")]
    [InlineData("[Option<string>(\"--name\", DefaultValue = null)]", "public string? Name { get; set; }", "static _ => null;")]
    public void DefaultValueIsWrittenForPropertyType(string attribute, string property, string expected)
    {
        // Arrange
        var source = $$"""
            #nullable enable
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            public enum LogLevel
            {
                Info,
                Debug
            }

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                {{attribute}}
                {{property}}

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(GeneratorTestHelper.GetProblemIds(source));
        Assert.Contains(expected, result.GeneratedSource, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[Option(\"--format\", Completions = null)]")]
    [InlineData("[Option(\"--format\", null)]")]
    public void NullArraysDoNotStopGeneration(string attribute)
    {
        // Arrange
        var source = $$"""
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                {{attribute}}
                public string Format { get; set; } = default!;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.NotNull(result.GeneratedSource);
        Assert.DoesNotContain("CS8785", GeneratorTestHelper.GetProblemIds(source));
    }

    [Fact]
    public void KeywordPropertyNameIsEscaped()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                [Option<string>("--event")]
                public string @event { get; set; } = default!;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(GeneratorTestHelper.GetProblemIds(source));
        Assert.Contains("target.@event = ", result.GeneratedSource, StringComparison.Ordinal);
    }

    [Fact]
    public void Scl0001CommandThatCannotBeReferredToEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            public static class Program
            {
                [Command("foo", "Foo command")]
                private sealed class FooCommand : ICommandHandler
                {
                    public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
                }

                public static void Main(string[] args)
                {
                    var builder = CommandHost.CreateBuilder(args);
                    builder.ConfigureCommands(static commands => commands.AddCommand<FooCommand>());
                    _ = builder.Build();
                }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Equal(["SCL0001"], problems);
    }

    [Theory]
    [InlineData("FooCommand<Item>")]
    [InlineData("FooCommand<Item[]>")]
    public void Scl0001CommandWithTypeArgumentThatCannotBeReferredToEmitsDiagnostic(string type)
    {
        // Arrange
        var source = $$"""
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand<T> : ICommandHandler
            {
                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }

            public static class Program
            {
                public static void Main(string[] args)
                {
                    var builder = CommandHost.CreateBuilder(args);
                    builder.ConfigureCommands(static commands => commands.AddCommand<{{type}}>());
                    _ = builder.Build();
                }

                private sealed class Item;
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        var diagnostic = Assert.Single(result.Problems);
        Assert.Equal("SCL0001", diagnostic.Id);
        Assert.Equal($"AddCommand<{type}>", source.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
        Assert.EndsWith($"type=[TestApp.{type.Replace("Item", "TestApp.Program.Item", StringComparison.Ordinal)}]", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public string Name { get; init; } = string.Empty;")]
    [InlineData("public string Name { get; private set; } = string.Empty;")]
    [InlineData("public string Name => string.Empty;")]
    public void Scl0003OptionThatCannotBeWrittenEmitsDiagnostic(string property)
    {
        // Arrange
        var source = $$"""
            #nullable enable
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                [Option<string>("--name")]
                {{property}}

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var enabled = GeneratorTestHelper.RunGenerator(source);
        var disabled = GeneratorTestHelper.RunGenerator(source, new Dictionary<string, string> { ["build_property.EnableSmartCommandLineHostingGenerator"] = "false" });

        // Assert
        Assert.Contains(enabled.GeneratorDiagnostics, static x => x.Id == "SCL0003");
        Assert.Empty(disabled.Problems);
        Assert.DoesNotContain("\"--name\"", enabled.GeneratedSource, StringComparison.Ordinal);
    }

    [Fact]
    public void Scl0004DefaultValueThatDoesNotConvertEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                [Option<string>("--size", DefaultValue = "abc")]
                public int Size { get; set; }

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Equal(["SCL0004"], problems);
    }

    [Fact]
    public void Scl0004DefaultValueOfTypeThatCannotBeReferredToEmitsDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                [Option<object>("--level", DefaultValue = Level.High)]
                public object Value { get; set; } = default!;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;

                private enum Level
                {
                    High
                }
            }
            """ + Program;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Equal(["SCL0004"], problems);
    }

    [Fact]
    public void Scl0006DuplicateNameAndAliasEmitsDiagnosticsOnLaterOption()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                [Option<string>("--light", "-l")]
                public string Light { get; set; } = string.Empty;

                [Option<string>("--light", "-l")]
                public string Key { get; set; } = string.Empty;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        var messages = result.GeneratorDiagnostics
            .Where(static x => x.Id == "SCL0006")
            .Select(static x => x.GetMessage(CultureInfo.InvariantCulture))
            .ToList();
        Assert.Equal(2, messages.Count);
        Assert.Contains(messages, static x => x.EndsWith("property=[TestApp.FooCommand.Key], alias=[--light]", StringComparison.Ordinal));
        Assert.Contains(messages, static x => x.EndsWith("property=[TestApp.FooCommand.Key], alias=[-l]", StringComparison.Ordinal));
    }

    [Fact]
    public void Scl0006DuplicateAliasInBaseTypeEmitsDiagnosticOnDerivedProperty()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            public abstract class FooCommandBase
            {
                [Option<int>("--port", "-p")]
                public int Port { get; set; }
            }

            [Command("foo", "Foo command")]
            public sealed class FooCommand : FooCommandBase, ICommandHandler
            {
                [Option<string>("--password", "-p")]
                public string Password { get; set; } = string.Empty;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;
        var line = Array.FindIndex(source.Split('\n'), static x => x.Contains("public string Password", StringComparison.Ordinal));

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SCL0006", diagnostic.Id);
        Assert.EndsWith("property=[TestApp.FooCommand.Password], alias=[-p]", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Equal(line, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
    }

    [Fact]
    public void Scl0006DuplicateAliasInSharedBaseTypeEmitsDiagnosticOnce()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            public abstract class CommandBase
            {
                [Option<int>("--port", "-p")]
                public int Port { get; set; }

                [Option<string>("--password", "-p")]
                public string Password { get; set; } = string.Empty;
            }

            [Command("foo", "Foo command")]
            public sealed class FooCommand : CommandBase, ICommandHandler
            {
                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }

            [Command("bar", "Bar command")]
            public sealed class BarCommand : CommandBase, ICommandHandler
            {
                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }

            public static class Program
            {
                public static void Main(string[] args)
                {
                    var builder = CommandHost.CreateBuilder(args);
                    builder.ConfigureCommands(static commands =>
                    {
                        commands.AddCommand<FooCommand>();
                        commands.AddCommand<BarCommand>();
                    });
                    _ = builder.Build();
                }
            }
            """;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("SCL0006", diagnostic.Id);
        Assert.EndsWith("property=[TestApp.CommandBase.Password], alias=[-p]", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SCL0001", "[Command(\"foo\")] private sealed class FooCommand : CommandBase;")]
    [InlineData("SCL0003", "[Command(\"foo\")] internal sealed class FooCommand : CommandBase { [Option<string>(\"--name\")] public string Name { get; init; } }")]
    [InlineData("SCL0004", "[Command(\"foo\")] internal sealed class FooCommand : CommandBase { [Option<string>(\"--count\", DefaultValue = \"a\")] public int Count { get; set; } }")]
    [InlineData("SCL0006", "[Command(\"foo\")] internal sealed class FooCommand : CommandBase { [Option<int>(\"--a\")] public int A { get; set; } [Option<int>(\"--a\")] public int B { get; set; } }")]
    public void DisabledGeneratorEmitsNoDiagnosticOfDeclaration(string id, string command)
    {
        // Arrange
        var source = $$"""
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            public abstract class CommandBase : ICommandHandler
            {
                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }

            public static class Program
            {
                public static void Main(string[] args)
                {
                    var builder = CommandHost.CreateBuilder(args);
                    builder.ConfigureCommands(static commands => commands.AddCommand<FooCommand>());
                    _ = builder.Build();
                }

                {{command}}
            }
            """;

        // Act
        var enabled = GeneratorTestHelper.RunGenerator(source);
        var disabled = GeneratorTestHelper.RunGenerator(source, new Dictionary<string, string> { ["build_property.EnableSmartCommandLineHostingGenerator"] = "false" });

        // Assert
        Assert.Equal([id], enabled.Problems.Select(static x => x.Id));
        Assert.Empty(disabled.Problems);
        Assert.Null(disabled.GeneratedSource);
    }

    [Fact]
    public void SameAliasInOtherCommandsEmitsNoDiagnostic()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                [Option<string>("--name", "-n")]
                public string Name { get; set; } = string.Empty;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }

            [Command("bar", "Bar command")]
            public sealed class BarCommand : ICommandHandler
            {
                [Option<string>("--name", "-n")]
                public string Name { get; set; } = string.Empty;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }

            public static class Program
            {
                public static void Main(string[] args)
                {
                    var builder = CommandHost.CreateBuilder(args);
                    builder.ConfigureCommands(static commands =>
                    {
                        commands.AddCommand<FooCommand>();
                        commands.AddCommand<BarCommand>();
                    });
                    _ = builder.Build();
                }
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Empty(problems);
    }

    [Fact]
    public void ErrorsCannotBeSuppressed()
    {
        // Arrange
        var descriptors = typeof(CommandGenerator).Assembly.GetType("Smart.CommandLine.Hosting.Generator.Diagnostics", throwOnError: true)!
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(static x => x.PropertyType == typeof(DiagnosticDescriptor))
            .Select(static x => (DiagnosticDescriptor)x.GetValue(null)!)
            .ToList();

        // Assert
        Assert.NotEmpty(descriptors);
        Assert.All(
            descriptors.Where(static x => x.DefaultSeverity == DiagnosticSeverity.Error),
            static x => Assert.Equal([WellKnownDiagnosticTags.NotConfigurable, WellKnownDiagnosticTags.Compiler], x.CustomTags));
    }

    [Fact]
    public void OptionWithoutResultKeepsPropertyValue()
    {
        // Arrange
        const string source =
            """
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                [Option<string>("--name")]
                public string Name { get; set; } = "initial";

                [Option<bool>("--enabled")]
                public bool Enabled { get; set; } = true;

                [Option<bool>("--visible", DefaultValue = false)]
                public bool Visible { get; set; } = true;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var result = GeneratorTestHelper.RunGenerator(source);

        // Assert
        Assert.Empty(result.Problems);
        Assert.Contains("if (result.GetResult(option0) is { Implicit: false })", result.GeneratedSource, StringComparison.Ordinal);
        Assert.Contains("if (result.GetResult(option1) is { Implicit: false })", result.GeneratedSource, StringComparison.Ordinal);
        Assert.Contains("if (result.GetResult(option2) is not null)", result.GeneratedSource, StringComparison.Ordinal);
    }

    [Fact]
    public void ObsoleteCommandCompilesWithoutWarning()
    {
        // Arrange
        const string source =
            """
            using System;
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            [Obsolete]
            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                [Obsolete]
                [Option<string>("--name")]
                public string Name { get; set; } = string.Empty;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }

            public static class Program
            {
            #pragma warning disable CS0612
                public static void Main(string[] args)
                {
                    var builder = CommandHost.CreateBuilder(args);
                    builder.ConfigureCommands(static commands => commands.AddCommand<FooCommand>());
                    _ = builder.Build();
                }
            #pragma warning restore CS0612
            }
            """;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Empty(problems);
    }

    [Theory]
    [InlineData("[Experimental(\"EXP0001\")]", "")]
    [InlineData("", "[Obsolete(\"Use other\", true)]")]
    [InlineData("", "[Experimental(\"EXP0001\")]")]
    public void ObsoleteOrExperimentalTargetCompiles(string commandAttribute, string optionAttribute)
    {
        // Arrange
        var source = $$"""
            #pragma warning disable EXP0001
            using System;
            using System.Diagnostics.CodeAnalysis;
            using System.Threading.Tasks;
            using Smart.CommandLine.Hosting;

            namespace TestApp;

            {{commandAttribute}}
            [Command("foo", "Foo command")]
            public sealed class FooCommand : ICommandHandler
            {
                {{optionAttribute}}
                [Option<string>("--name")]
                public string Name { get; set; } = string.Empty;

                public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
            }
            """ + Program;

        // Act
        var problems = GeneratorTestHelper.GetProblemIds(source);

        // Assert
        Assert.Empty(problems);
    }
}
