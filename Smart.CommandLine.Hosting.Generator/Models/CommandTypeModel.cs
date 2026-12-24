namespace Smart.CommandLine.Hosting.Generator.Models;

using SourceGenerateHelper;

internal sealed record CommandTypeModel(
    string TypeFullName,
    bool ImplementsHandler,
    CommandModel? CommandInfo,
    EquatableArray<FilterModel> Filters,
    EquatableArray<OptionModel> Options,
    EquatableArray<DiagnosticInfo> Diagnostics,
    bool HasErrorType);
