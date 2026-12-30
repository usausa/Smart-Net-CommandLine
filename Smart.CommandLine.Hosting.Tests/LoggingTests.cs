namespace Smart.CommandLine.Hosting;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

public sealed class LoggingTests
{
    //--------------------------------------------------------------------------------
    // Logging is not configured
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task RunAsyncWithoutLoggingResolvesLogger()
    {
        // Arrange
        var builder = CommandHost.CreateBuilder(["log"]);
        builder.ConfigureCommands(static commands => commands.AddCommand<LogCommand>());
        await using var host = builder.Build();

        // Act
        var exitCode = await host.RunAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task BuildWithoutLoggingRegistersLoggerWithoutProvider()
    {
        // Arrange
        var builder = CommandHost.CreateBuilder([]);

        // Act
        await using var host = builder.Build();

        // Assert
        var log = host.Services.GetRequiredService<ILogger<LoggingTests>>();
        Assert.False(log.IsEnabled(LogLevel.Critical));
    }

    [Fact]
    public async Task BuildUsesLoggerProviderAddedToServices()
    {
        // Arrange
        using var provider = new TestLoggerProvider();
        var builder = CommandHost.CreateBuilder([]);
        builder.Services.AddSingleton<ILoggerProvider>(provider);

        // Act
        await using var host = builder.Build();

        // Assert
        var log = host.Services.GetRequiredService<ILogger<LoggingTests>>();
        Assert.True(log.IsEnabled(LogLevel.Information));
        Assert.False(log.IsEnabled(LogLevel.Debug));
    }

    [Fact]
    public async Task BuildDoesNotOverrideExistingLoggerFactory()
    {
        // Arrange
        using var factory = new LoggerFactory();
        var builder = CommandHost.CreateBuilder([]);
        builder.Services.AddSingleton<ILoggerFactory>(factory);

        // Act
        await using var host = builder.Build();

        // Assert
        Assert.Same(factory, host.Services.GetRequiredService<ILoggerFactory>());
        Assert.NotNull(host.Services.GetRequiredService<ILogger<LoggingTests>>());
    }

    [Fact]
    public async Task BuildDoesNotOverrideLoggingAddedToServices()
    {
        // Arrange
        using var provider = new TestLoggerProvider();
        var builder = CommandHost.CreateBuilder([]);
        builder.Services.AddSingleton<ILoggerProvider>(provider);
        builder.Services.AddLogging(static x => x.SetMinimumLevel(LogLevel.Debug));

        // Act
        await using var host = builder.Build();

        // Assert
        var log = host.Services.GetRequiredService<ILogger<LoggingTests>>();
        Assert.True(log.IsEnabled(LogLevel.Debug));
        Assert.False(log.IsEnabled(LogLevel.Trace));
    }

    //--------------------------------------------------------------------------------
    // Logging property
    //--------------------------------------------------------------------------------

    [Fact]
    public void LoggingReturnsSameBuilderForServices()
    {
        // Arrange
        var builder = CommandHost.CreateBuilder([]);

        // Act
        var logging = builder.Logging;

        // Assert
        Assert.Same(logging, builder.Logging);
        Assert.Same(builder.Services, logging.Services);
    }

    [Fact]
    public async Task LoggingEnablesAddedProvider()
    {
        // Arrange
        using var provider = new TestLoggerProvider();
        var builder = CommandHost.CreateBuilder([]);
        builder.Logging.AddProvider(provider);

        // Act
        await using var host = builder.Build();

        // Assert
        var log = host.Services.GetRequiredService<ILogger<LoggingTests>>();
        Assert.True(log.IsEnabled(LogLevel.Information));
        Assert.False(log.IsEnabled(LogLevel.Debug));
    }

    //--------------------------------------------------------------------------------
    // Default logging
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task UseDefaultsEnablesConsoleLogger()
    {
        // Arrange
        var builder = CommandHost.CreateBuilder([]).UseDefaults();

        // Act
        await using var host = builder.Build();

        // Assert
        var log = host.Services.GetRequiredService<ILogger<LoggingTests>>();
        Assert.True(log.IsEnabled(LogLevel.Information));
        Assert.False(log.IsEnabled(LogLevel.Debug));
    }

    [Fact]
    public async Task UseDefaultsAppliesLoggingConfigurationAddedLater()
    {
        // Arrange
        var builder = CommandHost.CreateBuilder([]).UseDefaults();
        builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Logging:LogLevel:Default", "Debug")]);

        // Act
        await using var host = builder.Build();

        // Assert
        var log = host.Services.GetRequiredService<ILogger<LoggingTests>>();
        Assert.True(log.IsEnabled(LogLevel.Debug));
        Assert.False(log.IsEnabled(LogLevel.Trace));
    }

    //--------------------------------------------------------------------------------
    // Helper
    //--------------------------------------------------------------------------------

    [Command("log", "Log command")]
    public sealed class LogCommand : ICommandHandler
    {
        private readonly ILogger<LogCommand> log;

        public LogCommand(ILogger<LogCommand> log)
        {
            this.log = log;
        }

        public ValueTask ExecuteAsync(CommandContext context)
        {
            context.ExitCode = log.IsEnabled(LogLevel.Information) ? 1 : 0;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class TestLoggerProvider : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new TestLogger();

        public void Dispose()
        {
        }
    }

    private sealed class TestLogger : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
        }
    }
}
