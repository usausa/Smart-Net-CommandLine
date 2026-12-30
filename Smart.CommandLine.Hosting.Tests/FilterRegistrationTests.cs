namespace Smart.CommandLine.Hosting;

using Microsoft.Extensions.DependencyInjection;

public sealed class FilterRegistrationTests
{
    //--------------------------------------------------------------------------------
    // Root command
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task RunAsyncWithRootHandlerFilterAppliesFilter()
    {
        // Arrange
        var recorder = new FilterRecorder();
        var builder = CommandHost.CreateBuilder([]);
        builder.Services.AddSingleton(recorder);
        builder.ConfigureCommands(static commands => commands.ConfigureRootCommand(static root => root.UseHandler<RootProbeCommand>()));
        await using var host = builder.Build();

        // Act
        var exitCode = await host.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal([typeof(RootProbeFilter), typeof(RootProbeCommand)], recorder.Executions.Select(static x => x.GetType()));
    }

    //--------------------------------------------------------------------------------
    // Sub command
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData("group sub", typeof(SubProbeFilter), typeof(SubProbeCommand))]
    [InlineData("group nested leaf", typeof(LeafProbeFilter), typeof(LeafProbeCommand))]
    public async Task RunAsyncWithSubCommandFilterAppliesFilter(string args, Type filterType, Type commandType)
    {
        // Arrange
        var recorder = new FilterRecorder();
        await using var host = CreateBuilder(recorder, args.Split(' ')).Build();

        // Act
        var exitCode = await host.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, exitCode);
        Assert.Equal([filterType, commandType], recorder.Executions.Select(static x => x.GetType()));
    }

    //--------------------------------------------------------------------------------
    // Registration
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task BuildWithSharedFilterRegistersOnceInOrderOfUse()
    {
        // Arrange
        var builder = CommandHost.CreateBuilder([]);
        builder.Services.AddSingleton<FilterRecorder>();
        builder.ConfigureCommands(static commands =>
        {
            commands.AddCommand<FirstProbeCommand>();
            commands.AddCommand<SecondProbeCommand>();
        });

        // Act
        await using var host = builder.Build();

        // Assert
        var descriptors = builder.Services.Where(static x => typeof(ICommandFilter).IsAssignableFrom(x.ServiceType)).ToList();
        Assert.Equal([typeof(FirstProbeFilter), typeof(SharedProbeFilter), typeof(SecondProbeFilter)], descriptors.Select(static x => x.ServiceType));
        Assert.All(descriptors, static x => Assert.Equal(ServiceLifetime.Transient, x.Lifetime));
    }

    [Fact]
    public async Task BuildDoesNotOverrideExistingFilterRegistration()
    {
        // Arrange
        var recorder = new FilterRecorder();
        var filter = new SubProbeFilter(recorder);
        var builder = CreateBuilder(recorder, ["group", "sub"]);
        builder.Services.AddSingleton(filter);

        await using var host = builder.Build();

        // Act
        await host.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        var descriptor = Assert.Single(builder.Services, static x => x.ServiceType == typeof(SubProbeFilter));
        Assert.Same(filter, descriptor.ImplementationInstance);
        Assert.Same(filter, recorder.Executions[0]);
    }

    //--------------------------------------------------------------------------------
    // Helper
    //--------------------------------------------------------------------------------

    private static ICommandHostBuilder CreateBuilder(FilterRecorder recorder, string[] args)
    {
        var builder = CommandHost.CreateBuilder(args);
        builder.Services.AddSingleton(recorder);
        builder.ConfigureCommands(static commands => commands.AddCommand<GroupProbeCommand>(static group =>
        {
            group.AddSubCommand<SubProbeCommand>();
            group.AddSubCommand<NestedProbeCommand>(static nested => nested.AddSubCommand<LeafProbeCommand>());
        }));

        return builder;
    }
}

//--------------------------------------------------------------------------------
// Probe
//--------------------------------------------------------------------------------

public sealed class FilterRecorder
{
    public IList<object> Executions { get; } = [];
}

public abstract class ProbeFilter : ICommandFilter
{
    private readonly FilterRecorder recorder;

    protected ProbeFilter(FilterRecorder recorder)
    {
        this.recorder = recorder;
    }

    public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next)
    {
        recorder.Executions.Add(this);
        return next(context);
    }
}

public sealed class RootProbeFilter(FilterRecorder recorder) : ProbeFilter(recorder);

public sealed class SubProbeFilter(FilterRecorder recorder) : ProbeFilter(recorder);

public sealed class LeafProbeFilter(FilterRecorder recorder) : ProbeFilter(recorder);

public sealed class FirstProbeFilter(FilterRecorder recorder) : ProbeFilter(recorder);

public sealed class SecondProbeFilter(FilterRecorder recorder) : ProbeFilter(recorder);

public sealed class SharedProbeFilter(FilterRecorder recorder) : ProbeFilter(recorder);

public abstract class ProbeCommand : ICommandHandler
{
    private readonly FilterRecorder recorder;

    protected ProbeCommand(FilterRecorder recorder)
    {
        this.recorder = recorder;
    }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Executions.Add(this);
        return ValueTask.CompletedTask;
    }
}

[Filter<RootProbeFilter>]
public sealed class RootProbeCommand(FilterRecorder recorder) : ProbeCommand(recorder);

[Command("group", "Group probe command")]
public sealed class GroupProbeCommand;

[Command("nested", "Nested probe command")]
public sealed class NestedProbeCommand;

[Filter<SubProbeFilter>]
[Command("sub", "Sub probe command")]
public sealed class SubProbeCommand(FilterRecorder recorder) : ProbeCommand(recorder);

[Filter<LeafProbeFilter>]
[Command("leaf", "Leaf probe command")]
public sealed class LeafProbeCommand(FilterRecorder recorder) : ProbeCommand(recorder);

[Filter<FirstProbeFilter>]
[Filter<SharedProbeFilter>]
[Command("first", "First probe command")]
public sealed class FirstProbeCommand(FilterRecorder recorder) : ProbeCommand(recorder);

[Filter<SharedProbeFilter>]
[Filter<SecondProbeFilter>]
[Command("second", "Second probe command")]
public sealed class SecondProbeCommand(FilterRecorder recorder) : ProbeCommand(recorder);
