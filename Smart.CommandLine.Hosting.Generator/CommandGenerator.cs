namespace Smart.CommandLine.Hosting.Generator;

using System.Collections.Immutable;
using System.Globalization;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using Smart.CommandLine.Hosting.Generator.Models;

using SourceGenerateHelper;

[Generator]
public sealed class CommandGenerator : IIncrementalGenerator
{
    private const string EnableInterceptorOptionName = "EnableSmartCommandLineHostingGenerator";

    private const string AddCommandMethodName = "AddCommand";
    private const string AddSubCommandMethodName = "AddSubCommand";
    private const string UseHandlerMethodName = "UseHandler";

    private const string CommandBuilderFullName = "Smart.CommandLine.Hosting.ICommandBuilder";
    private const string SubCommandBuilderFullName = "Smart.CommandLine.Hosting.ISubCommandBuilder";
    private const string RootCommandBuilderFullName = "Smart.CommandLine.Hosting.IRootCommandBuilder";

    private const string CommandAttributeFullName = "Smart.CommandLine.Hosting.CommandAttribute";
    private const string FilterAttributeFullName = "Smart.CommandLine.Hosting.FilterAttribute`1";
    private const string BaseOptionAttributeFullName = "Smart.CommandLine.Hosting.BaseOptionAttribute";
    private const string CommandHandlerFullName = "Smart.CommandLine.Hosting.ICommandHandler";

    private const string DescriptionPropertyName = "Description";
    private const string RequiredPropertyName = "Required";
    private const string DefaultValuePropertyName = "DefaultValue";
    private const string CompletionsPropertyName = "Completions";

