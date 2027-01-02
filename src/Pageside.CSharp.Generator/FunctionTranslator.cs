using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Pageside.CSharp.Generator;

/// <summary>Translates what is in a method. It goes by what the C# compiler has understood, and not by the text.</summary>
/// <param name="translator">Knows about everything outside the method.</param>
/// <param name="method">The method, or null for the value of a field.</param>
internal sealed class FunctionTranslator(Translator translator, IMethodSymbol? method)
{
    private readonly Dictionary<ISymbol, string> _names = new(SymbolEqualityComparer.Default);
    private readonly HashSet<string> _taken = [];
    /// <summary>What <c>new T { X = 1 }</c> is about while its braces are translated.</summary>
    private readonly Stack<string> _receivers = new();
    /// <summary>What a question mark, as in <c>a?.B</c>, or a pattern is about.</summary>
    private readonly Stack<string> _instances = new();
    /// <summary>Where a break goes: null for a loop, and a label for a switch.</summary>
    private readonly Stack<(ILabelSymbol Exit, string? Label)> _exits = new();
    /// <summary>Events whose element is needed after an await. The browser has forgotten it by then.</summary>
    private readonly HashSet<IParameterSymbol> _kept = new(SymbolEqualityComparer.Default);
    private List<string> _declared = [];
    private StringBuilder _output = new();
    private int _depth = 1;
    private int _temporaries;

    // ---- Names

    public void Declare(ImmutableArray<IParameterSymbol> parameters)
    {
        foreach (var parameter in parameters)
        {
            Declare(parameter);
        }
    }

    /// <summary>A name for a local variable or a parameter. Two never have the same in a method.</summary>
    public string Declare(ISymbol symbol)
    {
        var wanted = symbol.Name is "" or "_" ? "_" : Js.IsReserved(symbol.Name) ? symbol.Name + "$" : symbol.Name;
        var name = wanted;
        for (var i = 2; !_taken.Add(name); i++)
        {
            name = $"{wanted}${i}";
        }

        return _names[symbol] = name;
    }

    /// <summary>What is between the parentheses of a function, when what is in it has been translated.</summary>
    public string Parameters(IMethodSymbol function) => string.Join(", ",
        function.Parameters.Select(Name).Concat(function.Parameters.Where(_kept.Contains).Select(p => $"{Name(p)}$target = {Name(p)}.currentTarget")));

    private string Name(ISymbol symbol) => _names.TryGetValue(symbol, out var name) ? name : Declare(symbol);

    /// <summary>A variable that is declared before the statement.</summary>
    private string Before(ISymbol symbol)
    {
        var name = Name(symbol);
        if (!_declared.Contains(name))
        {
            _declared.Add(name);
        }

        return name;
    }

    private string Temporary()
    {
        var name = $"$t{++_temporaries}";
        _declared.Add(name);
        return name;
    }

    private static bool IsSimple(string code) => Regex.IsMatch(code, @"^[\w$]+$");

    private void Error(IOperation operation, string message) => translator.Error(operation, message);

    private string Unsupported(IOperation operation, string? what = null)
    {
        if (operation.ChildOperations.Any(o => o.Kind == OperationKind.Invalid))
        {
            translator.HasInvalidCode = true;
        }
        else
        {
            Error(operation, $"{what ?? $"'{operation.Syntax}'"} isn't supported in the browser.");
        }

        return "undefined";
    }

    // ---- Statements

    /// <summary>What is between the braces of a function.</summary>
    public string Body(IBlockOperation block)
    {
        var (output, declared) = (_output, _declared);
        (_output, _declared) = (new(), []);
        foreach (var statement in block.Operations)
        {
            Statement(statement);
        }

        var body = _output.ToString();
        (_output, _declared) = (output, declared);
        return body;
    }

    /// <summary>An expression that gets a function of its own when it needs variables.</summary>
    public string Lambda(Func<string> expression)
    {
        var declared = _declared;
        _declared = [];
        var code = expression();
        code = _declared.Count == 0 ? code : $"(() => {{ let {string.Join(", ", _declared)}; return {code}; }})()";
        _declared = declared;
        return code;
    }

    private void Line(string code) => _output.Append(' ', _depth * 2).Append(code).Append('\n');

    private void Statement(IOperation operation)
    {
        var (output, declared) = (_output, _declared);
        (_output, _declared) = (new(), []);
        Write(operation);
        var (written, names) = (_output, _declared);
        (_output, _declared) = (output, declared);
        if (names.Count > 0)
        {
            Line($"let {string.Join(", ", names)};");
        }

        _output.Append(written);
    }

    private void Block(IOperation operation)
    {
        _depth++;
        foreach (var statement in operation is IBlockOperation block ? block.Operations : [operation])
        {
            Statement(statement);
        }

        _depth--;
    }

    private void Write(IOperation operation)
    {
        switch (operation)
        {
            case IBlockOperation:
                Line("{");
                Block(operation);
                Line("}");
                break;
            case IVariableDeclarationGroupOperation group:
                foreach (var variable in group.Declarations.SelectMany(d => d.Declarators))
                {
                    if (variable.Symbol.RefKind != RefKind.None)
                    {
                        Unsupported(variable, "A ref variable");
                    }

                    var value = variable.GetVariableInitializer() is { } initializer ? " = " + Js.Bare(Expression(initializer.Value)) : "";
                    if (!variable.Symbol.IsConst)
                    {
                        Line($"let {Name(variable.Symbol)}{value};");
                    }
                }

                break;
            case IUsingDeclarationOperation group when IsNothingToDispose(group.DeclarationGroup):
                Statement(group.DeclarationGroup);
                break;
            case IUsingOperation { Resources: IVariableDeclarationGroupOperation group, Body: IBlockOperation block } when IsNothingToDispose(group):
                Line("{");
                _depth++;
                Statement(group);
                _depth--;
                Block(block);
                Line("}");
                break;
            case IExpressionStatementOperation statement:
                Line($"{Js.Bare(Effect(statement.Operation))};");
                break;
            case IReturnOperation { Kind: OperationKind.Return } result:
                if (result.ReturnedValue is null)
                {
                    if (!result.IsImplicit)
                    {
                        Line("return;");
                    }
                }
                else if (result.ReturnedValue.Type?.SpecialType == SpecialType.System_Void)
                {
                    Line($"{Js.Bare(Effect(result.ReturnedValue))};");
                }
                else
                {
                    Line($"return {Js.Bare(Expression(result.ReturnedValue))};");
                }

                break;
            case IConditionalOperation condition:
                Line($"if ({Js.Bare(Expression(condition.Condition))}) {{");
                Block(condition.WhenTrue);
                if (condition.WhenFalse is not null)
                {
                    Line("} else {");
                    Block(condition.WhenFalse);
                }

                Line("}");
                break;
            case ILocalFunctionOperation { Body: not null } function:
                if (function.Symbol.Parameters.Any(p => p.RefKind != RefKind.None))
                {
                    Unsupported(function, $"The function '{function.Symbol.Name}'");
                    break;
                }

                Declare(function.Symbol.Parameters);
                _depth++;
                var body = Body(function.Body);
                _depth--;
                Line($"{Async(function.Symbol)}function {Name(function.Symbol)}({Parameters(function.Symbol)}) {{");
                _output.Append(body);
                Line("}");
                break;
            case IForEachLoopOperation loop:
                ForEach(loop);
                break;
            case IForLoopOperation loop:
                Line("{");
                _depth++;
                foreach (var start in loop.Before)
                {
                    Statement(start);
                }

                Line($"for (; {(loop.Condition is null ? "" : Js.Bare(Expression(loop.Condition)))}; "
                    + $"{string.Join(", ", loop.AtLoopBottom.Select(o => Js.Bare(Effect(o is IExpressionStatementOperation s ? s.Operation : o))))}) {{");
                Loop(loop);
                Line("}");
                _depth--;
                Line("}");
                break;
            case IWhileLoopOperation { Condition: not null } loop:
                Line(loop.ConditionIsTop ? $"while ({Js.Bare(Expression(loop.Condition))}) {{" : "do {");
                Loop(loop);
                Line(loop.ConditionIsTop ? "}" : $"}} while ({Js.Bare(Expression(loop.Condition))});");
                break;
            case IBranchOperation { BranchKind: BranchKind.Break } branch:
                Line(_exits.First(e => SymbolEqualityComparer.Default.Equals(e.Exit, branch.Target)).Label is { } label ? $"break {label};" : "break;");
                break;
            case IBranchOperation { BranchKind: BranchKind.Continue }:
                Line("continue;");
                break;
            case ISwitchOperation choice:
                Switch(choice);
                break;
            case IThrowOperation { Exception: not null } error:
                Line($"throw {Expression(error.Exception)};");
                break;
            case IThrowOperation:
                Line("throw error$;");
                break;
            case ITryOperation attempt:
                Try(attempt);
                break;
            case IEmptyOperation:
                break;
            case IInvalidOperation:
                translator.HasInvalidCode = true;
                break;
            default:
                Unsupported(operation);
                break;
        }
    }

    private void Loop(ILoopOperation loop)
    {
        _exits.Push((loop.ExitLabel, null));
        Block(loop.Body);
        _exits.Pop();
    }

    private void ForEach(IForEachLoopOperation loop)
    {
        if (loop.IsAsynchronous)
        {
            Unsupported(loop, "await foreach");
            return;
        }

        var items = Items(loop.Collection);
        if (loop.LoopControlVariable is IVariableDeclaratorOperation variable)
        {
            Line($"for (const {Name(variable.Symbol)} of {items}) {{");
            Loop(loop);
        }
        else
        {
            Line($"for (const item$ of {items}) {{");
            _depth++;
            var declared = _declared;
            _declared = [];
            var code = Deconstruct(loop.LoopControlVariable, "item$", loop.Collection.Type!.Kind() == Kind.Map ? null : loop.Collection.Type!.ElementType());
            Line($"let {string.Join(", ", _declared.DefaultIfEmpty("_"))};");
            Line($"{Js.Bare(code)};");
            _declared = declared;
            _depth--;
            Loop(loop);
        }

        Line("}");
    }

