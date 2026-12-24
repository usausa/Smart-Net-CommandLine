namespace Smart.CommandLine.Hosting;

using System.Diagnostics.CodeAnalysis;

internal sealed class FilterDescriptor
{
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    public Type FilterType { get; }

    public int Order { get; }

    public FilterDescriptor([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] Type filterType, int order)
    {
        FilterType = filterType;
        Order = order;
    }
}
