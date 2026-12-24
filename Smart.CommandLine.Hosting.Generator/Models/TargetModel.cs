namespace Smart.CommandLine.Hosting.Generator.Models;

using SourceGenerateHelper;

internal sealed record TargetModel(
    string TypeFullName,
    bool IsAdded,
    CommandTypeModel? Command,
    DiagnosticInfo? Diagnostic = null);