    // ------------------------------------------------------------
    // Initialize
    // ------------------------------------------------------------

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Read setting
        var settingProvider = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) => SelectSetting(provider));

        // Find invocations and declarations
        var targetProvider = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) => IsTargetInvocation(node) || IsTargetDeclaration(node),
                transform: static (context, _) => GetTargetModel(context))
            .Where(static x => x is not null)
            .Collect();

        var combined = settingProvider.Combine(targetProvider);
        context.ReportDiagnostics(combined.SelectMany(static (source, _) => SelectDiagnostics(source.Left, source.Right!)));
        var initializerProvider = combined.Select(static (source, _) => SelectCommands(source.Left.Value, source.Right!));

        // Execute
        context.RegisterSourceOutput(initializerProvider, static (context, initializer) => Execute(context, initializer));
    }

    // ------------------------------------------------------------
    // Parser
    // ------------------------------------------------------------

    private static Result<SettingModel> SelectSetting(AnalyzerConfigOptionsProvider provider)
    {
        if (provider.GlobalOptions.TryGetBuildProperty<bool>(EnableInterceptorOptionName, out var enable, out var invalidValue))
        {
            return Results.Success(new SettingModel(enable));
        }

        return invalidValue is null
            ? Results.Success(new SettingModel(true))
            : new Result<SettingModel>(
                new SettingModel(true),
                new EquatableArray<DiagnosticInfo>([new DiagnosticInfo(Diagnostics.InvalidPropertyValue, null, EnableInterceptorOptionName, invalidValue)]));
    }

    private static bool IsTargetInvocation(SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax invocation)
        {
            return false;
        }

        // Check generic method access (e.g., builder.AddCommand<T>(), builder.AddSubCommand<T>(), builder.UseHandler<T>())
        var methodName = GetGenericName(invocation)?.Identifier.Text;
        return methodName is AddCommandMethodName or AddSubCommandMethodName or UseHandlerMethodName;
    }

    private static GenericNameSyntax? GetGenericName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name as GenericNameSyntax,
            MemberBindingExpressionSyntax memberBinding => memberBinding.Name as GenericNameSyntax,
            _ => null
        };

    private static bool IsTargetDeclaration(SyntaxNode node) =>
        (node is ClassDeclarationSyntax or RecordDeclarationSyntax) && HasCommandAttribute((TypeDeclarationSyntax)node);

    private static bool HasCommandAttribute(TypeDeclarationSyntax declaration)
    {
        foreach (var list in declaration.AttributeLists)
        {
            foreach (var attribute in list.Attributes)
            {
                if (GetAttributeName(attribute) is "Command" or "CommandAttribute")
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string? GetAttributeName(AttributeSyntax attribute) =>
        attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
            AliasQualifiedNameSyntax alias => alias.Name.Identifier.Text,
            SimpleNameSyntax simple => simple.Identifier.Text,
            _ => null
        };

    private static TargetModel? GetTargetModel(GeneratorSyntaxContext context) =>
        context.Node is InvocationExpressionSyntax invocation
            ? GetInvocationModel(invocation, context.SemanticModel)
            : GetDeclarationModel((TypeDeclarationSyntax)context.Node, context.SemanticModel);

    private static TargetModel? GetDeclarationModel(TypeDeclarationSyntax declaration, SemanticModel semanticModel)
    {
        var compilation = semanticModel.Compilation;
        if ((semanticModel.GetDeclaredSymbol(declaration) is not { IsStatic: false, IsGenericType: false } type) ||
            !type.CanBeNamedWithin(compilation.Assembly, compilation))
        {
            return null;
        }

        var command = ExtractCommandModel(type);
        if (command is null)
        {
            return null;
        }

        return ExtractTargetModel(type, GetFullName(type), isAdded: false, command, semanticModel);
    }

    private static TargetModel? GetInvocationModel(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        if (semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
        {
            return null;
        }

        // Check method
        if (!method.IsGenericMethod ||
            (method.TypeArguments.Length != 1) ||
            ((method.Name != AddCommandMethodName) && (method.Name != AddSubCommandMethodName) && (method.Name != UseHandlerMethodName)))
        {
            return null;
        }

        // Check containing type
        var isRoot = method.ContainingType.HasFullyQualifiedMetadataName(RootCommandBuilderFullName);
        if (!isRoot &&
            !method.ContainingType.HasFullyQualifiedMetadataName(CommandBuilderFullName) &&
            !method.ContainingType.HasFullyQualifiedMetadataName(SubCommandBuilderFullName))
        {
            return null;
        }

        var typeArgument = method.TypeArguments[0];
        if (typeArgument.ContainsType(static x => x is ITypeParameterSymbol or IErrorTypeSymbol { Name.Length: 0 }))
        {
            return null;
        }

        var command = ExtractCommandModel(typeArgument);
        if ((command is null) && !isRoot)
        {
            return null;
        }

        var typeFullName = GetFullName(typeArgument);
        var compilation = semanticModel.Compilation;

        if (!typeArgument.CanBeNamedWithin(compilation.Assembly, compilation))
        {
            return new TargetModel(
                typeFullName,
                IsAdded: true,
                null,
                Diagnostics: new([new DiagnosticInfo(Diagnostics.CommandNotReferable, GetGenericName(invocation)!.GetLocation(), typeArgument.ToDisplayString())]));
        }

        return (command is not null) && HasTargetDeclaration(typeArgument, compilation.Assembly)
            ? new TargetModel(typeFullName, IsAdded: true, null)
            : ExtractTargetModel(typeArgument, typeFullName, isAdded: true, command, semanticModel);
    }

    private static bool HasTargetDeclaration(ITypeSymbol type, IAssemblySymbol assembly) =>
        (type is INamedTypeSymbol { IsGenericType: false }) &&
        SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, assembly) &&
        type.DeclaringSyntaxReferences.Any(static x => IsTargetDeclaration(x.GetSyntax()));

    private static TargetModel ExtractTargetModel(ITypeSymbol type, string typeFullName, bool isAdded, CommandModel? command, SemanticModel semanticModel)
    {
        var diagnostics = new List<DiagnosticInfo>();
        var hasErrorType = false;
        var filters = ExtractFilterModels(type, semanticModel.Compilation, diagnostics, ref hasErrorType);
        var options = ExtractOptionModels(type, semanticModel, diagnostics, ref hasErrorType);

        return new TargetModel(
            typeFullName,
            isAdded,
            new CommandTypeModel(typeFullName, IsImplementsHandler(type), command, filters, options),
            hasErrorType,
            new(diagnostics));
    }

    private static string GetFullName(ITypeSymbol type) =>
        type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static bool HasErrorType(ITypeSymbol type) =>
        type.ContainsType(static x => x.TypeKind == TypeKind.Error);

    private static bool IsImplementsHandler(ITypeSymbol typeSymbol)
    {
        return typeSymbol.AllInterfaces.Any(static x => x.HasFullyQualifiedMetadataName(CommandHandlerFullName));
    }

    private static EquatableArray<FilterModel> ExtractFilterModels(ITypeSymbol typeSymbol, Compilation compilation, List<DiagnosticInfo> diagnostics, ref bool hasErrorType)
    {
        var filters = new List<FilterModel>();

        var currentType = typeSymbol;
        while ((currentType is not null) && (currentType.SpecialType != SpecialType.System_Object))
        {
            hasErrorType |= currentType.TypeKind == TypeKind.Error;

            foreach (var attribute in currentType.GetAttributes())
            {
                // Check FilterAttribute<TFilter>
                if ((attribute.AttributeClass is null) || !attribute.AttributeClass.HasFullyQualifiedMetadataName(FilterAttributeFullName))
                {
                    continue;
                }

                // Get Order property
                var order = 0;
                foreach (var namedArg in attribute.NamedArguments)
                {
                    if (namedArg is { Key: "Order", Value.Value: int orderValue })
                    {
                        order = orderValue;
                        break;
                    }
                }

                // Get TFilter type (from generic argument)
                var filterType = attribute.AttributeClass.TypeArguments[0];
                hasErrorType |= HasErrorType(filterType);
                if (filterType.CanBeNamedWithin(compilation.Assembly, compilation))
                {
                    filters.Add(new FilterModel(GetFullName(filterType), order));
                }
                else
                {
                    var location = attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? typeSymbol.Locations.FirstOrDefault();
                    diagnostics.Add(new DiagnosticInfo(Diagnostics.FilterNotReferable, location, filterType.ToDisplayString()));
                }
            }

            currentType = currentType.BaseType;
        }

        return new(filters);
    }

    private static CommandModel? ExtractCommandModel(ITypeSymbol typeSymbol)
    {
        var attribute = typeSymbol.GetAttributes()
            .FirstOrDefault(static x => x.AttributeClass.HasFullyQualifiedMetadataName(CommandAttributeFullName));
        if (attribute is null)
        {
            return null;
        }

        var name = attribute.ConstructorArguments.Length > 0
            ? attribute.ConstructorArguments[0].Value?.ToString() ?? string.Empty
            : string.Empty;
        var description = attribute.ConstructorArguments.Length > 1
            ? attribute.ConstructorArguments[1].Value?.ToString()
            : null;

        return new CommandModel(name, description);
    }

    private static EquatableArray<OptionModel> ExtractOptionModels(ITypeSymbol typeSymbol, SemanticModel semanticModel, List<DiagnosticInfo> diagnostics, ref bool hasErrorType)
    {
        var options = new List<OptionModel>();
        var declarations = new List<(string Property, Location? Location)>();

        var hidden = new HashSet<string>(StringComparer.Ordinal);

        var hierarchyLevel = 0;
        var currentType = typeSymbol;
        while ((currentType is not null) && (currentType.SpecialType != SpecialType.System_Object))
        {
            var declared = new List<string>();
            var propertyIndex = 0;
            foreach (var member in currentType.GetMembers())
            {
                if (member.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal)
                {
                    declared.Add(member.Name);
                }

                if ((member is not IPropertySymbol property) || property.IsStatic || property.IsIndexer)
                {
                    continue;
                }

                var hiddenDeclaringType = hidden.Contains(member.Name) ? currentType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : null;

                foreach (var attribute in property.GetAttributes())
                {
                    if (attribute.AttributeClass is null)
                    {
                        continue;
                    }

                    // Check BaseOptionAttribute derived
                    var baseType = attribute.AttributeClass;
                    while (baseType is not null)
                    {
                        if (baseType.HasFullyQualifiedMetadataName(BaseOptionAttributeFullName))
                        {
                            break;
                        }
                        baseType = baseType.BaseType;
                    }

                    if (baseType is null)
                    {
                        continue;
                    }

                    if ((property.DeclaredAccessibility != Accessibility.Public) ||
                        (property.SetMethod is not { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false }))
                    {
                        diagnostics.Add(new DiagnosticInfo(Diagnostics.OptionNotWritable, property.Locations.FirstOrDefault(), property.ToDisplayString()));
                        break;
                    }

                    // Get property type
                    var propertyType = property.Type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable);
                    hasErrorType |= HasErrorType(property.Type);

                    // Extract option information
                    var order = int.MaxValue;
                    var name = string.Empty;
                    var aliases = Array.Empty<string>();
                    string? description = null;
                    var required = false;
                    string? defaultValue = null;
                    var completions = Array.Empty<string>();

                    // Constructor arguments: order, name, aliases
                    if (attribute.ConstructorArguments.Length >= 2)
                    {
                        if (attribute.ConstructorArguments[0].Type?.SpecialType == SpecialType.System_Int32)
                        {
                            // With order
                            order = attribute.ConstructorArguments[0].Value is int orderValue ? orderValue : int.MaxValue;
                            name = attribute.ConstructorArguments[1].Value?.ToString() ?? string.Empty;
                            if (attribute.ConstructorArguments.Length >= 3)
                            {
                                aliases = ExtractAliases(attribute.ConstructorArguments[2]);
                            }
                        }
                        else
                        {
                            // No order
                            name = attribute.ConstructorArguments[0].Value?.ToString() ?? string.Empty;
                            if (attribute.ConstructorArguments.Length >= 2)
                            {
                                aliases = ExtractAliases(attribute.ConstructorArguments[1]);
                            }
                        }
                    }

                    // Named arguments
                    foreach (var namedArg in attribute.NamedArguments)
                    {
                        switch (namedArg.Key)
                        {
                            case DescriptionPropertyName:
                                description = namedArg.Value.Value?.ToString();
                                break;
                            case RequiredPropertyName:
                                required = namedArg.Value.Value is true;
                                break;
                            case DefaultValuePropertyName:
                                if (namedArg.Value.TryToCSharpExpression(property.Type, semanticModel, semanticModel.SyntaxTree.Length, out var expression))
                                {
                                    defaultValue = expression;
                                }
                                else
                                {
                                    diagnostics.Add(new DiagnosticInfo(
                                        Diagnostics.DefaultValueNotConvertible,
                                        property.Locations.FirstOrDefault(),
                                        property.ToDisplayString(),
                                        property.Type.ToDisplayString()));
                                }
                                break;
                            case CompletionsPropertyName:
                                completions = ExtractCompletions(namedArg.Value);
                                break;
                        }
                    }

                    options.Add(new OptionModel(
                        property.Name,
                        propertyType,
                        order,
                        hierarchyLevel,
                        propertyIndex,
                        name,
                        new EquatableArray<string>(aliases),
                        description,
                        required,
                        defaultValue,
                        new EquatableArray<string>(completions),
                        hiddenDeclaringType));
                    declarations.Add((property.ToDisplayString(), property.Locations.FirstOrDefault()));

                    propertyIndex++;
                }
            }

            hidden.UnionWith(declared);
            currentType = currentType.BaseType;
            hierarchyLevel--;
        }

        ValidateOptionAliases(options, declarations, diagnostics);

        return new(options);
    }

    private static void ValidateOptionAliases(List<OptionModel> options, List<(string Property, Location? Location)> declarations, List<DiagnosticInfo> diagnostics)
    {
        var owners = new Dictionary<string, int>(StringComparer.Ordinal);
        var indexes = Enumerable.Range(0, options.Count)
            .OrderBy(x => options[x].Order)
            .ThenBy(x => options[x].HierarchyLevel)
            .ThenBy(x => options[x].PropertyIndex);
        foreach (var index in indexes)
        {
            var option = options[index];
            ValidateOptionAlias(owners, index, option.Name, declarations[index], diagnostics);
            foreach (var alias in option.Aliases)
            {
                ValidateOptionAlias(owners, index, alias, declarations[index], diagnostics);
            }
        }
    }

    private static void ValidateOptionAlias(Dictionary<string, int> owners, int index, string alias, (string Property, Location? Location) declaration, List<DiagnosticInfo> diagnostics)
    {
        if (owners.TryGetValue(alias, out var owner))
        {
            if (owner != index)
            {
                diagnostics.Add(new DiagnosticInfo(Diagnostics.OptionAliasDuplicated, declaration.Location, declaration.Property, alias));
            }

            return;
        }

        owners.Add(alias, index);
    }

    private static string[] ExtractAliases(TypedConstant typedConstant)
    {
        if (typedConstant is { Kind: TypedConstantKind.Array, IsNull: false, Values.IsEmpty: false })
        {
            var result = new List<string>();

            foreach (var element in typedConstant.Values)
            {
                if (element.Value is string str)
                {
                    result.Add(str);
                }
            }

            return [.. result];
        }

        return [];
    }

    private static string[] ExtractCompletions(TypedConstant typedConstant)
    {
        if (typedConstant is { Kind: TypedConstantKind.Array, IsNull: false, Values.IsEmpty: false })
        {
            var result = new List<string>();

            foreach (var element in typedConstant.Values)
            {
                result.Add(ConvertValueToString(element));
            }

            return [.. result];
        }

        return [];
    }

    private static string ConvertValueToString(TypedConstant typedConstant)
    {
        if (typedConstant.Type?.TypeKind == TypeKind.Enum)
        {
            if (typedConstant.Type is INamedTypeSymbol enumType)
            {
                var name = enumType.GetMembers()
                    .OfType<IFieldSymbol>()
                    .FirstOrDefault(x => (x is { HasConstantValue: true }) && Equals(x.ConstantValue, typedConstant.Value))
                    ?.Name;
                return name ?? string.Empty;
            }

            return string.Empty;
        }

        return Convert.ToString(typedConstant.Value, CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static IEnumerable<DiagnosticInfo> SelectDiagnostics(Result<SettingModel> setting, ImmutableArray<TargetModel> targets)
    {
        var addedTypes = SelectAddedTypes(targets);

        return targets
            .Where(x => addedTypes.Contains(x.TypeFullName))
            .SelectMany(static x => x.Diagnostics)
            .Where(x => setting.Value.Enable || !x.Descriptor.Equals(Diagnostics.FilterNotReferable))
            .Concat(setting.Diagnostics)
            .Distinct();
    }

    private static InitializerModel SelectCommands(SettingModel setting, ImmutableArray<TargetModel> targets)
    {
        var addedTypes = SelectAddedTypes(targets);
        var selectedTypes = new HashSet<string>(StringComparer.Ordinal);
        var added = new List<CommandTypeModel>();
        var declared = new List<CommandTypeModel>();
        foreach (var target in targets)
        {
            if (!setting.Enable || (target.Command is null) || !selectedTypes.Add(target.TypeFullName))
            {
                continue;
            }

            if (addedTypes.Contains(target.TypeFullName))
            {
                added.Add(target.Command);
            }
            else if ((target.Diagnostics.Count == 0) && !target.HasErrorType)
            {
                declared.Add(target.Command);
            }
        }

        return new InitializerModel(new(added), new(declared));
    }

    private static HashSet<string> SelectAddedTypes(ImmutableArray<TargetModel> targets) =>
        new(targets.Where(static x => x.IsAdded).Select(static x => x.TypeFullName), StringComparer.Ordinal);

    // ------------------------------------------------------------
    // Generator
    // ------------------------------------------------------------

    private static void Execute(SourceProductionContext context, InitializerModel initializer)
    {
        var (added, declared) = initializer;
        if ((added.Count == 0) && (declared.Count == 0))
        {
            return;
        }

        // Build initializer source
        using var builder = new SourceBuilder();

        builder.AutoGenerated();
        builder.EnableNullable();
        builder.NewLine();

        // class
        builder
            .Indent()
            .Append("[global::System.Obsolete]")
            .NewLine();
        builder
            .Indent()
            .Append("file static class CommandInitializer")
            .NewLine();
        builder.BeginScope();

        // method
        builder
            .Indent()
            .Append("[global::System.Runtime.CompilerServices.ModuleInitializer]")
            .NewLine();
        BeginMethod(builder, "public static void Initialize()");

        GenerateRegistrations(builder, added);

        if (declared.Count > 0)
        {
            builder
                .Indent()
                .Append("if (!global::Smart.CommandLine.Hosting.CommandMetadataProvider.IsReflectionSupported)")
                .NewLine();
            builder.BeginScope();
            builder
                .Indent()
                .Append("InitializeDeclared();")
                .NewLine();
            builder.EndScope();
        }

        builder.EndScope();

        if (declared.Count > 0)
        {
            builder.NewLine();
            BeginMethod(builder, "private static void InitializeDeclared()");

            GenerateRegistrations(builder, declared);

            builder.EndScope();
        }

        builder.EndScope();

        // Add source
        context.AddSource("CommandInitializer.g.cs", builder);
    }

    private static void BeginMethod(SourceBuilder builder, string signature)
    {
        builder
            .Indent()
            .Append("[global::System.Diagnostics.CodeAnalysis.Experimental(\"SCL9999\")]")
            .NewLine();
        builder
            .Indent()
            .Append(signature)
            .NewLine();
        builder.BeginScope();
    }

    private static void GenerateRegistrations(SourceBuilder builder, EquatableArray<CommandTypeModel> commands)
    {
        foreach (var command in commands)
        {
            builder
                .Indent()
                .Append("// ")
                .Append(command.TypeFullName)
                .NewLine();

            // AddCommandModel
            if (command.CommandInfo is not null)
            {
                builder
                    .Indent()
                    .Append("global::Smart.CommandLine.Hosting.CommandMetadataProvider.AddCommandMetadata<")
                    .Append(command.TypeFullName)
                    .Append(">(");
                builder.Append(ToStringLiteral(command.CommandInfo.Name));
                if (!String.IsNullOrEmpty(command.CommandInfo.Description))
                {
                    builder
                        .Append(", ")
                        .Append(ToStringLiteral(command.CommandInfo.Description!));
                }
                builder
                    .Append(");")
                    .NewLine();
            }

            // AddFilterDescriptor
            foreach (var filter in command.Filters)
            {
                builder
                    .Indent()
                    .Append("global::Smart.CommandLine.Hosting.CommandMetadataProvider.AddFilterDescriptor<")
                    .Append(command.TypeFullName)
                    .Append(", ")
                    .Append(filter.FilterType)
                    .Append(">(")
                    .Append(filter.Order)
                    .Append(");")
                    .NewLine();
            }

            // AddActionBuilder
            if (command.ImplementsHandler)
            {
                GenerateActionBuilder(builder, command);
            }

            builder.NewLine();
        }
    }

    private static void GenerateActionBuilder(SourceBuilder builder, CommandTypeModel command)
    {
        var options = command.Options;
        var sortedOptions = options.Count > 0
            ? options.OrderBy(static x => x.Order).ThenBy(static x => x.HierarchyLevel).ThenBy(static x => x.PropertyIndex).ToList()
            : [];

        builder
            .Indent()
            .Append("global::Smart.CommandLine.Hosting.CommandMetadataProvider.AddActionBuilder<")
            .Append(command.TypeFullName)
            .Append(">(static context =>")
            .NewLine();
        builder
            .Indent()
            .Append("{")
            .NewLine();
        builder.IndentLevel++;

        // Generate option variables
        for (var i = 0; i < sortedOptions.Count; i++)
        {
            var (_, propertyType, _, _, _, name, aliases, description, required, defaultValue, completions, _) = sortedOptions[i];
            var optionVar = $"option{i}";

            builder
                .Indent()
                .Append("var ")
                .Append(optionVar)
                .Append(" = new global::System.CommandLine.Option<")
                .Append(propertyType)
                .Append(">(")
                .Append(ToStringLiteral(name));

            // Add aliases
            if (aliases.Count > 0)
            {
                foreach (var alias in aliases)
                {
                    builder
                        .Append(", ")
                        .Append(ToStringLiteral(alias));
                }
            }

            builder
                .Append(");")
                .NewLine();

            // Set description
            if (!String.IsNullOrEmpty(description))
            {
                builder
                    .Indent()
                    .Append(optionVar)
                    .Append(".Description = ")
                    .Append(ToStringLiteral(description!))
                    .Append(";")
                    .NewLine();
            }

            // Set required
            if (required)
            {
                builder
                    .Indent()
                    .Append(optionVar)
                    .Append(".Required = true;")
                    .NewLine();
            }

            // Set default value
            if (defaultValue is not null)
            {
                builder
                    .Indent()
                    .Append(optionVar)
                    .Append(".DefaultValueFactory = static _ => ")
                    .Append(defaultValue)
                    .Append(";")
                    .NewLine();
            }

            // Set completions
            if (completions.Count > 0)
            {
                builder
                    .Indent()
                    .Append("global::System.CommandLine.CompletionSourceExtensions.Add(")
                    .Append(optionVar)
                    .Append(".CompletionSources");
                foreach (var completion in completions)
                {
                    builder
                        .Append(", ")
                        .Append(ToStringLiteral(completion));
                }
                builder
                    .Append(");")
                    .NewLine();
            }

            // Add option to context
            builder
                .Indent()
                .Append("context.AddOption(")
                .Append(optionVar)
                .Append(");")
                .NewLine();

            builder.NewLine();
        }

        // Generate Binder
        if (sortedOptions.Count > 0)
        {
            builder
                .Indent()
                .Append("context.Binder = (command, result) =>")
                .NewLine();
            builder
                .Indent()
                .Append("{")
                .NewLine();
            builder.IndentLevel++;

            builder
                .Indent()
                .Append("var target = (")
                .Append(command.TypeFullName)
                .Append(")command;")
                .NewLine();

            builder.NewLine();
        }

        // Set property values
        for (var i = 0; i < sortedOptions.Count; i++)
        {
            var option = sortedOptions[i];
            var optionVar = $"option{i}";

            builder
                .Indent()
                .Append("if (result.GetResult(")
                .Append(optionVar)
                .Append(option.DefaultValue is null ? ") is { Implicit: false })" : ") is not null)")
                .NewLine();
            builder.BeginScope();
            builder
                .Indent()
                .Append(option.HiddenDeclaringTypeFullName is null ? "target" : $"(({option.HiddenDeclaringTypeFullName})target)")
                .Append(".")
                .Append(CSharpIdentifier.Escape(option.PropertyName))
                .Append(" = result.GetValue(")
                .Append(optionVar)
                .Append(")!;")
                .NewLine();
            builder.EndScope();
        }

        if (sortedOptions.Count > 0)
        {
            builder.IndentLevel--;
            builder
                .Indent()
                .Append("};")
                .NewLine();

            builder.NewLine();
        }

        // Generate Operation
        builder
            .Indent()
            .Append("context.Operation = static (command, _, commandContext) => command.ExecuteAsync(commandContext);")
            .NewLine();

        builder.IndentLevel--;
        builder
            .Indent()
            .Append("});")
            .NewLine();
    }

    private static string ToStringLiteral(string value) => SymbolDisplay.FormatLiteral(value, quote: true);
}
