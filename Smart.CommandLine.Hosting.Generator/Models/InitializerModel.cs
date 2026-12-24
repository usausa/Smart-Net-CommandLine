namespace Smart.CommandLine.Hosting.Generator.Models;

using SourceGenerateHelper;

internal sealed record InitializerModel(
    EquatableArray<CommandTypeModel> Added,
    EquatableArray<CommandTypeModel> Declared);
