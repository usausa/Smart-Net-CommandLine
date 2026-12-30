namespace Smart.CommandLine.Hosting;

using System.CommandLine;

public interface ICommandHost : IAsyncDisposable
{
    IServiceProvider Services { get; }

    ValueTask<int> RunAsync(CancellationToken cancellationToken = default);

    ValueTask<int> RunAsync(InvocationConfiguration invocationConfiguration, CancellationToken cancellationToken = default);
}
