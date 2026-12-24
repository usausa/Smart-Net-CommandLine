namespace Smart.CommandLine.Hosting;

using Microsoft.Extensions.DependencyInjection;

internal sealed class FilterPipeline
{
    private readonly FilterDescriptor[] descriptors;

    public FilterPipeline(FilterDescriptor[] descriptors)
    {
        this.descriptors = descriptors;
    }

    public ValueTask ExecuteAsync(CommandContext context, Func<CommandContext, ValueTask> action)
    {
        if (descriptors.Length == 0)
        {
            // Without pipeline
            return action(context);
        }

        // Create pipeline
        CommandDelegate pipeline = ctx => action(ctx);
        for (var i = descriptors.Length - 1; i >= 0; i--)
        {
            var commandFilter = (ICommandFilter)context.ServiceProvider.GetRequiredService(descriptors[i].FilterType);
            var next = pipeline;
            pipeline = ctx => commandFilter.ExecuteAsync(ctx, next);
        }

        // With pipeline
        return pipeline(context);
    }

    public static FilterDescriptor[] BuildDescriptors(FilterCollection globalFilters, Type commandType)
    {
        var commandDescriptors = CommandMetadataProvider.GetFilterDescriptors(commandType);
        var globalDescriptors = globalFilters.Descriptors;

        var globalCount = globalDescriptors?.Count ?? 0;
        var commandCount = commandDescriptors.Count;
        if ((globalCount == 0) && (commandCount == 0))
        {
            return [];
        }

        var merged = new List<FilterDescriptor>(globalCount + commandCount);
        if (globalDescriptors is not null)
        {
            merged.AddRange(globalDescriptors);
        }
        if (commandCount > 0)
        {
            merged.AddRange(commandDescriptors);
        }

        // Stable sort by order (global filters keep priority over command filters on equal order).
        return merged.OrderBy(static x => x.Order).ToArray();
    }
}