    private void Switch(ISwitchOperation choice)
    {
        var label = $"switch${++_temporaries}";
        _exits.Push((choice.ExitLabel, label));
        Line($"{label}: {{");
        _depth++;
        Line($"const {label}$value = {Js.Bare(Expression(choice.Value))};");
        // The default comes last here, wherever it is.
        foreach (var section in choice.Cases.OrderBy(c => c.Clauses.Any(x => x is IDefaultCaseClauseOperation)))
        {
            _depth++;
            var (output, declared) = (_output, _declared);
            (_output, _declared) = (new(), []);
            var tests = section.Clauses.Select(clause => clause switch
            {
                IDefaultCaseClauseOperation => "true",
                ISingleValueCaseClauseOperation single => translator.Same($"{label}$value", Expression(single.Value), choice.Value.Type!, single.Syntax.GetLocation()),
                IPatternCaseClauseOperation pattern => Pattern(pattern.Pattern, $"{label}$value")
                    + (pattern.Guard is null ? "" : $" && {Expression(pattern.Guard)}"),
                _ => Unsupported(clause),
            }).ToList();
            var names = _declared;
            (_output, _declared) = (output, declared);
            _depth--;
            if (names.Count > 0)
            {
                Line($"let {string.Join(", ", names)};");
            }

            Line($"if ({(tests.Contains("true") ? "true" : string.Join(" || ", tests))}) {{");
            _depth++;
            foreach (var statement in section.Body)
            {
                Block(statement is IBlockOperation block ? block : statement);
            }

            _depth--;
            Line("}");
        }

        _depth--;
        Line("}");
        _exits.Pop();
    }

    private void Try(ITryOperation attempt)
    {
        Line("try {");
        Block(attempt.Body);
        if (attempt.Catches.Length > 0)
        {
            // The dollar sign keeps it apart from what the page calls error.
            Line("} catch (error$) {");
            _depth++;
            foreach (var handler in attempt.Catches)
            {
                if (handler.ExceptionDeclarationOrExpression is IVariableDeclaratorOperation variable)
                {
                    Line($"let {Name(variable.Symbol)} = error$;");
                }
            }

            _depth--;
            var tests = attempt.Catches.Select(Caught).ToList();
            if (tests[0] == "")
            {
                Block(attempt.Catches[0].Handler);
            }
            else
            {
                _depth++;
                for (var i = 0; i < tests.Count; i++)
                {
                    Line((i > 0 ? "} else " : "") + (tests[i] == "" ? "{" : $"if ({tests[i]}) {{"));
                    Block(attempt.Catches[i].Handler);
                }

                Line(tests.Last() == "" ? "}" : "} else throw error$;");
                _depth--;
            }
        }

        if (attempt.Finally is not null)
        {
            Line("} finally {");
            Block(attempt.Finally);
        }

        Line("}");
    }

    /// <summary>Whether they only are something that the browser cleans up by itself.</summary>
    private static bool IsNothingToDispose(IVariableDeclarationGroupOperation group) =>
        group.Declarations.SelectMany(d => d.Declarators).All(d => d.Symbol.Type.GetMembers("Dispose").Any(m => Library.Find(m) is not null));

    /// <summary>The test of whether a catch is for an error, or an empty string if it is for all of them.</summary>
    private string Caught(ICatchClauseOperation handler)
    {
        var name = handler.ExceptionType?.ToDisplayString();
        if (name == "System.SystemException")
        {
            Unsupported(handler, "Catching SystemException");
        }

        var type = name is null or "object" or "System.Exception" ? "" : $"net.isError(error$, {Js.String(handler.ExceptionType!.Name)})";
        var filter = handler.Filter is null ? "" : $"({Expression(handler.Filter)})";
        return type != "" && filter != "" ? $"{type} && {filter}" : type + filter;
    }

    // ---- Expressions

    /// <summary>An expression whose value nobody uses.</summary>
    private string Effect(IOperation operation) => operation switch
    {
        IIncrementOrDecrementOperation step => Step(step, wantsOld: false),
        IConditionalAccessOperation access => Access(access),
        _ => Expression(operation),
    };

