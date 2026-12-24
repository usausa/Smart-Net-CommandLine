namespace Smart.CommandLine.Hosting;

public sealed class CommandRegistrationTests
{
    public abstract class BaseFilter : ICommandFilter
    {
        public ValueTask ExecuteAsync(CommandContext context, CommandDelegate next) => next(context);
    }

    public sealed class FirstFilter : BaseFilter;

    public sealed class SecondFilter : BaseFilter;

    public abstract class BaseCommand : ICommandHandler
    {
        public ValueTask ExecuteAsync(CommandContext context) => ValueTask.CompletedTask;
    }

    public sealed class RegisteredCommand : BaseCommand;

    [Filter<FirstFilter>(Order = 1)]
    [Filter<SecondFilter>(Order = 2)]
    public sealed class ReflectedCommand : BaseCommand;

    [Filter<FirstFilter>(Order = 1)]
    public sealed class FilterNotRegisteredCommand : BaseCommand;

    //--------------------------------------------------------------------------------
    // Filter descriptors
    //--------------------------------------------------------------------------------

    [Fact]
    public void RepeatedRegistrationKeepsFiltersOnce()
    {
        // Arrange
        Register<RegisteredCommand>();
        Register<RegisteredCommand>();

        // Act
        var descriptors = CommandMetadataProvider.GetFilterDescriptors(typeof(RegisteredCommand));

        // Assert
        Assert.Equal([(typeof(FirstFilter), 1), (typeof(SecondFilter), 2)], descriptors.Select(static x => (x.FilterType, x.Order)));
    }

    [Fact]
    public void RegistrationAfterReflectionKeepsFiltersOnce()
    {
        // Arrange
        _ = CommandMetadataProvider.GetFilterDescriptors(typeof(ReflectedCommand));
        Register<ReflectedCommand>();

        // Act
        var descriptors = CommandMetadataProvider.GetFilterDescriptors(typeof(ReflectedCommand));

        // Assert
        Assert.Equal([(typeof(FirstFilter), 1), (typeof(SecondFilter), 2)], descriptors.Select(static x => (x.FilterType, x.Order)));
    }

    [Fact]
    public void RegistrationWithoutFilterFindsFilterByReflection()
    {
        // Arrange
        CommandMetadataProvider.AddCommandMetadata<FilterNotRegisteredCommand>("command");
        CommandMetadataProvider.AddActionBuilder<FilterNotRegisteredCommand>(static _ => { });

        // Act
        var descriptors = CommandMetadataProvider.GetFilterDescriptors(typeof(FilterNotRegisteredCommand));

        // Assert
        Assert.Equal([(typeof(FirstFilter), 1)], descriptors.Select(static x => (x.FilterType, x.Order)));
    }

    //--------------------------------------------------------------------------------
    // Helper
    //--------------------------------------------------------------------------------

    private static void Register<TCommand>()
        where TCommand : ICommandHandler
    {
        CommandMetadataProvider.AddCommandMetadata<TCommand>("command");
        CommandMetadataProvider.AddFilterDescriptor<TCommand, FirstFilter>(1);
        CommandMetadataProvider.AddFilterDescriptor<TCommand, SecondFilter>(2);
        CommandMetadataProvider.AddActionBuilder<TCommand>(static _ => { });
    }
}
