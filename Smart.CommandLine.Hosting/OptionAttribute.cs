namespace Smart.CommandLine.Hosting;

using System.Globalization;

#pragma warning disable CA1711
internal interface IOptionAttribute
{
    string GetName();

    string[] GetAliases();

    int GetOrder();

    string? GetDescription();

    bool GetRequired();

    bool HasDefaultValue();

    object? GetDefaultValue();

    string[] GetCompletions();
}
#pragma warning restore CA1711

[AttributeUsage(AttributeTargets.Property)]
public abstract class BaseOptionAttribute : Attribute, IOptionAttribute
{
    public int Order { get; }

    public string Name { get; }

    public string[] Aliases { get; }

    public string? Description { get; set; }

    public bool Required { get; set; }

    protected BaseOptionAttribute(int order, string name, string[] aliases)
    {
        Order = order;
        Name = name;
        Aliases = aliases;
    }

#pragma warning disable CA1033
    string IOptionAttribute.GetName() => Name;

    string[] IOptionAttribute.GetAliases() => Aliases;

    int IOptionAttribute.GetOrder() => Order;

    string? IOptionAttribute.GetDescription() => Description;

    bool IOptionAttribute.GetRequired() => Required;

    bool IOptionAttribute.HasDefaultValue() => IsDefaultValueSpecified();

    object? IOptionAttribute.GetDefaultValue() => ResolveDefaultValue();

    string[] IOptionAttribute.GetCompletions() => ResolveCompletions();

    private protected virtual bool IsDefaultValueSpecified() => ResolveDefaultValue() is not null;

    protected abstract object? ResolveDefaultValue();

    protected abstract string[] ResolveCompletions();
#pragma warning restore CA1033
}

public sealed class OptionAttribute : BaseOptionAttribute
{
    public string[]? Completions { get; set; }

    public OptionAttribute(string name, params string[] aliases)
        : base(Int32.MaxValue, name, aliases)
    {
    }

    public OptionAttribute(int order, string name, params string[] aliases)
        : base(order, name, aliases)
    {
    }

    protected override object? ResolveDefaultValue() => null;

    protected override string[] ResolveCompletions() => Completions ?? [];
}

public sealed class OptionAttribute<T> : BaseOptionAttribute
{
    private bool defaultValueSpecified;

    public T? DefaultValue
    {
        get;
        set
        {
            field = value;
            defaultValueSpecified = true;
        }
    }

    public T[]? Completions { get; set; }

    public OptionAttribute(string name, params string[] aliases)
        : base(Int32.MaxValue, name, aliases)
    {
    }

    public OptionAttribute(int order, string name, params string[] aliases)
        : base(order, name, aliases)
    {
    }

    private protected override bool IsDefaultValueSpecified() => defaultValueSpecified;

    protected override object? ResolveDefaultValue() => DefaultValue;

    protected override string[] ResolveCompletions() =>
        Completions is { Length: > 0 } ? Completions.Select(static c => Convert.ToString(c, CultureInfo.InvariantCulture) ?? string.Empty).ToArray() : [];
}
