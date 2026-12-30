namespace Smart.CommandLine.Hosting;

using System.CommandLine;

using Microsoft.Extensions.DependencyInjection;

public sealed class CommandRunTests
{
    //--------------------------------------------------------------------------------
    // Cancellation
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsyncWithCancellationTokenCancelsCommand(bool useConfiguration)
    {
        // Arrange
        var recorder = new RunRecorder();
        await using var host = CreateBuilder(recorder, ["wait"]).Build();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        var configuration = new InvocationConfiguration { Output = output, Error = error };

        // Act
        var task = useConfiguration ? host.RunAsync(configuration, cts.Token) : host.RunAsync(cts.Token);
        await recorder.Started.Task.WaitAsync(TestContext.Current.CancellationToken);
        await cts.CancelAsync();
        var exitCode = await task;

        // Assert
        Assert.Equal(1, exitCode);
        Assert.True(recorder.Canceled);
        Assert.Empty(error.ToString());
    }

    //--------------------------------------------------------------------------------
    // Configuration
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task RunAsyncWithConfigurationUsesOutput()
    {
        // Arrange
        await using var host = CreateBuilder(new RunRecorder(), ["--help"]).Build();
        await using var output = new StringWriter();

        // Act
        var exitCode = await host.RunAsync(new InvocationConfiguration { Output = output }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Contains("wait", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunAsyncWithoutDefaultExceptionHandlerThrows()
    {
        // Arrange
        await using var host = CreateBuilder(new RunRecorder(), ["generated", "--value", "-1"]).Build();
        var configuration = new InvocationConfiguration { EnableDefaultExceptionHandler = false };

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await host.RunAsync(configuration, TestContext.Current.CancellationToken));
    }

    //--------------------------------------------------------------------------------
    // Option value
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData("generated --value 1", 1)]
    [InlineData("generated", 5)]
    [InlineData("reflection --value 1", 1)]
    [InlineData("reflection", 5)]
    public async Task RunAsyncSetsOptionValueBeforeFilter(string args, int expected)
    {
        // Arrange
        var recorder = new RunRecorder();
        await using var host = CreateBuilder(recorder, args.Split(' ')).Build();

        // Act
        var exitCode = await host.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal([expected, expected + 1], recorder.Values);
    }

    //--------------------------------------------------------------------------------
    // Helper
    //--------------------------------------------------------------------------------

    private static ICommandHostBuilder CreateBuilder(RunRecorder recorder, string[] args)
    {
        var builder = CommandHost.CreateBuilder(args);
        builder.Services.AddSingleton(recorder);
        builder.ConfigureCommands(static commands =>
        {
            commands.AddCommand<WaitProbeCommand>();
            commands.AddCommand<GeneratedValueProbeCommand>();
            AddCommand<ReflectionValueProbeCommand>(commands);
        });

        return builder;
    }

    private static void AddCommand<TCommand>(ICommandBuilder commands)
        where TCommand : class
    {
        commands.AddCommand<TCommand>();
    }
}

//--------------------------------------------------------------------------------
// Probe
//--------------------------------------------------------------------------------

public sealed class RunRecorder
{
    public TaskCompletionSource Started { get; } = new();

    public bool Canceled { get; set; }

    public IList<int> Values { get; } = [];
}

[Command("wait", "Wait probe command")]
public sealed class WaitProbeCommand(RunRecorder recorder) : ICommandHandler
{
    public async ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Started.SetResult();
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(10), context.CancellationToken);
        }
        catch (OperationCanceledException)
        {
            recorder.Canceled = true;
            throw;
        }
    }
}

public abstract class ValueProbeCommand(RunRecorder recorder) : ICommandHandler
{
    [Option<int>("--value")]
    public int Value
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    } = 5;

    public ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Values.Add(Value);
        return ValueTask.CompletedTask;
    }
}

[Filter<ValueProbeFilter>]
[Command("generated", "Generated value probe command")]
public sealed class GeneratedValueProbeCommand(RunRecorder recorder) : ValueProbeCommand(recorder);

[Filter<ValueProbeFilter>]
[Command("reflection", "Reflection value probe command")]
public sealed class ReflectionValueProbeCommand(RunRecorder recorder) : ValueProbeCommand(recorder);

public sealed class ValueProbeFilter(RunRecorder recorder) : ICommandFilter
{
    public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next)
    {
        var command = (ValueProbeCommand)context.Command;
        recorder.Values.Add(command.Value);
        command.Value++;
        return next(context);
    }
}
