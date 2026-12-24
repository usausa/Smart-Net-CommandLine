using Microsoft.Extensions.DependencyInjection;

using Smart.CommandLine.Hosting;
using Smart.CommandLine.Hosting.AotTests;

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        Console.Error.WriteLine($"FAIL: {message}");
        Environment.Exit(1);
    }
}

static async Task Verify(string name, string[] args, Action<ICommandHostBuilder> configure, params string[] expected)
{
    var recorder = new Recorder();
    var builder = CommandHost.CreateBuilder(args).UseDefaults();
    builder.Services.AddSingleton(recorder);
    configure(builder);

    await using var host = builder.Build();
    var exitCode = await host.RunAsync();

    Assert(exitCode == 0, $"{name}: exitCode=[{exitCode}]");
    Assert(recorder.Logs.SequenceEqual(expected), $"{name}: logs=[{String.Join(", ", recorder.Logs)}]");
    Console.WriteLine($"  [OK] {name}");
}

static void VerifyBuildFailed(string name, Action<ICommandBuilder> configure, string expected)
{
    var builder = CommandHost.CreateBuilder([]).UseDefaults();
    builder.ConfigureCommands(configure);

    var message = string.Empty;
    try
    {
        builder.Build();
    }
    catch (InvalidOperationException ex)
    {
        message = ex.Message;
    }

    Assert(message == expected, $"{name}: message=[{message}]");
    Console.WriteLine($"  [OK] {name}");
}

Console.WriteLine("Smart.CommandLine.Hosting AOT smoke tests starting...");

//--------------------------------------------------------------------------------
// Filter
//--------------------------------------------------------------------------------

await Verify(
    "Command filter",
    ["filter"],
    static builder => builder.ConfigureCommands(static commands => commands.AddCommand<FilterCommand>()),
    "CommandFilter",
    "FilterCommand");

await Verify(
    "Global filter",
    ["plain"],
    static builder => builder.ConfigureCommands(static commands =>
    {
        var filterType = typeof(GlobalTypeFilter);
        commands.AddGlobalFilter<GlobalFilter>(order: 1);
        commands.AddGlobalFilter(filterType, order: 2);
        commands.AddCommand<PlainCommand>();
    }),
    "GlobalFilter",
    "GlobalTypeFilter",
    "PlainCommand");

await Verify(
    "Registered filter",
    ["registered"],
    static builder =>
    {
        builder.Services.AddSingleton(static provider => new RegisteredFilter(provider.GetRequiredService<Recorder>(), "Factory"));
        builder.ConfigureCommands(static commands => commands.AddCommand<RegisteredCommand>());
    },
    "RegisteredFilter:Factory",
    "RegisteredCommand");

//--------------------------------------------------------------------------------
// Root / Sub command
//--------------------------------------------------------------------------------

await Verify(
    "Root handler",
    ["--name", "abc"],
    static builder => builder.ConfigureCommands(static commands => commands.ConfigureRootCommand(static root => root.UseHandler<RootHandler>())),
    "RootFilter",
    "RootHandler:abc");

await Verify(
    "Sub command",
    ["group", "sub", "--count", "3"],
    static builder => builder.ConfigureCommands(static commands => commands.AddCommand<GroupCommand>(static group => group.AddSubCommand<SubCommand>())),
    "SubFilter",
    "SubCommand:3");

//--------------------------------------------------------------------------------
// Wrapped
//--------------------------------------------------------------------------------

await Verify(
    "Wrapped command",
    ["wrapped", "--name", "abc"],
    static builder => builder.ConfigureCommands(static commands => commands.AddWrapped<WrappedCommand>()),
    "WrappedFilter",
    "WrappedCommand:abc:1");

VerifyBuildFailed(
    "Wrapped root handler",
    static commands => commands.ConfigureRootCommand(static root => root.UseWrapped<WrappedRootHandler>()),
    "Command handler must be registered by the source generator in trimmed or Native AOT applications. type=['Smart.CommandLine.Hosting.AotTests.WrappedRootHandler']");

Console.WriteLine("All AOT smoke tests passed.");
