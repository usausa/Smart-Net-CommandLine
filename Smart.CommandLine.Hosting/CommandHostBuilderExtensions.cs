namespace Smart.CommandLine.Hosting;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

public static class CommandHostBuilderExtensions
{
    public static ICommandHostBuilder UseDefaults(this ICommandHostBuilder builder)
    {
        return builder
            .UseDefaultConfiguration()
            .UseDefaultLogging();
    }

    public static ICommandHostBuilder UseDefaultConfiguration(this ICommandHostBuilder builder)
    {
        builder.Configuration.AddJsonFile("appsettings.json", optional: true, reloadOnChange: false);
        builder.Configuration.AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: false);
        builder.Configuration.AddEnvironmentVariables();
        return builder;
    }

    public static ICommandHostBuilder UseDefaultLogging(this ICommandHostBuilder builder)
    {
        builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));
        builder.Logging.AddConsole();
        return builder;
    }
}