    public string Expression(IOperation operation)
    {
        if (operation is { ConstantValue: { HasValue: true, Value: var constant }, Type: { } type })
        {
            return Literal(constant, type, operation);
        }

        switch (operation)
        {
            case ILiteralOperation:
                return "null";
            case ILocalReferenceOperation local:
                return local.IsDeclaration ? Before(local.Local) : Name(local.Local);
            case IParameterReferenceOperation parameter:
                return parameter.Parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor
                    && !SymbolEqualityComparer.Default.Equals(constructor, method)
                        ? $"self.{parameter.Parameter.Name}$"
                        : Name(parameter.Parameter);
            case IInstanceReferenceOperation instance:
                return instance.ReferenceKind switch
                {
                    InstanceReferenceKind.ImplicitReceiver => _receivers.Peek(),
                    InstanceReferenceKind.PatternInput => _instances.Peek(),
                    _ => "self",
                };
            case IConditionalAccessInstanceOperation:
                return _instances.Peek();
            case IFieldReferenceOperation field:
                return Field(field);
            case IPropertyReferenceOperation property:
                return Property(property);
            case IArrayElementReferenceOperation element when element.Indices.Length == 1:
                return Element(Expression(element.ArrayReference), element.Indices[0], null);
            case IImplicitIndexerReferenceOperation indexer:
                return Element(Expression(indexer.Instance), indexer.Argument, null);
            case IInvocationOperation call:
                return Call(call);
            case IObjectCreationOperation creation:
                return Create(creation);
            case IAnonymousObjectCreationOperation creation:
                return $"({{ {string.Join(", ", creation.Initializers.Select(i => i is ISimpleAssignmentOperation { Target: IPropertyReferenceOperation p } a
                    ? $"{p.Property.Name}: {Expression(a.Value)}" : Unsupported(i)))} }})";
            case IWithOperation copy:
                return Initialize($"{{ ...{Expression(copy.Operand)} }}", copy.Initializer);
            case IArrayCreationOperation array:
                return array.Initializer is not null ? List(array.Initializer.ElementValues)
                    : array.DimensionSizes.Length == 1
                        ? $"net.array({Expression(array.DimensionSizes[0])}, {translator.Default(array.Type!.ElementType(), array.Syntax.GetLocation())})"
                        : Unsupported(array);
            case ICollectionExpressionOperation collection:
                return Collection(collection);
            case ITupleOperation tuple:
                return List(tuple.Elements);
            case IDelegateCreationOperation creation:
                return Expression(creation.Target);
            case IAnonymousFunctionOperation function:
                return Function(function);
            case IMethodReferenceOperation reference:
                return MethodGroup(reference);
            case IConversionOperation conversion:
                return Conversion(conversion);
            case IBinaryOperation binary:
                return Binary(binary);
            case ITupleBinaryOperation tuples when tuples.OperatorKind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals:
                var equal = translator.Same(Expression(tuples.LeftOperand), Expression(tuples.RightOperand), tuples.LeftOperand.Type ?? tuples.RightOperand.Type!, tuples.Syntax.GetLocation());
                return tuples.OperatorKind == BinaryOperatorKind.Equals ? equal : $"!{equal}";
            case IUnaryOperation unary:
                return Unary(unary);
            case IIncrementOrDecrementOperation step:
                return Step(step, step.IsPostfix);
            case ISimpleAssignmentOperation assignment:
                return assignment.IsRef ? Unsupported(assignment) : Assign(assignment.Target, _ => Expression(assignment.Value), once: true);
            case ICompoundAssignmentOperation assignment:
                return Compound(assignment);
            case ICoalesceAssignmentOperation assignment:
                var place = Place(assignment.Target, once: false);
                return $"({place.Prepare}{place.Read} ?? ({place.Write(Expression(assignment.Value))}))";
            case IDeconstructionAssignmentOperation deconstruction:
                return Deconstruct(deconstruction.Target, Expression(deconstruction.Value), deconstruction.Value.Type);
            case IDeclarationExpressionOperation declaration:
                return Expression(declaration.Expression);
            case IConditionalOperation { WhenFalse: not null } choice:
                return $"({Expression(choice.Condition)} ? {Expression(choice.WhenTrue)} : {Expression(choice.WhenFalse)})";
            case ICoalesceOperation coalesce:
                return $"({Expression(coalesce.Value)} ?? {Expression(coalesce.WhenNull)})";
            case IConditionalAccessOperation access:
                return Access(access);
            case IInterpolatedStringOperation text:
                return Interpolated(text);
            case IDefaultValueOperation value:
                return translator.Default(value.Type!, value.Syntax.GetLocation());
            case IIsPatternOperation test:
                return Test(test.Value, value => Pattern(test.Pattern, value));
            case IIsTypeOperation test when SymbolEqualityComparer.Default.Equals(test.ValueOperand.Type!.NotNull(), test.TypeOperand):
                return test.IsNegated ? $"({Expression(test.ValueOperand)} == null)" : $"({Expression(test.ValueOperand)} != null)";
            case ISwitchExpressionOperation choice:
                return Test(choice.Value, value => Arms(choice, value));
            case IThrowOperation { Exception: not null } error:
                return $"net.raise({Expression(error.Exception)})";
            case ITranslatedQueryOperation query:
                return Expression(query.Operation);
            case IParenthesizedOperation parentheses:
                return Expression(parentheses.Operand);
            case IArgumentOperation argument:
                return Expression(argument.Value);
            case IAwaitOperation wait:
                return $"(await {Expression(wait.Operation)})";
            case IInvalidOperation:
                translator.HasInvalidCode = true;
                return "undefined";
            default:
                return Unsupported(operation);
        }
    }

    public string Literal(object? value, ITypeSymbol type, IOperation operation) => value switch
    {
        null => "null",
        _ when type.Kind() == Kind.Enum && value is long or ulong => Unsupported(operation, "An enum of longs"),
        bool flag => flag ? "true" : "false",
        string text => Js.String(text),
        char character => Js.String(character.ToString()),
        long or ulong => Convert.ToString(value, CultureInfo.InvariantCulture) is var number && number[0] == '-' ? $"({number}n)" : number + "n",
        decimal number => translator.Constant($"net.decimal(\"{number.ToString(CultureInfo.InvariantCulture)}\")"),
        float number => Js.Number(number),
        double number => Js.Number(number),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) is var number && number[0] == '-' ? $"({number})" : number,
    };

    private string List(IEnumerable<IOperation> items) =>
        $"[{string.Join(", ", items.Select(i => i is ISpreadOperation spread ? $"...{Items(spread.Operand)}" : Expression(i)))}]";

    private string Collection(ICollectionExpressionOperation collection)
    {
        var items = List(collection.Elements);
        return collection.Type!.Kind() switch
        {
            Kind.List => items,
            Kind.Set when translator.Key(collection.Type!.ElementType(), collection.Syntax.GetLocation()) is null => $"new Set({items})",
            _ => Unsupported(collection, $"A list of the type '{collection.Type!.ToDisplayString()}'"),
        };
    }

    /// <summary>Something to go through. JavaScript would take two chars as one when they make a single character.</summary>
    private string Items(IOperation operation)
    {
        while (operation is IConversionOperation { IsImplicit: true, OperatorMethod: null } conversion && conversion.Operand.Type is not null)
        {
            operation = conversion.Operand;
        }

        var items = Expression(operation);
        return operation.Type?.SpecialType == SpecialType.System_String ? $"{items}.split(\"\")" : items;
    }

    private string Function(IAnonymousFunctionOperation function)
    {
        Declare(function.Symbol.Parameters);
        if (function.Body.Operations.Length == 1 && function.Body.Operations[0] is IReturnOperation { ReturnedValue: { } value })
        {
            var declared = _declared;
            _declared = [];
            var code = value.Type?.SpecialType == SpecialType.System_Void ? Effect(value) : Expression(value);
            code = _declared.Count == 0 ? $"{Start()} => {code}" : $"{Start()} => {{ let {string.Join(", ", _declared)}; return {code}; }}";
            _declared = declared;
            return code;
        }

        _depth++;
        var body = Body(function.Body);
        _depth--;
        return body.Length == 0 ? $"{Start()} => {{}}" : $"{Start()} => {{\n{body}{new string(' ', _depth * 2)}}}";

        string Start() => $"{Async(function.Symbol)}({Parameters(function.Symbol)})";
    }

    public static string Async(IMethodSymbol function) => function.IsAsync ? "async " : "";

    private string MethodGroup(IMethodReferenceOperation reference)
    {
        var target = reference.Method;
        if (target.MethodKind == MethodKind.LocalFunction)
        {
            return Name(target);
        }

        if (IsServer(reference.Instance, target))
        {
            return translator.ServerCall(reference.Instance?.Type, target, reference);
        }

        var parameters = target.Parameters.Select((_, i) => $"a{i}").ToList();
        var arguments = target.IsStatic ? parameters : [Expression(reference.Instance!), .. parameters];
        return $"({string.Join(", ", parameters)}) => {Call(target, arguments, reference)}";
    }

    // ---- Members

    private string Field(IFieldReferenceOperation reference)
    {
        var field = reference.Field;
        if (field.ContainingType.IsTupleType)
        {
            var tuple = field.CorrespondingTupleField ?? field;
            return $"{Expression(reference.Instance!)}[{int.Parse(tuple.Name.Substring("Item".Length)) - 1}]";
        }

        if (IsServer(reference.Instance, field))
        {
            return ServerOnly(reference, field);
        }

        if (Library.Find(field) is { } code)
        {
            return Fill(code, [], field, reference);
        }

        if (field.IsStatic)
        {
            return field.DeclaringSyntaxReferences.Length > 0
                ? translator.Static(field, reference)
                : Unsupported(reference, $"'{field.ToDisplayString()}'");
        }

        translator.Use(field);
        return $"{Expression(reference.Instance!)}.{field.Name}";
    }

    private string Property(IPropertyReferenceOperation reference)
    {
        var property = reference.Property;
        if (IsServer(reference.Instance, property))
        {
            return ServerOnly(reference, property);
        }

        if (property.IsIndexer && reference.Arguments.Length == 1 && property.ContainingType.Kind() is Kind.List or Kind.String)
        {
            return Element(Expression(reference.Instance!), reference.Arguments[0].Value, null);
        }

        if (Library.Find(property) is { } code)
        {
            if (reference.Instance is IParameterReferenceOperation { Parameter: var parameter } && code.Contains("$0.currentTarget") && IsInAsync(reference, parameter))
            {
                _kept.Add(parameter);
                return code.Replace("$0.currentTarget", $"{Name(parameter)}$target");
            }

            return Fill(code, [.. Receiver(reference.Instance), .. reference.Arguments.Select(a => Expression(a.Value))], property, reference);
        }

        if (Translator.OwnJavaScript(property) is not null)
        {
            return Call(property.GetMethod!, [.. Receiver(reference.Instance)], reference);
        }

        if (property.ContainingType.IsAnonymousType || (!property.IsStatic && !property.IsIndexer && property.ContainingType.Kind() == Kind.Object && property.IsData()))
        {
            translator.Use(property);
            return $"{Expression(reference.Instance!)}.{property.Name}";
        }

        if (property.IsStatic && property.DeclaringSyntaxReferences.Length > 0 && property.IsData())
        {
            return translator.Static(property, reference);
        }

        return Call(property.GetMethod!, [.. Receiver(reference.Instance), .. reference.Arguments.Select(a => Expression(a.Value))], reference);
    }

    /// <summary>Whether there is an async function between something and the function that has the parameter, or that is it.</summary>
    private static bool IsInAsync(IOperation operation, IParameterSymbol parameter)
    {
        for (var current = operation.Parent; current is not null; current = current.Parent)
        {
            var function = current switch
            {
                IAnonymousFunctionOperation lambda => lambda.Symbol,
                ILocalFunctionOperation local => local.Symbol,
                _ => null,
            };
            if (function is { IsAsync: true })
            {
                return true;
            }

            if (SymbolEqualityComparer.Default.Equals(function, parameter.ContainingSymbol))
            {
                return false;
            }
        }

        return parameter.ContainingSymbol is IMethodSymbol { IsAsync: true };
    }

    private string ServerOnly(IOperation use, ISymbol member)
    {
        Error(use, $"'{member.Name}' is only on the server. The browser can only call the methods in '{member.ContainingType.Name}'.");
        return "undefined";
    }

    private IEnumerable<string> Receiver(IOperation? instance) => instance is null ? [] : [Expression(instance)];

    /// <summary>What is at an index or in a range, or puts something there.</summary>
    private string Element(string list, IOperation index, string? value)
    {
        while (index is IConversionOperation { OperatorMethod: not null } conversion)
        {
            index = conversion.Operand;
        }

        if (index is IRangeOperation range && value is null)
        {
            var (start, startFromEnd) = End(range.LeftOperand, "0", "false");
            var (end, endFromEnd) = End(range.RightOperand, "0", "true");
            return $"net.slice({list}, {start}, {startFromEnd}, {end}, {endFromEnd})";
        }

        var (at, fromEnd) = End(index, "", "");
        var last = fromEnd == "true" ? ", true" : "";
        return value is null ? $"net.at({list}, {at}{last})" : $"net.setAt({list}, {at}, {value}{last})";

        (string, string) End(IOperation? operation, string otherwise, string otherwiseFromEnd)
        {
            while (operation is IConversionOperation { OperatorMethod: not null } conversion)
            {
                operation = conversion.Operand;
            }

            return operation is null ? (otherwise, otherwiseFromEnd)
                : operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat } hat ? (Expression(hat.Operand), "true")
                : (operation.Type?.SpecialType == SpecialType.System_Int32 ? Expression(operation) : Unsupported(operation), "false");
        }
    }

    /// <summary>Puts values in the JavaScript for something in .NET.</summary>
    private string Fill(string code, IReadOnlyList<string> values, ISymbol member, IOperation use)
    {
        var location = use.Syntax.GetLocation();
        return Regex.Replace(code, @"\$(?:(\d)|(\w+)\((\w+)(?:, \$(\d))?\))", match =>
        {
            if (match.Groups[1].Success)
            {
                return values[int.Parse(match.Groups[1].Value)];
            }

            if (TypeArgument(member, match.Groups[3].Value) is not { } type)
            {
                // An overload for strings, such as string.Join(string, IEnumerable<string>).
                return "null";
            }

            var hasOwnKey = match.Groups[2].Value is "same" or "map" or "set" && translator.Key(type, location) is not null;
            if (hasOwnKey)
            {
                Error(use, $"'{type.ToDisplayString()}' can't be a key in the browser.");
            }

            if (match.Groups[2].Value == "writeJson" && type.HasFiles())
            {
                Error(use, $"There can be a file in '{type.ToDisplayString()}', and that can't be sent as JSON. Send it to a method in a class marked [Server].");
            }

            return match.Groups[2].Value switch
            {
                "compare" => translator.Compare(type, location),
                "equals" => translator.Equal(type, location),
                "key" => translator.Key(type, location) is { } key ? $"({key})" : "(x => x)",
                "default" => translator.Default(type, location),
                "nullable" => type.IsReferenceType || type.IsNullable() ? "true" : "false",
                "text" => type.SpecialType == SpecialType.System_String ? "null" : $"x => {translator.Text("x", type, location)}",
                "readJson" => translator.Json.Reader(type, use),
                "writeJson" => translator.Json.Writer(type, use),
                "same" => "",
                "map" => "new Map()",
                "set" => $"new Set({(match.Groups[4].Success ? values[int.Parse(match.Groups[4].Value)] : "")})",
                _ => match.Value,
            };
        });
    }

    private static ITypeSymbol? TypeArgument(ISymbol member, string name)
    {
        if (member is IMethodSymbol { IsGenericMethod: true } method && method.TypeParameters.FirstOrDefault(p => p.Name == name) is { } parameter)
        {
            return method.TypeArguments[parameter.Ordinal];
        }

        var type = member.ContainingType;
        return type.TypeParameters.FirstOrDefault(p => p.Name == name) is { } own ? type.TypeArguments[own.Ordinal] : null;
    }

    // ---- Calls

    private string Call(IInvocationOperation call)
    {
        var target = call.TargetMethod;
        switch (target.Name)
        {
            case "Show" when target.ContainingType.ToDisplayString() == "Pageside.CSharp.Markup":
                return Shown(call.Arguments[0].Value);
            case "Spread" when target.ContainingType.ToDisplayString() == "Pageside.CSharp.Markup":
                return Expression(call.Arguments[0].Value);
            case "Create" when target.ContainingType.ToDisplayString() == "Pageside.CSharp.Markup":
                var template = call.Arguments[0].Value is IInvocationOperation view ? translator.Template(view.TargetMethod) : null;
                var holes = ((IArrayCreationOperation)call.Arguments[1].Value).Initializer!.ElementValues;
                return $"$.create({string.Join(", ", new[] { template ?? Unsupported(call) }.Concat(holes.Select(Expression)))})";
            case "Head" when target.ContainingType.ToDisplayString() == "Pageside.CSharp.Markup":
                if (call.Descendants().OfType<IInvocationOperation>().FirstOrDefault(c =>
                    c.TargetMethod.Name == "Title" && c.TargetMethod.ContainingType.ToDisplayString() == "Pageside.CSharp.Markup") is { } title)
                {
                    Error(title, "Put <Title> outside <Head>. The browser changes the title, but only the server writes the rest of the head.");
                }

                // The server has written it, so the browser doesn't need what it is made of.
                return "null";
            case "Field" or "List" when target.ContainingType.OriginalDefinition.ToDisplayString() == "Pageside.CSharp.FormPart<T>":
                return PartOfForm(call);
            case "ToString" when target.Parameters.All(p => p.Type.SpecialType == SpecialType.System_String || p.Type.Name == "IFormatProvider")
                && call.Instance is { Type: { } type } && !HasOwnText(type):
                return Text(Expression(call.Instance), type,
                    call.Arguments.FirstOrDefault(a => a.Parameter!.Type.SpecialType == SpecialType.System_String)?.Value,
                    call.Arguments.FirstOrDefault(a => a.Parameter!.Type.Name == "IFormatProvider")?.Value, call);
            case "Equals" when call.Instance is { Type: { } type } && target.Parameters.Length == 1 && type.SpecialType != SpecialType.System_String
                && (target.IsImplicitlyDeclared || target.DeclaringSyntaxReferences.Length == 0):
                var other = call.Arguments[0].Value;
                while (other is IConversionOperation { IsImplicit: true } conversion)
                {
                    other = conversion.Operand;
                }

                return SymbolEqualityComparer.Default.Equals(other.Type, type)
                    ? translator.Same(Expression(call.Instance), Expression(other), type, call.Syntax.GetLocation())
                    : Unsupported(call);
            case "GetValues" when target.ContainingType.SpecialType == SpecialType.System_Enum && target.TypeArguments.Length == 1:
                var values = target.TypeArguments[0].GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue)
                    .Select(f => Convert.ToInt64(f.ConstantValue, CultureInfo.InvariantCulture)).OrderBy(v => v);
                return $"[{string.Join(", ", values)}]";
            case "Parse" when target.DeclaringSyntaxReferences.Length == 0 && Parse(call) is { } parsed:
                return $"net.required({parsed})";
            case "TryGetValue" or "TryParse" when target.Parameters.Last().RefKind == RefKind.Out && target.DeclaringSyntaxReferences.Length == 0:
                return Try(call);
        }

        if (call.Arguments.FirstOrDefault(a => a.Parameter!.Type.Name == "JsonSerializerOptions") is { Value.ConstantValue: not { HasValue: true, Value: null } } settings)
        {
            return Unsupported(settings, "Other settings for JSON than JsonSerializerOptions.Web");
        }

        if (target.Parameters.FirstOrDefault(p => p.RefKind is RefKind.Ref or RefKind.Out) is { } byReference)
        {
            return Unsupported(call, $"The {byReference.RefKind.ToString().ToLowerInvariant()} parameter '{byReference.Name}'");
        }

        if (method?.ReturnType.Kind() == Kind.View && target.ReturnType.IsTask() && !IsInFunction(call))
        {
            Error(call, $"'{target.Name}' is async, and a page can't wait while it is rendered. Call it in an event or in Effect.");
            return "undefined";
        }

        if (target.ContainingType is { Name: "Enumerable" } && target.Name is "Sum" or "Min" or "Max" or "Average")
        {
            return Statistics(call);
        }

        var (prepare, arguments) = Arguments(call.Arguments);
        if (IsServer(call.Instance, target))
        {
            return Prepared(prepare, $"{translator.ServerCall(call.Instance?.Type, target, call)}({string.Join(", ", arguments)})");
        }

        if (target.MethodKind == MethodKind.DelegateInvoke)
        {
            return $"({prepare}{Expression(call.Instance!)}({string.Join(", ", arguments)}))";
        }

        if (target.MethodKind == MethodKind.LocalFunction)
        {
            return Prepared(prepare, $"{Name(target)}({string.Join(", ", arguments)})");
        }

        return Prepared(prepare, Call(target, [.. Receiver(call.Instance), .. arguments], call));
    }

    /// <summary>A field or a list in a form, for what a lambda such as <c>order => order.Address.City</c> leads to.</summary>
    private string PartOfForm(IInvocationOperation call)
    {
        var isList = call.TargetMethod.Name == "List";
        var lambda = call.Arguments[0].Value.DescendantsAndSelf().OfType<IAnonymousFunctionOperation>().FirstOrDefault();
        var path = lambda?.Body.Operations.Length == 1 ? (lambda.Body.Operations[0] as IReturnOperation)?.ReturnedValue : null;
        while (isList && path is IConversionOperation { IsImplicit: true } conversion)
        {
            path = conversion.Operand;
        }

        var type = path?.Type;
        var properties = new Stack<IPropertySymbol>();
        while (path is IPropertyReferenceOperation { Property: var property, Instance: { } owner } && property.IsData() && owner.Type?.Kind() == Kind.Object)
        {
            properties.Push(property);
            path = owner;
        }

        if (type is null || path is not IParameterReferenceOperation { Parameter: var parameter }
            || !SymbolEqualityComparer.Default.Equals(parameter, lambda!.Symbol.Parameters[0])
            || (properties.Count == 0 && call.Instance?.Type?.Name != "FormRow"))
        {
            Error(call, isList
                ? "The rows must be for a property that is a list, as in form.List(order => order.Lines)."
                : "A field must be for a property that has a value, as in form.Field(order => order.Customer).");
            return "undefined";
        }

        // The browser couldn't make the object that the field is in.
        if (properties.Take(properties.Count - 1).FirstOrDefault(p => p.Type.IsNullable() || p.Type.NullableAnnotation == NullableAnnotation.Annotated) is { } missing)
        {
            Error(call, $"The form can't fill in something in '{missing.Name}', since that can be null.");
            return "undefined";
        }

        if (isList && type.Kind() != Kind.List)
        {
            Error(call, $"The rows of a form can't be in the type '{type.ToDisplayString()}'.");
            return "undefined";
        }

        foreach (var property in properties)
        {
            translator.Use(property);
        }

        var name = Js.String(string.Join(".", properties.Select(p => p.Name)));
        return isList
            ? $"{Expression(call.Instance!)}.list({name})"
            : $"{Expression(call.Instance!)}.field({name}, {translator.FieldType(type, call, properties.LastOrDefault())})";
    }

    private static bool IsServer(IOperation? instance, ISymbol member) =>
        instance?.Type?.IsServer() == true || member.ContainingType?.IsServer() == true;

    private static bool IsInFunction(IOperation operation)
    {
        while (operation.Parent is { } parent)
        {
            if (parent is IAnonymousFunctionOperation or ILocalFunctionOperation)
            {
                return true;
            }

            operation = parent;
        }

        return false;
    }

    private static string Prepared(string prepare, string code) => prepare.Length == 0 ? code : $"({prepare}{code})";

    private string Call(IMethodSymbol target, IReadOnlyList<string> values, IOperation use)
    {
        // An array can be used as an interface that it has. What it does is the same.
        if (Library.Find(target) is { } code)
        {
            return Fill(code, values, target, use);
        }

        if (target.Name is "Min" or "Max" or "Clamp" && target.ContainingType.ToDisplayString() == "System.Math")
        {
            return Limit(target, values, use);
        }

        if (target.IsGenericMethod && target.TypeParameters.Length > 0 && target.TypeParameters.Any(p => p.HasConstructorConstraint))
        {
            return Unsupported(use);
        }

        if (translator.Problem(target) is { } problem)
        {
            Error(use, problem);
            return "undefined";
        }

        return $"{translator.Function(target)}({string.Join(", ", values)})";
    }

    /// <summary>The arguments in the order of the parameters, and what must be done first to work them out in the order they are written.</summary>
    private (string Prepare, List<string> Values) Arguments(ImmutableArray<IArgumentOperation> arguments)
    {
        var inOrder = arguments.Zip(arguments.Skip(1), (a, b) => a.Parameter!.Ordinal < b.Parameter!.Ordinal).All(x => x);
        var prepare = new StringBuilder();
        var values = arguments.Select(argument =>
        {
            var value = argument.Value is ICollectionExpressionOperation or IArrayCreationOperation || argument.ArgumentKind != ArgumentKind.ParamCollection
                ? Expression(argument.Value) : Unsupported(argument);
            if (inOrder || argument.Value.ConstantValue.HasValue || argument.Value is IDelegateCreationOperation || IsSimple(value))
            {
                return (argument.Parameter!.Ordinal, value);
            }

            var name = Temporary();
            prepare.Append($"{name} = {value}, ");
            return (argument.Parameter!.Ordinal, value: name);
        }).OrderBy(a => a.Ordinal).Select(a => a.value).ToList();
        return (prepare.ToString(), values);
    }

    private string Try(IInvocationOperation call)
    {
        var result = Place(call.Arguments.Last().Value, once: true);
        var value = Temporary();
        if (call.TargetMethod.Name == "TryGetValue" && call.TargetMethod.ContainingType.Kind() == Kind.Map)
        {
            var map = Temporary();
            var otherwise = translator.Default(((INamedTypeSymbol)call.Instance!.Type!).TypeArguments[1], call.Syntax.GetLocation());
            return $"({map} = {Expression(call.Instance)}, {value} = {Expression(call.Arguments[0].Value)}, "
                + $"{result.Write($"{map}.get({value}) ?? {otherwise}")}, {map}.has({value}))";
        }

        return Parse(call) is { } parsed
            ? $"({value} = {parsed}, {result.Write($"{value} ?? {translator.Default(call.TargetMethod.ContainingType, call.Syntax.GetLocation())}")}, {value} !== null)"
            : Unsupported(call);
    }

    /// <summary>Reads a number that is written as text. It is null when the text isn't a number.</summary>
    private string? Parse(IInvocationOperation call)
    {
        var (function, limits) = call.TargetMethod.ContainingType.SpecialType switch
        {
            SpecialType.System_Int32 => ("parseInteger", ", -2147483648, 2147483647"),
            SpecialType.System_Int64 => ("parseInteger", ", -9223372036854775808n, 9223372036854775807n"),
            SpecialType.System_Decimal => ("parseDecimal", ""),
            SpecialType.System_Double => ("parseDouble", ""),
            _ => (null, ""),
        };
        var inputs = call.Arguments.Where(a => a.Parameter!.RefKind != RefKind.Out).OrderBy(a => a.Parameter!.Ordinal).ToList();
        return function is null || inputs[0].Parameter!.Type.SpecialType != SpecialType.System_String
            || inputs.Skip(1).Any(i => i.Parameter!.Type.Name != "IFormatProvider")
                ? null
                : $"net.{function}({Expression(inputs[0].Value)}{limits}{(inputs.Count > 1 ? Culture(inputs[1].Value) : "")})";
    }

    /// <summary>Sum, Min, Max and Average, which have an overload for each type of number.</summary>
    private string Statistics(IInvocationOperation call)
    {
        var target = call.TargetMethod;
        var location = call.Syntax.GetLocation();
        if (target.Parameters.Length > 2 || (target.Parameters.Length == 2 && target.Parameters[1].Type.Name != "Func"))
        {
            return Unsupported(call);
        }

        var items = Items(call.Arguments[0].Value);
        var value = call.Arguments.Length == 2 ? Expression(call.Arguments[1].Value) : null;
        var type = target.ReturnType;
        var selected = target.Parameters.Length == 2
            ? ((INamedTypeSymbol)target.Parameters[1].Type).TypeArguments[1]
            : target.Parameters[0].Type.ElementType();
        var nullable = type.IsReferenceType || type.IsNullable() ? "true" : "false";
        if (target.Name is "Min" or "Max")
        {
            return $"net.extreme({items}, {(target.Name == "Min" ? "1" : "-1")}, {translator.Compare(type, location)}, {value ?? "undefined"}, {nullable})";
        }

        var number = selected.NotNull();
        if (number.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_Double or SpecialType.System_Decimal))
        {
            return Unsupported(call);
        }

        if (target.Name == "Sum")
        {
            var add = Operate(BinaryOperatorKind.Add, "a", "b", number, isChecked: true, call);
            return $"net.sum({items}, {translator.Default(number, location)}, (a, b) => {add}{(value is null ? "" : $", {value}")})";
        }

        var zero = number.Kind() == Kind.Long ? "0n" : translator.Default(number, location);
        var plus = number.Kind() == Kind.Decimal ? "net.decimalAdd" : "(a, b) => a + b";
        var divide = number.Kind() switch
        {
            Kind.Decimal => "(sum, n) => net.decimalDivide(sum, net.decimal(String(n)))",
            Kind.Long => "(sum, n) => Number(sum) / n",
            _ => "(sum, n) => sum / n",
        };
        return $"net.average({items}, {zero}, {plus}, {divide}, {value ?? "undefined"}, {nullable})";
    }

    private string Limit(IMethodSymbol target, IReadOnlyList<string> values, IOperation use)
    {
        var kind = target.ReturnType.Kind();
        if (kind is Kind.Integer or Kind.Double or Kind.Float)
        {
            return target.Name == "Clamp" ? $"Math.min(Math.max({values[0]}, {values[1]}), {values[2]})" : $"Math.{target.Name.ToLowerInvariant()}({string.Join(", ", values)})";
        }

        if (kind is not (Kind.Decimal or Kind.Long))
        {
            return Unsupported(use);
        }

        var compare = translator.Compare(target.ReturnType, use.Syntax.GetLocation());
        return target.Name == "Clamp"
            ? $"net.extreme([net.extreme([{values[0]}, {values[1]}], -1, {compare}), {values[2]}], 1, {compare})"
            : $"net.extreme([{values[0]}, {values[1]}], {(target.Name == "Min" ? "1" : "-1")}, {compare})";
    }

    private string Create(IObjectCreationOperation creation)
    {
        var constructor = creation.Constructor!;
        var type = constructor.ContainingType;
        if (type.IsServer())
        {
            Error(creation, $"The server makes '{type.Name}'. Take it as a parameter instead: 'public static View Page(Model model, {type.Name} name)'.");
            return "undefined";
        }

        if (constructor.Parameters.Length == 0 && type.IsValueType && type.DeclaringSyntaxReferences.Length == 0)
        {
            return translator.Default(type, creation.Syntax.GetLocation());
        }

        string code;
        if (Library.Find(constructor) is { } known)
        {
            code = Fill(known, Arguments(creation.Arguments).Values, constructor, creation);
        }
        else if (IsException(type))
        {
            var bases = string.Join(", ", Bases(type).Select(Js.String));
            code = constructor.Parameters.Length == 0 ? $"net.error({Js.String(type.Name)}{(bases == "" ? "" : $", undefined, [{bases}]")})"
                : constructor.Parameters.Length == 1 && constructor.Parameters[0].Type.SpecialType == SpecialType.System_String
                    ? $"net.error({Js.String(type.Name)}, {Expression(creation.Arguments[0].Value)}{(bases == "" ? "" : $", [{bases}]")})"
                    : Unsupported(creation);
        }
        else
        {
            var name = translator.Constructor(constructor, creation);
            var (prepare, values) = Arguments(creation.Arguments);
            code = Prepared(prepare, $"{name}({string.Join(", ", values)})");
        }

        return creation.Initializer is null ? code : Initialize(code, creation.Initializer);
    }

    /// <summary>What an exception can be caught as, besides itself and Exception.</summary>
    private static IEnumerable<string> Bases(ITypeSymbol exception)
    {
        for (var type = exception.BaseType; type is not null && type.ToDisplayString() is not ("System.Exception" or "System.SystemException"); type = type.BaseType)
        {
            yield return type.Name;
        }
    }

    private static bool IsException(ITypeSymbol? type)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (type.ToDisplayString() == "System.Exception")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What is in braces after new or with.</summary>
    private string Initialize(string value, IObjectOrCollectionInitializerOperation? initializer)
    {
        if (initializer is null || initializer.Initializers.Length == 0)
        {
            return value;
        }

        var name = Temporary();
        _receivers.Push(name);
        var code = string.Join(", ", initializer.Initializers.Select(i => i is IMemberInitializerOperation member
            ? $"({Initialize(Expression(member.InitializedMember), member.Initializer)})" : Expression(i)));
        _receivers.Pop();
        return $"({name} = {value}, {code}, {name})";
    }

    // ---- Text

    /// <summary>What a hole in markup shows: a view, a string, or nothing for null and true and false.</summary>
    private string Shown(IOperation operation)
    {
        switch (operation)
        {
            case IConversionOperation { OperatorMethod: null, IsTryCast: false } conversion when conversion.Type!.SpecialType == SpecialType.System_Object:
                return Shown(conversion.Operand);
            case IConditionalOperation { WhenFalse: not null } choice:
                return $"({Expression(choice.Condition)} ? {Shown(choice.WhenTrue)} : {Shown(choice.WhenFalse)})";
            case ICoalesceOperation coalesce when coalesce.Type!.SpecialType == SpecialType.System_Object:
                return $"({Shown(coalesce.Value)} ?? {Shown(coalesce.WhenNull)})";
            case ISwitchExpressionOperation choice:
                return Test(choice.Value, value => Arms(choice, value, Shown));
            case IInvocationOperation { TargetMethod: { Name: "Show" or "When", ContainingType.Name: "Markup" } } call:
                return Call(call);
        }

        if (operation.Type is not { } type || operation.ConstantValue is { HasValue: true, Value: null })
        {
            return "null";
        }

        // A signal can stand in a hole without .Value.
        if (type is INamedTypeSymbol { Name: "Signal" or "Memo" } signal && type.ContainingNamespace.ToDisplayString() == "Pageside.CSharp")
        {
            return ShownValue($"{Expression(operation)}.value", signal.TypeArguments[0], operation);
        }

        return ShownValue(Expression(operation), type, operation);
    }

    private string ShownValue(string value, ITypeSymbol type, IOperation operation) =>
        type.Kind() is Kind.String or Kind.View or Kind.Bool ? value : MaybeText(value, type, operation);

    /// <summary>The text of a value, or null when the value is.</summary>
    private string MaybeText(string value, ITypeSymbol type, IOperation operation, string? format = null, string culture = "")
    {
        var location = operation.Syntax.GetLocation();
        if (HasOwnText(type))
        {
            var text = type.GetMembers("ToString").OfType<IMethodSymbol>().First(m => m.Parameters.Length == 0);
            return Call(text, [value], operation);
        }

        return type.IsNullable() ? $"net.maybe({value}, x => {translator.Text("x", type, location, format, culture)})"
            : IsSimple(value) || type.Kind() != Kind.DateTimeOffset ? translator.Text(value, type, location, format, culture)
            : $"(x => {translator.Text("x", type, location, format, culture)})({value})";
    }

    private static bool HasOwnText(ITypeSymbol type) => type.TypeKind != TypeKind.Enum
        && type.GetMembers("ToString").OfType<IMethodSymbol>().Any(m => m.Parameters.Length == 0 && !m.IsImplicitlyDeclared && m.DeclaringSyntaxReferences.Length > 0);

    private string Text(string value, ITypeSymbol type, IOperation? format, IOperation? provider, IOperation use)
    {
        if (format is not null and not { ConstantValue.HasValue: true })
        {
            return Unsupported(use, "A format that isn't a constant");
        }

        var text = MaybeText(value, type, use, format?.ConstantValue.Value as string, Culture(provider));
        return type.IsNullable() ? $"({text} ?? \"\")" : text;
    }

    /// <summary>The last argument to what reads or writes text in a culture. It is empty for the current one.</summary>
    private string Culture(IOperation? provider)
    {
        while (provider is IConversionOperation conversion)
        {
            provider = conversion.Operand;
        }

        if (provider is IPropertyReferenceOperation { Property: { Name: "InvariantCulture", ContainingType.Name: "CultureInfo" } })
        {
            return ", net.invariant";
        }

        if (provider is not (null or IPropertyReferenceOperation { Property: { Name: "CurrentCulture", ContainingType.Name: "CultureInfo" } }
            or { ConstantValue: { HasValue: true, Value: null } }))
        {
            Error(provider, "The browser only has the current culture and CultureInfo.InvariantCulture.");
        }

        return "";
    }

    /// <summary>Text to put together with other text, where null is nothing.</summary>
    private string Part(IOperation operation, string? format = null)
    {
        while (operation is IConversionOperation { OperatorMethod: null } conversion && conversion.Type!.SpecialType == SpecialType.System_Object)
        {
            operation = conversion.Operand;
        }

        if (operation.ConstantValue is { HasValue: true, Value: var constant } && (constant is null or string))
        {
            return Js.String((string?)constant ?? "");
        }

        if (operation.Type is not { } type)
        {
            return "\"\"";
        }

        var value = Expression(operation);
        if (type.SpecialType != SpecialType.System_String)
        {
            var text = MaybeText(value, type, operation, format);
            return type.IsNullable() || type.IsReferenceType ? $"({text} ?? \"\")" : text;
        }

        return operation is IBinaryOperation or IInterpolatedStringOperation ? value : $"({value} ?? \"\")";
    }

    private string Interpolated(IInterpolatedStringOperation text)
    {
        var output = new StringBuilder("`");
        foreach (var part in text.Parts)
        {
            if (part is IInterpolatedStringTextOperation { Text.ConstantValue.Value: string literal })
            {
                output.Append(Js.String(literal) is var quoted ? quoted.Substring(1, quoted.Length - 2).Replace("\\\"", "\"").Replace("`", "\\`").Replace("${", "\\${") : "");
            }
            else if (part is IInterpolationOperation hole)
            {
                var value = Part(hole.Expression, hole.FormatString?.ConstantValue.Value as string);
                output.Append("${").Append(hole.Alignment is null ? Js.Bare(value) : $"net.align_({value}, {Expression(hole.Alignment)})").Append('}');
            }
            else
            {
                Unsupported(part);
            }
        }

        return output.Append('`').ToString();
    }

    // ---- Changes

    /// <summary>Something that can be given a value.</summary>
    /// <param name="Prepare">What to do first, so that nothing is worked out twice.</param>
    /// <param name="Read">Its value.</param>
    /// <param name="Write">Gives it a value.</param>
    private sealed record Target(string Prepare, string Read, Func<string, string> Write);

    private Target Place(IOperation target, bool once)
    {
        var prepare = new StringBuilder();
        switch (target)
        {
            case IDeclarationExpressionOperation declaration:
                return Place(declaration.Expression, once);
            case ILocalReferenceOperation or IParameterReferenceOperation:
                return Simple(Expression(target));
            case IDiscardOperation:
                return new("", "undefined", value => value);
            case IFieldReferenceOperation { Field.IsStatic: false, Instance: not null } field when !field.Field.ContainingType.IsTupleType:
                CheckStruct(field.Field.ContainingType, field.Instance);
                translator.Use(field.Field);
                return Simple($"{Keep(field.Instance)}.{field.Field.Name}");
            case IFieldReferenceOperation { Field.IsStatic: false, Instance: not null } field:
                Unsupported(field, "Changing a tuple");
                return Simple("undefined");
            case IFieldReferenceOperation field:
                return Simple(translator.Static(field.Field, target));
            case IPropertyReferenceOperation { Property.Name: "Value", Instance: not null } signal
                when signal.Property.ContainingType.Name is "Signal" or "Form" or "Field" && signal.Property.ContainingNamespace.ToDisplayString() == "Pageside.CSharp":
                return Simple($"{Keep(signal.Instance)}.value");
            case IPropertyReferenceOperation { Property.IsIndexer: true, Instance: not null } element:
                var list = Keep(element.Instance);
                if (element.Property.ContainingType.Kind() == Kind.Map)
                {
                    var key = Keep(element.Arguments[0].Value);
                    return new(prepare.ToString(), $"net.get({list}, {key})", value => $"net.setKey({list}, {key}, {value})");
                }

                return At(list, element.Arguments[0].Value);
            case IArrayElementReferenceOperation { Indices.Length: 1 } element:
                return At(Keep(element.ArrayReference), element.Indices[0]);
            case IImplicitIndexerReferenceOperation element:
                return At(Keep(element.Instance), element.Argument);
            case IPropertyReferenceOperation { Property: { IsStatic: false, ContainingType: var type } property, Instance: not null } data
                when type.Kind() == Kind.Object:
                CheckStruct(type, data.Instance);
                var instance = Keep(data.Instance);
                if (property.IsData())
                {
                    translator.Use(property);
                    return Simple($"{instance}.{property.Name}");
                }

                return new(prepare.ToString(), $"{translator.Function(property.GetMethod ?? property.SetMethod!)}({instance})",
                    value => $"{translator.Function(property.SetMethod!)}({instance}, {value})");
            case IPropertyReferenceOperation { Property.IsStatic: true } data:
                return Simple(translator.Static(data.Property, target));
            default:
                Unsupported(target);
                return Simple("undefined");
        }

        Target Simple(string code) => new(prepare.ToString(), code, value => $"{code} = {value}");

        Target At(string container, IOperation index)
        {
            if (!once && index.Type?.SpecialType == SpecialType.System_Int32)
            {
                var kept = Keep(index);
                return new(prepare.ToString(), $"net.at({container}, {kept})", value => $"net.setAt({container}, {kept}, {value})");
            }

            return new(prepare.ToString(), Element(container, index, null), value => Element(container, index, value));
        }

        string Keep(IOperation operation)
        {
            var code = Expression(operation);
            if (once || IsSimple(code) || operation.ConstantValue.HasValue)
            {
                return code;
            }

            var name = Temporary();
            prepare.Append($"{name} = {code}, ");
            return name;
        }
    }

    private void CheckStruct(ITypeSymbol type, IOperation instance)
    {
        // Structs aren't copied, so they mustn't change once they are made.
        var isNew = instance is IInstanceReferenceOperation reference
            && (reference.ReferenceKind == InstanceReferenceKind.ImplicitReceiver || method is null or { MethodKind: MethodKind.Constructor });
        if (type.IsValueType && !isNew)
        {
            Unsupported(instance, $"Changing the struct '{type.Name}'");
        }
    }

    private string Assign(IOperation target, Func<string, string> value, bool once)
    {
        var place = Place(target, once);
        return $"({place.Prepare}{place.Write(value(place.Read))})";
    }

    private string Compound(ICompoundAssignmentOperation assignment)
    {
        var (target, value) = (assignment.Target, assignment.Value);
        if (target.Type!.SpecialType == SpecialType.System_String)
        {
            return Assign(target, read => $"({read} ?? \"\") + {Part(value)}", once: false);
        }

        // The operation is done with the type of the value, and the result is made to fit the target.
        var isShift = assignment.OperatorKind is BinaryOperatorKind.LeftShift or BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift;
        var type = isShift || value.Type!.Kind() == Kind.TimeSpan || value.Type!.NotNull().Kind() == Kind.Enum ? target.Type! : value.Type!;
        return Assign(target, read =>
        {
            var left = Convert_(read, target.Type!, type, assignment);
            var right = Expression(value);
            var result = target.Type!.IsNullable() || value.Type!.IsNullable()
                ? $"net.lift({left}, {right}, (a, b) => {Operate(assignment.OperatorKind, "a", "b", type.NotNull(), assignment.IsChecked, assignment, assignment.OperatorMethod)})"
                : Operate(assignment.OperatorKind, left, right, type, assignment.IsChecked, assignment, assignment.OperatorMethod);
            return Convert_(result, type, target.Type!, assignment);
        }, once: false);
    }

    private string Step(IIncrementOrDecrementOperation step, bool wantsOld)
    {
        var type = step.Type!.NotNull();
        var one = type.Kind() switch { Kind.Long => "1n", Kind.Decimal => translator.Constant("net.decimal(\"1\")"), _ => "1" };
        var kind = step.Kind == OperationKind.Increment ? BinaryOperatorKind.Add : BinaryOperatorKind.Subtract;
        if (type.Kind() is not (Kind.Integer or Kind.Long or Kind.Double or Kind.Float or Kind.Decimal or Kind.Enum))
        {
            return Unsupported(step);
        }

        var place = Place(step.Target, once: false);
        var old = wantsOld ? Temporary() : place.Read;
        var next = type.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 || type.Kind() != Kind.Integer
            ? Operate(kind, old, one, type, step.IsChecked, step)
            : Wrap($"{old} {(kind == BinaryOperatorKind.Add ? "+" : "-")} 1", type);
        next = step.Type!.IsNullable() ? $"({old} == null ? null : {next})" : next;
        return wantsOld ? $"({place.Prepare}{old} = {place.Read}, {place.Write(next)}, {old})" : $"({place.Prepare}{place.Write(next)})";
    }

    private string Deconstruct(IOperation target, string value, ITypeSymbol? type)
    {
        target = target is IDeclarationExpressionOperation declaration ? declaration.Expression : target;
        if (target is not ITupleOperation tuple)
        {
            return Unsupported(target);
        }

        if (type is not null && type.Kind() == Kind.Object)
        {
            // A record gives its parts through Deconstruct, in the order of its constructor.
            var parts = type.GetMembers("Deconstruct").OfType<IMethodSymbol>().FirstOrDefault(m => m.IsImplicitlyDeclared && m.Parameters.Length == tuple.Elements.Length);
            if (parts is null)
            {
                return Unsupported(target);
            }

            var name = Temporary();
            var names = parts.Parameters.Select(p => type.GetMembers(p.Name).First()).ToList();
            names.ForEach(translator.Use);
            return $"({name} = {value}, {Deconstruct(target, $"[{string.Join(", ", names.Select(n => $"{name}.{n.Name}"))}]", null)})";
        }

        var places = tuple.Elements.Select(e => e switch
        {
            IDiscardOperation => "",
            ITupleOperation or IDeclarationExpressionOperation { Expression: ITupleOperation } => Unsupported(e),
            _ => Place(e, once: true).Read,
        }).ToList();
        if (places.Any(p => p.StartsWith("net.") || p.EndsWith(")")))
        {
            return Unsupported(target);
        }

        return $"([{string.Join(", ", places)}] = {value})";
    }

    // ---- Conditions

    private string Access(IConditionalAccessOperation access)
    {
        var value = Expression(access.Operation);
        var name = value;
        if (!IsSimple(value))
        {
            name = Temporary();
            value = $"({name} = {value})";
        }

        _instances.Push(name);
        var code = Effect(access.WhenNotNull);
        _instances.Pop();
        return $"({value} == null ? null : {code})";
    }

    /// <summary>Works out a value once, and then something about it.</summary>
    private string Test(IOperation value, Func<string, string> test)
    {
        var code = Expression(value);
        if (IsSimple(code))
        {
            return $"({test(code)})";
        }

        var name = Temporary();
        return $"({name} = {code}, {test(name)})";
    }

    private string Arms(ISwitchExpressionOperation choice, string value, Func<IOperation, string>? result = null)
    {
        var output = new StringBuilder();
        foreach (var arm in choice.Arms.Where(a => !a.IsImplicit))
        {
            var test = Pattern(arm.Pattern, value) + (arm.Guard is null ? "" : $" && {Expression(arm.Guard)}");
            output.Append($"{test} ? {(result ?? Expression)(arm.Value)} : ");
        }

        return output.Append("net.noMatch()").ToString();
    }

    /// <summary>A test of something that has a name.</summary>
    private string Pattern(IPatternOperation pattern, string value)
    {
        var type = pattern.InputType;
        var location = pattern.Syntax.GetLocation();
        switch (pattern)
        {
            case IDiscardPatternOperation:
                return "true";
            case IConstantPatternOperation { Value.ConstantValue: { HasValue: true, Value: null } }:
                return $"{value} == null";
            case IConstantPatternOperation constant:
                var expected = constant.Value is IConversionOperation { Operand: { } operand, ConstantValue.HasValue: false } ? operand : constant.Value;
                return translator.Same(value, Expression(expected), type.NotNull(), location);
            case IRelationalPatternOperation relation:
                var test = Relation(relation.OperatorKind, value, Expression(relation.Value), type.NotNull(), pattern);
                return type.IsNullable() ? $"({value} != null && {test})" : test;
            case INegatedPatternOperation negated:
                return $"!({Pattern(negated.Pattern, value)})";
            case IBinaryPatternOperation both:
                return $"({Pattern(both.LeftPattern, value)} {(both.OperatorKind == BinaryOperatorKind.And ? "&&" : "||")} {Pattern(both.RightPattern, value)})";
            case ITypePatternOperation same when IsSameType(type, same.MatchedType):
                return $"{value} != null";
            case IDeclarationPatternOperation declaration when declaration.MatchesNull || IsSameType(type, declaration.MatchedType!):
                var assign = declaration.DeclaredSymbol is { } symbol ? $"({Before(symbol)} = {value}, true)" : "true";
                return declaration.MatchesNull ? assign : $"({value} != null && {assign})";
            case IRecursivePatternOperation recursive when IsSameType(type, recursive.MatchedType):
                return Recursive(recursive, value);
            case IListPatternOperation list when type.Kind() is Kind.List or Kind.String && list.DeclaredSymbol is null:
                return ListPattern(list, value);
            default:
                return Unsupported(pattern, $"The pattern '{pattern.Syntax}'");
        }
    }

    private static bool IsSameType(ITypeSymbol type, ITypeSymbol matched) =>
        SymbolEqualityComparer.Default.Equals(type.NotNull(), matched);

    private string Recursive(IRecursivePatternOperation pattern, string value)
    {
        var tests = new List<string> { $"{value} != null" };
        for (var i = 0; i < pattern.DeconstructionSubpatterns.Length; i++)
        {
            var part = pattern.InputType.Kind() is Kind.Tuple or Kind.Pair ? $"{value}[{i}]"
                : pattern.DeconstructSymbol is IMethodSymbol { IsImplicitlyDeclared: true } parts && pattern.InputType.GetMembers(parts.Parameters[i].Name).FirstOrDefault() is { } member
                    ? $"{value}.{Used(member)}"
                    : Unsupported(pattern);
            tests.Add(Nested(part, pattern.DeconstructionSubpatterns[i]));
        }

        foreach (var property in pattern.PropertySubpatterns)
        {
            _instances.Push(value);
            var part = Expression(property.Member);
            _instances.Pop();
            tests.Add(Nested(part, property.Pattern));
        }

        if (pattern.DeclaredSymbol is { } symbol)
        {
            tests.Add($"({Before(symbol)} = {value}, true)");
        }

        return $"({string.Join(" && ", tests)})";

        string Used(ISymbol member)
        {
            translator.Use(member);
            return member.Name;
        }
    }

    private string Nested(string value, IPatternOperation pattern)
    {
        var name = Temporary();
        return $"({name} = {value}, {Pattern(pattern, name)})";
    }

    private string ListPattern(IListPatternOperation pattern, string value)
    {
        var slice = pattern.Patterns.ToList().FindIndex(p => p is ISlicePatternOperation);
        if (slice >= 0 && ((ISlicePatternOperation)pattern.Patterns[slice]).Pattern is not null)
        {
            return Unsupported(pattern, $"The pattern '{pattern.Syntax}'");
        }

        var count = pattern.Patterns.Length;
        var tests = new List<string> { $"{value} != null", slice < 0 ? $"net.count({value}) === {count}" : $"net.count({value}) >= {count - 1}" };
        for (var i = 0; i < count; i++)
        {
            if (i != slice)
            {
                tests.Add(Nested(slice >= 0 && i > slice ? $"net.at({value}, {count - i}, true)" : $"net.at({value}, {i})", pattern.Patterns[i]));
            }
        }

        return $"({string.Join(" && ", tests)})";
    }

    // ---- Operators

    private string Binary(IBinaryOperation binary)
    {
        var (left, right, kind) = (binary.LeftOperand, binary.RightOperand, binary.OperatorKind);
        if (kind is BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr)
        {
            return $"({Expression(left)} {(kind == BinaryOperatorKind.ConditionalAnd ? "&&" : "||")} {Expression(right)})";
        }

        if (kind == BinaryOperatorKind.Add && binary.Type!.SpecialType == SpecialType.System_String)
        {
            return $"({Part(left)} + {Part(right)})";
        }

        if (kind is BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals)
        {
            return Equality(binary);
        }

        var (a, b) = (Expression(left), Expression(right));
        var type = left.Type!.NotNull();
        var isTest = kind is BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual
            or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual;
        if (left.Type!.IsNullable() || right.Type!.IsNullable())
        {
            var code = isTest ? Relation(kind, "a", "b", type, binary) : Operate(kind, "a", "b", type, binary.IsChecked, binary, binary.OperatorMethod);
            return type.Kind() == Kind.Bool ? Unsupported(binary) : $"net.{(isTest ? "liftTest" : "lift")}({a}, {b}, (a, b) => {code})";
        }

        return isTest ? Relation(kind, a, b, type, binary) : Operate(kind, a, b, type, binary.IsChecked, binary, binary.OperatorMethod);
    }

    private string Equality(IBinaryOperation binary)
    {
        var (left, right) = (binary.LeftOperand, binary.RightOperand);
        var isEqual = binary.OperatorKind == BinaryOperatorKind.Equals;
        if (IsNull(left) || IsNull(right))
        {
            return $"({Expression(IsNull(left) ? right : left)} {(isEqual ? "==" : "!=")} null)";
        }

        var (a, b, type) = (Expression(left), Expression(right), left.Type!);
        if (binary.OperatorMethod is { IsImplicitlyDeclared: false, DeclaringSyntaxReferences.Length: > 0 } own)
        {
            return $"{translator.Function(own)}({a}, {b})";
        }

        // An interface has no == of its own, so C# compares two of them as objects.
        if (type.SpecialType == SpecialType.System_Object && left is IConversionOperation { IsImplicit: true, Operand.Type: { TypeKind: TypeKind.Interface } known })
        {
            type = known;
        }

        // Classes are compared by what they are, and not by what is in them.
        var same = type.Kind() is Kind.Object && !type.IsRecord ? $"({a} === {b})" : type.Kind() == Kind.Other && type.TypeKind == TypeKind.Delegate ? Unsupported(binary)
            : type.Kind() == Kind.DateTimeOffset ? Unsupported(binary) : translator.Same(a, b, type, binary.Syntax.GetLocation());
        return isEqual ? same : same.StartsWith("(") && same.Contains(" === ") && same.IndexOf(" === ") == same.LastIndexOf(" === ") ? same.Replace(" === ", " !== ") : $"!{same}";

        static bool IsNull(IOperation operation) => operation is { ConstantValue: { HasValue: true, Value: null } }
            || (operation is IConversionOperation { Operand: var operand } && IsNull(operand));
    }

    private string Relation(BinaryOperatorKind kind, string a, string b, ITypeSymbol type, IOperation use)
    {
        var sign = kind switch
        {
            BinaryOperatorKind.LessThan => "<",
            BinaryOperatorKind.LessThanOrEqual => "<=",
            BinaryOperatorKind.GreaterThan => ">",
            _ => ">=",
        };
        return type.Kind() switch
        {
            Kind.Decimal => $"(net.decimalCompare({a}, {b}) {sign} 0)",
            Kind.Integer or Kind.Long or Kind.Double or Kind.Float or Kind.Char or Kind.Enum
                or Kind.DateOnly or Kind.DateTime or Kind.TimeOnly or Kind.TimeSpan => $"({a} {sign} {b})",
            _ => Unsupported(use),
        };
    }

    private string Operate(
        BinaryOperatorKind kind, string a, string b, ITypeSymbol type, bool isChecked, IOperation use, IMethodSymbol? own = null)
    {
        if (own is { DeclaringSyntaxReferences.Length: > 0 })
        {
            return $"{translator.Function(own)}({a}, {b})";
        }

        var isPlus = kind is BinaryOperatorKind.Add or BinaryOperatorKind.Subtract;
        var sign = kind switch
        {
            BinaryOperatorKind.Add => "+",
            BinaryOperatorKind.Subtract => "-",
            BinaryOperatorKind.Multiply => "*",
            BinaryOperatorKind.And => "&",
            BinaryOperatorKind.Or => "|",
            BinaryOperatorKind.ExclusiveOr => "^",
            BinaryOperatorKind.LeftShift => "<<",
            BinaryOperatorKind.RightShift => ">>",
            BinaryOperatorKind.UnsignedRightShift => ">>>",
            _ => "",
        };
        var isDivision = kind is BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder;
        switch (type.Kind())
        {
            case Kind.Bool when sign is "&" or "|" or "^":
                return $"!!({a} {sign} {b})";
            case Kind.Integer or Kind.Long when isDivision:
                return kind == BinaryOperatorKind.Divide ? $"net.divide({a}, {b})" : $"net.remainder({a}, {b})";
            case Kind.Integer or Kind.Long when isChecked && sign is "+" or "-" or "*":
                var (low, high) = Limits(type);
                return $"net.limit({a} {sign} {b}, {low}, {high})";
            case Kind.Integer when sign == "*":
                return type.SpecialType == SpecialType.System_Int32 ? $"Math.imul({a}, {b})" : $"(Math.imul({a}, {b}) >>> 0)";
            case Kind.Integer when sign == ">>" && type.SpecialType == SpecialType.System_UInt32:
                return $"({a} >>> {b})";
            case Kind.Integer or Kind.Enum when sign != "":
                return Wrap($"{a} {sign} {b}", type.Kind() == Kind.Enum ? ((INamedTypeSymbol)type.NotNull()).EnumUnderlyingType! : type);
            case Kind.Long when sign is "<<" or ">>":
                return Wrap($"{a} {sign} BigInt({b} & 63)", type);
            case Kind.Long when sign is not ("" or ">>>"):
                return Wrap($"{a} {sign} {b}", type);
            case Kind.Double or Kind.Float when isDivision || sign is "+" or "-" or "*":
                var code = $"({a} {(kind == BinaryOperatorKind.Divide ? "/" : kind == BinaryOperatorKind.Remainder ? "%" : sign)} {b})";
                return type.Kind() == Kind.Float ? $"Math.fround{code}" : code;
            case Kind.Decimal:
                return $"net.decimal{(kind == BinaryOperatorKind.Remainder ? "Remainder" : kind.ToString())}({a}, {b})";
            case Kind.DateTime or Kind.TimeSpan or Kind.TimeOnly when isPlus:
                return $"({a} {sign} {b})";
            default:
                return Unsupported(use);
        }
    }

    public static (string Low, string High) Limits(ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_SByte => ("-128", "127"),
        SpecialType.System_Byte => ("0", "255"),
        SpecialType.System_Int16 => ("-32768", "32767"),
        SpecialType.System_UInt16 => ("0", "65535"),
        SpecialType.System_UInt32 => ("0", "4294967295"),
        SpecialType.System_Int64 => ("-9223372036854775808n", "9223372036854775807n"),
        SpecialType.System_UInt64 => ("0n", "18446744073709551615n"),
        _ => ("-2147483648", "2147483647"),
    };

    /// <summary>Makes a whole number fit its type, as .NET does when it is too large.</summary>
    private static string Wrap(string code, ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_SByte => $"(({code}) << 24 >> 24)",
        SpecialType.System_Byte => $"(({code}) & 255)",
        SpecialType.System_Int16 => $"(({code}) << 16 >> 16)",
        SpecialType.System_UInt16 => $"(({code}) & 65535)",
        SpecialType.System_UInt32 => $"(({code}) >>> 0)",
        SpecialType.System_Int64 => $"BigInt.asIntN(64, {code})",
        SpecialType.System_UInt64 => $"BigInt.asUintN(64, {code})",
        _ => $"({code} | 0)",
    };

    private string Unary(IUnaryOperation unary)
    {
        var type = unary.Type!.NotNull();
        var value = Expression(unary.Operand);
        if (unary.OperatorMethod is { DeclaringSyntaxReferences.Length: > 0 } own)
        {
            return $"{translator.Function(own)}({value})";
        }

        if (unary.Operand.Type!.IsNullable())
        {
            return $"net.maybe({value}, x => {Apply("x")})";
        }

        return Apply(value);

        string Apply(string x) => (unary.OperatorKind, type.Kind()) switch
        {
            (UnaryOperatorKind.Not, Kind.Bool) => $"!{x}",
            (UnaryOperatorKind.Plus, _) => x,
            (UnaryOperatorKind.Minus, Kind.Integer) when unary.IsChecked => $"net.limit(-{x} + 0, -2147483648, 2147483647)",
            (UnaryOperatorKind.Minus, Kind.Integer or Kind.Long) => Wrap($"-{x}", type),
            (UnaryOperatorKind.Minus, Kind.Double or Kind.Float or Kind.TimeSpan) => $"(-{x})",
            (UnaryOperatorKind.Minus, Kind.Decimal) => $"net.decimalNegate({x})",
            (UnaryOperatorKind.BitwiseNegation, Kind.Integer or Kind.Long) => Wrap($"~{x}", type),
            (UnaryOperatorKind.BitwiseNegation, Kind.Enum) => $"(~{x})",
            _ => Unsupported(unary),
        };
    }

    // ---- Conversions

    private string Conversion(IConversionOperation conversion)
    {
        var (operand, to) = (conversion.Operand, conversion.Type!);
        if (operand.Type is not { } from || operand is IThrowOperation or ICollectionExpressionOperation or IAnonymousFunctionOperation)
        {
            return Expression(operand);
        }

        if (conversion.OperatorMethod is { } own && from.Kind() != Kind.Decimal && to.Kind() != Kind.Decimal)
        {
            // A string or an array as a span is used as it is.
            return own.DeclaringSyntaxReferences.Length > 0 ? $"{translator.Function(own)}({Expression(operand)})"
                : to.Kind() == Kind.List ? Items(operand)
                : Unsupported(conversion);
        }

        if (to.Kind() == Kind.List && from.SpecialType == SpecialType.System_String)
        {
            return Items(operand);
        }

        return Convert_(Expression(operand), from, to, conversion);
    }

    private string Convert_(string value, ITypeSymbol from, ITypeSymbol to, IOperation use)
    {
        if (SymbolEqualityComparer.Default.Equals(from, to))
        {
            return value;
        }

        if (from.IsNullable())
        {
            return to.IsNullable()
                ? NeedsWork() ? $"net.maybe({value}, x => {Convert_("x", from.NotNull(), to.NotNull(), use)})" : value
                : Convert_($"net.notNull({value})", from.NotNull(), to, use);
        }

        if (to.IsNullable())
        {
            return Convert_(value, from, to.NotNull(), use);
        }

        var (a, b) = (from.Kind(), to.Kind());
        if (a == Kind.Enum && IsNumber(b))
        {
            return Convert_(value, ((INamedTypeSymbol)from).EnumUnderlyingType!, to, use);
        }

        if (b == Kind.Enum && IsNumber(a))
        {
            return Convert_(value, from, ((INamedTypeSymbol)to).EnumUnderlyingType!, use);
        }

        if (a == Kind.Enum && b == Kind.Enum)
        {
            return value;
        }

        if (IsNumber(a) && IsNumber(b))
        {
            return Number(value, from, a, to, b);
        }

        if (a == Kind.Tuple && b == Kind.Tuple)
        {
            var parts = ((INamedTypeSymbol)from).TypeArguments.Zip(((INamedTypeSymbol)to).TypeArguments, (f, t) => (f, t))
                .Select((p, i) => (From: $"x[{i}]", To: Convert_($"x[{i}]", p.f, p.t, use))).ToList();
            return parts.All(p => p.From == p.To) ? value : $"(x => [{string.Join(", ", parts.Select(p => p.To))}])({value})";
        }

        // From a class to one that it inherits, or to an interface that it has. A list is a list, whatever its type is.
        var isUp = from.IsReferenceType && to.IsReferenceType && (to.SpecialType == SpecialType.System_Object
            || from.AllInterfaces.Contains(to, SymbolEqualityComparer.Default) || from.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, to.OriginalDefinition)) || Inherits(from, to)
            || SymbolEqualityComparer.Default.Equals(from.OriginalDefinition, to.OriginalDefinition));
        if (isUp || (a == Kind.List && b == Kind.List && use is IConversionOperation { IsImplicit: true }))
        {
            return value;
        }

        if (to.SpecialType == SpecialType.System_Object)
        {
            Error(use, $"The browser can't use a '{from.ToDisplayString()}' as an object. Make it a string first.");
            return "undefined";
        }

        return Unsupported(use, $"The conversion from '{from.ToDisplayString()}' to '{to.ToDisplayString()}'");

        bool NeedsWork() => Convert_("x", from.NotNull(), to.NotNull(), use) != "x";
        static bool IsNumber(Kind kind) => kind is Kind.Integer or Kind.Long or Kind.Double or Kind.Float or Kind.Decimal or Kind.Char;
    }

    private static bool Inherits(ITypeSymbol type, ITypeSymbol other)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, other))
            {
                return true;
            }
        }

        return false;
    }

    private static string Number(string value, ITypeSymbol from, Kind a, ITypeSymbol to, Kind b)
    {
        if (a == Kind.Char)
        {
            (value, a) = ($"{value}.charCodeAt(0)", Kind.Integer);
        }

        if (b == Kind.Char)
        {
            return $"String.fromCharCode({(a == Kind.Integer ? value : $"Number({value})")})";
        }

        switch (a, b)
        {
            case (Kind.Integer, Kind.Integer):
                var (low, high) = Limits(from);
                var (least, most) = Limits(to);
                return from.SpecialType != SpecialType.System_Char && double.Parse(low, CultureInfo.InvariantCulture) >= double.Parse(least, CultureInfo.InvariantCulture)
                    && double.Parse(high, CultureInfo.InvariantCulture) <= double.Parse(most, CultureInfo.InvariantCulture)
                    || from.SpecialType == SpecialType.System_Char && to.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 ? value : Wrap(value, to);
            case (Kind.Integer, Kind.Long):
                return to.SpecialType == SpecialType.System_UInt64 ? Wrap($"BigInt({value})", to) : $"BigInt({value})";
            case (Kind.Integer, Kind.Double) or (Kind.Float, Kind.Double) or (Kind.Double, Kind.Double) or (Kind.Float, Kind.Float):
                return value;
            case (Kind.Integer or Kind.Double, Kind.Float):
                return $"Math.fround({value})";
            case (Kind.Long, Kind.Integer):
                return Wrap($"Number(BigInt.asIntN(32, {value}))", to);
            case (Kind.Long, Kind.Long):
                return Wrap(value, to);
            case (Kind.Long, Kind.Double):
                return $"Number({value})";
            case (Kind.Long, Kind.Float):
                return $"Math.fround(Number({value}))";
            case (Kind.Integer or Kind.Long, Kind.Decimal):
                return $"net.decimal(String({value}))";
            case (Kind.Double or Kind.Float, Kind.Decimal):
                return $"net.decimalFromDouble({value})";
            case (Kind.Decimal, Kind.Double):
                return $"net.decimalToNumber({value})";
            case (Kind.Decimal, Kind.Float):
                return $"Math.fround(net.decimalToNumber({value}))";
            case (Kind.Decimal, Kind.Integer or Kind.Long):
                var (min, max) = Limits(to);
                var whole = b == Kind.Long ? $"net.limit(net.decimalToInteger({value}), {min}, {max})" : $"net.limit(Number(net.decimalToInteger({value})), {min}, {max})";
                return whole;
            case (_, Kind.Long):
                var (bottom, top) = Limits(to);
                return $"net.toLong({value}, {bottom}, {top})";
            default:
                var (first, last) = to.SpecialType == SpecialType.System_UInt32 ? Limits(to) : ("-2147483648", "2147483647");
                var number = $"net.toInteger({value}, {first}, {last})";
                return to.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 ? number : Wrap(number, to);
        }
    }
}
