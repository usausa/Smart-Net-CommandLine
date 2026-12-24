namespace Smart.CommandLine.Hosting;

using System.Diagnostics.CodeAnalysis;

#pragma warning disable CA1711
internal sealed class FilterCollection
{
    internal List<FilterDescriptor>? Descriptors { get; set; }

    public void Add<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TFilter>(int order = 0)
        where TFilter : ICommandFilter
    {
        Descriptors ??= [];
        Descriptors.Add(new FilterDescriptor(typeof(TFilter), order));
    }

    public void Add([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type filterType, int order = 0)
    {
        if (!typeof(ICommandFilter).IsAssignableFrom(filterType))
        {
            throw new ArgumentException($"Type must implement '{typeof(ICommandFilter).FullName}' interface.", nameof(filterType));
        }

        Descriptors ??= [];
        Descriptors.Add(new FilterDescriptor(filterType, order));
    }
}
#pragma warning restore CA1711
