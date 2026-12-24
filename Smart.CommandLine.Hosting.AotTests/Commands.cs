namespace Smart.CommandLine.Hosting.AotTests;

using System.Diagnostics.CodeAnalysis;

public sealed class Recorder
{
    public IList<string> Logs { get; } = [];
}

//--------------------------------------------------------------------------------
// Filters
//--------------------------------------------------------------------------------

public abstract class RecordFilter(Recorder recorder) : ICommandFilter
{
    protected virtual string Name => GetType().Name;

    public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next)
    {
        recorder.Logs.Add(Name);
        return next(context);
    }
}

public sealed class CommandFilter(Recorder recorder) : RecordFilter(recorder);

public sealed class GlobalFilter(Recorder recorder) : RecordFilter(recorder);

public sealed class GlobalTypeFilter(Recorder recorder) : RecordFilter(recorder);

public sealed class RegisteredFilter(Recorder recorder, string source) : RecordFilter(recorder)
{
    protected override string Name => $"{nameof(RegisteredFilter)}:{source}";
}

public sealed class RootFilter(Recorder recorder) : RecordFilter(recorder);

public sealed class SubFilter(Recorder recorder) : RecordFilter(recorder);

public sealed class WrappedFilter(Recorder recorder) : RecordFilter(recorder);

//--------------------------------------------------------------------------------
// Commands
//--------------------------------------------------------------------------------

[Filter<CommandFilter>]
[Command("filter", "Command filter")]
public sealed class FilterCommand(Recorder recorder) : ICommandHandler
{
    public ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Logs.Add(nameof(FilterCommand));
        return ValueTask.CompletedTask;
    }
}

[Command("plain", "Global filter")]
public sealed class PlainCommand(Recorder recorder) : ICommandHandler
{
    public ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Logs.Add(nameof(PlainCommand));
        return ValueTask.CompletedTask;
    }
}

[Filter<RegisteredFilter>]
[Command("registered", "Registered filter")]
public sealed class RegisteredCommand(Recorder recorder) : ICommandHandler
{
    public ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Logs.Add(nameof(RegisteredCommand));
        return ValueTask.CompletedTask;
    }
}

[Filter<RootFilter>]
public sealed class RootHandler(Recorder recorder) : ICommandHandler
{
    [Option<string>("--name", "-n", Required = true)]
    public string Name { get; set; } = default!;

    public ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Logs.Add($"{nameof(RootHandler)}:{Name}");
        return ValueTask.CompletedTask;
    }
}

[Command("group", "Group")]
public sealed class GroupCommand;

[Filter<SubFilter>]
[Command("sub", "Sub command")]
public sealed class SubCommand(Recorder recorder) : ICommandHandler
{
    [Option<int>("--count", "-c", DefaultValue = 1)]
    public int Count { get; set; }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Logs.Add($"{nameof(SubCommand)}:{Count}");
        return ValueTask.CompletedTask;
    }
}

[Filter<WrappedFilter>]
[Command("wrapped", "Wrapped command")]
public sealed class WrappedCommand(Recorder recorder) : ICommandHandler
{
    [Option<string>("--name", "-n", Required = true)]
    public string Name { get; set; } = default!;

    [Option<int>("--count", "-c", DefaultValue = 1)]
    public int Count { get; set; }

    public ValueTask ExecuteAsync(CommandContext context)
    {
        recorder.Logs.Add($"{nameof(WrappedCommand)}:{Name}:{Count}");
        return ValueTask.CompletedTask;
    }
}

public sealed class WrappedRootHandler : ICommandHandler
{
    public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
}

//--------------------------------------------------------------------------------
// Extensions
//--------------------------------------------------------------------------------

public static class CommandBuilderExtensions
{
    public static ICommandBuilder AddWrapped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TCommand>(this ICommandBuilder commands)
        where TCommand : class =>
        commands.AddCommand<TCommand>();

    public static IRootCommandBuilder UseWrapped<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(this IRootCommandBuilder root)
        where THandler : class, ICommandHandler =>
        root.UseHandler<THandler>();
}
