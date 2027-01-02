using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Pageside.CSharp.Generator;

/// <summary>
/// Finds signals that are read where nothing runs again when they change. A component runs once, and so does what makes a row in a
/// list. Only what is in the markup, in Memo and in Effect runs again.
/// </summary>
/// <param name="compilation">The project.</param>
/// <param name="trees">The .csjsx files in it, as C#.</param>
/// <param name="report">Is told where a signal is read.</param>
internal sealed class LostSignals(Compilation compilation, IReadOnlyList<SyntaxTree> trees, Action<Location, string> report)
{
    private const string Advice = "Read it in the markup, or in Memo(() => ...) if it is used more than once.";

    private readonly HashSet<(SyntaxTree Tree, TextSpan Span)> _reported = [];
    private ILookup<string, InvocationExpressionSyntax>? _calls;

    /// <summary>Goes through a file.</summary>
    public void File(SyntaxTree tree)
    {
        var model = compilation.GetSemanticModel(tree);
        foreach (var syntax in tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Where(MayRead))
        {
            if (model.GetOperation(syntax) is not IMethodBodyOperation method)
            {
                continue;
            }

            if (model.GetDeclaredSymbol(syntax) is { } symbol && symbol.ReturnType.Kind() == Kind.View)
            {
                Once(method.BlockBody ?? method.ExpressionBody, symbol);
            }

            foreach (var operation in method.Descendants())
            {
                switch (operation)
                {
                    case ILocalFunctionOperation { Symbol: { } local, Body: { } body } when local.ReturnType.Kind() == Kind.View:
                        Once(body, local);
                        break;
                    case IInvocationOperation call when IsMarkup(call, "For") && Function(call.Arguments.Last().Value) is { } row:
                        Once(row.Body, null);
                        break;
                    case IInvocationOperation call when IsMarkup(call, "Component"):
                        Arguments(call);
                        break;
                }
            }
        }
    }

    /// <summary>Most methods have nothing to do with signals, so the slow part isn't needed for them.</summary>
    private static bool MayRead(SyntaxNode method) =>
        method.DescendantTokens().Any(t => t.ValueText is "Value" or "IsSending" or "Message" or "Rows" or "Index" && t.GetPreviousToken().ValueText is "." or "?.");

    // ---- What runs once

    /// <summary>Goes through what makes a view.</summary>
    /// <param name="body">What it does.</param>
    /// <param name="method">The method, or null if it makes a row in a list.</param>
    private void Once(IBlockOperation? body, IMethodSymbol? method)
    {
        if (body is null)
        {
            return;
        }

        var kept = new Dictionary<ILocalSymbol, IOperation>(SymbolEqualityComparer.Default);
        var lost = new List<IOperation>();
        Setup(body, null);
        Shown(body, false);
        if (lost.Count > 0 && (method is null || RunsOnce(method)))
        {
            foreach (var read in lost)
            {
                Report(read, $"What is shown doesn't change when '{read.Syntax}' does, since {(method is null ? "a row is only made once" : $"'{method.Name}' only runs once")}. {Advice}");
            }
        }

        // Finds the variables that keep what a signal was, and what is returned because of it.
        void Setup(IOperation operation, IOperation? chosenBy)
        {
            switch (operation)
            {
                case IAnonymousFunctionOperation or ILocalFunctionOperation:
                    return;
                case IVariableDeclaratorOperation { Symbol: var local } variable:
                    Keep(local, variable.GetVariableInitializer()?.Value, chosenBy);
                    return;
                case IAssignmentOperation { Target: ILocalReferenceOperation { Local: var local } } assignment:
                    Keep(local, assignment.Value, chosenBy);
                    return;
                case IReturnOperation { ReturnedValue: { } value }:
                    if ((Read(value, kept) ?? chosenBy) is { } read)
                    {
                        lost.Add(read);
                    }

                    return;
                case IConditionalOperation { Type: null } choice:
                    chosenBy = Read(choice.Condition, kept) ?? chosenBy;
                    break;
                case ISwitchOperation choice:
                    chosenBy = Read(choice.Value, kept) ?? chosenBy;
                    break;
                case IForEachLoopOperation loop:
                    chosenBy = Read(loop.Collection, kept, isGoneThrough: true) ?? chosenBy;
                    break;
            }

            foreach (var child in operation.ChildOperations)
            {
                Setup(child, chosenBy);
            }
        }

        void Keep(ILocalSymbol local, IOperation? value, IOperation? chosenBy)
        {
            if (!kept.ContainsKey(local) && !HasSignals(local.Type) && (value is null ? null : Read(value, kept) ?? chosenBy) is { } read)
            {
                kept[local] = read;
            }
        }

        // Finds where the variables are shown. What an event does with them is another matter.
        void Shown(IOperation operation, bool isShown)
        {
            switch (operation)
            {
                case ILocalReferenceOperation { Local: var local } when isShown && kept.TryGetValue(local, out var read):
                    lost.Add(read);
                    return;
                case IInvocationOperation call when IsMarkup(call, "On"):
                case ILocalFunctionOperation:
                    return;
                case IInvocationOperation call when IsMarkup(call, "Component") && Function(call.Arguments[0].Value)?.Body is { } component:
                    foreach (var argument in Calls(component).SelectMany(c => c.Arguments))
                    {
                        Shown(argument.Value, argument.Parameter is { } parameter && !IsFirstValue(parameter, []));
                    }

                    return;
                case IInvocationOperation or IObjectCreationOperation when HasSignals(operation.Type) && !IsMemo(operation):
                    return;
                case IAnonymousFunctionOperation function:
                    isShown = IsPartOfView(function, isShown);
                    break;
            }

            foreach (var child in operation.ChildOperations)
            {
                Shown(child, isShown);
            }
        }
    }

    /// <summary>Whether what a lambda reads is shown: in a hole, in Memo, in LINQ there, and when it gives a view itself.</summary>
    private static bool IsPartOfView(IAnonymousFunctionOperation function, bool isShown) =>
        function.Symbol.ReturnType.Kind() == Kind.View
        || CallWith(function) is { } call && (IsMarkup(call) || IsMemo(call) || isShown && IsDotNet(call.TargetMethod.ContainingType));

    /// <summary>
    /// Whether a method only runs when its view is made. That is so for a component. A method that is called in a hole runs each time
    /// the hole does, and then it can read signals.
    /// </summary>
    private bool RunsOnce(IMethodSymbol method)
    {
        if (method.IsClient())
        {
            return true;
        }

        _calls ??= trees.SelectMany(t => t.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>()).ToLookup(NameOf);
        var calls = _calls[method.Name]
            .Where(c => SymbolEqualityComparer.Default.Equals(compilation.GetSemanticModel(c.SyntaxTree).GetSymbolInfo(c).Symbol?.OriginalDefinition, method))
            .ToList();
        return calls.Count == 0 || calls.Any(c =>
            c.Parent is LambdaExpressionSyntax { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax around } } && NameOf(around) == "Component");

        static string NameOf(InvocationExpressionSyntax call) => call.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            SimpleNameSyntax name => name.Identifier.Text,
            _ => "",
        };
    }

    // ---- What a component is given

    /// <summary>Finds signals that are read to give a component their value, which then is the same for as long as it is there.</summary>
    private void Arguments(IInvocationOperation component)
    {
        if (Function(component.Arguments[0].Value)?.Body is not { } body)
        {
            return;
        }

        foreach (var call in Calls(body))
        {
            foreach (var argument in call.Arguments)
            {
                if (argument.Parameter is { } parameter && Read(argument.Value, null) is { } read && !IsFirstValue(parameter, []) && !IsMadeAgain(component, read))
                {
                    Report(read, $"'{call.TargetMethod.Name}' doesn't change when '{read.Syntax}' does, since it only runs once. Give it the signal, or a Memo, and read that in its markup.");
                }
            }
        }
    }

    /// <summary>Whether a component only uses a parameter for what something begins with, as in <c>Signal(name)</c>.</summary>
    private bool IsFirstValue(IParameterSymbol parameter, HashSet<ISymbol> seen)
    {
        parameter = parameter.OriginalDefinition;
        if (!seen.Add(parameter) || parameter.ContainingSymbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is not { } syntax
            || !compilation.ContainsSyntaxTree(syntax.SyntaxTree) || compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax) is not { } method)
        {
            // What can't be seen is left alone.
            return true;
        }

        return IsFirst(method);

        bool IsFirst(IOperation operation) => operation switch
        {
            IParameterReferenceOperation reference => !SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter),
            INameOfOperation => true,
            IInvocationOperation or IObjectCreationOperation when HasSignals(operation.Type) && !IsMemo(operation) => true,
            IInvocationOperation call when IsMarkup(call, "Component") && Function(call.Arguments[0].Value)?.Body is { } body =>
                Calls(body).SelectMany(c => c.Arguments).All(a => IsFirst(a.Value) || a.Parameter is { } next && IsFirstValue(next, seen)),
            _ => operation.ChildOperations.All(IsFirst),
        };
    }

    /// <summary>Whether the hole that a component is in reads the same signal itself, as a switch does. Then all of it is made again.</summary>
    private static bool IsMadeAgain(IInvocationOperation component, IOperation read)
    {
        for (var around = component.Parent; around is not null; around = around.Parent)
        {
            if (around is IAnonymousFunctionOperation function)
            {
                return CallWith(function) is { } call && (IsMarkup(call, "Create") || IsMarkup(call, "When"))
                    && Reads(function.Body, null, false).Any(r => SyntaxFactory.AreEquivalent(r.Syntax, read.Syntax));
            }
        }

        return false;
    }

    // ---- What reads a signal

    private static IOperation? Read(IOperation operation, IReadOnlyDictionary<ILocalSymbol, IOperation>? kept, bool isGoneThrough = false) =>
        Reads(operation, kept, isGoneThrough).FirstOrDefault();

    /// <summary>The signals that are read when an expression runs, and not later.</summary>
    /// <param name="operation">The expression.</param>
    /// <param name="kept">The variables that have what a signal was, and where it was read.</param>
    /// <param name="isGoneThrough">Whether something goes through a sequence from LINQ. Until then, its lambdas don't run.</param>
    private static IEnumerable<IOperation> Reads(IOperation operation, IReadOnlyDictionary<ILocalSymbol, IOperation>? kept, bool isGoneThrough)
    {
        switch (operation)
        {
            case IPropertyReferenceOperation { Property: var property } when IsSignal(property):
                return [operation];
            case ILocalReferenceOperation { Local: var local } when kept is not null && kept.TryGetValue(local, out var read):
                return [read];
            case INameOfOperation or ILocalFunctionOperation:
                return [];
            case ISimpleAssignmentOperation assignment:
                return Reads(assignment.Value, kept, isGoneThrough);
            case IAnonymousFunctionOperation function when !isGoneThrough || CallWith(function) is not { } user || !IsDotNet(user.TargetMethod.ContainingType):
                return [];
            case IInvocationOperation or IObjectCreationOperation when HasSignals(operation.Type):
                // It has state of its own, and only begins with this.
                return [];
            case IInvocationOperation { TargetMethod.ContainingType: var type } when IsDotNet(type):
                isGoneThrough |= operation.Type is not INamedTypeSymbol { OriginalDefinition: { Name: "IEnumerable" or "IOrderedEnumerable" } };
                break;
            case IObjectCreationOperation { Type: { } type } when IsDotNet(type):
            case ICollectionExpressionOperation:
                isGoneThrough = true;
                break;
        }

        return operation.ChildOperations.SelectMany(o => Reads(o, kept, isGoneThrough));
    }

    private static bool IsSignal(IPropertySymbol property) =>
        property.Name is "Value" or "IsSending" or "Message" or "Rows" or "Index"
        && property.ContainingType is { Name: "Signal" or "Memo" or "Form" or "FormList" or "FormRow" or "Field" } type && IsPageside(type);

    /// <summary>Whether something has signals in it, so that it can change though it is made once.</summary>
    private static bool HasSignals(ITypeSymbol? type) => HasSignals(type, 0);

    private static bool HasSignals(ITypeSymbol? type, int depth) => type switch
    {
        IArrayTypeSymbol array => HasSignals(array.ElementType, depth),
        INamedTypeSymbol named => IsPageside(named)
            ? named.Name is not ("View" or "Attributes")
            : depth < 4 && (named.TypeArguments.Any(t => HasSignals(t, depth + 1))
                || named.DeclaringSyntaxReferences.Length > 0 && named.GetMembers().Any(m =>
                    HasSignals((m as IFieldSymbol)?.Type ?? (m as IPropertySymbol)?.Type, depth + 1))),
        _ => false,
    };

    private static bool IsPageside(ITypeSymbol type) => type.ContainingNamespace?.ToDisplayString() == "Pageside.CSharp";

    private static bool IsDotNet(ITypeSymbol type) =>
        type.ContainingNamespace?.ToDisplayString() is { } space && (space == "System" || space.StartsWith("System."));

    private static bool IsMarkup(IInvocationOperation call, string? name = null) =>
        call.TargetMethod is { ContainingType: { Name: "Markup" } type } method && (name is null || method.Name == name) && IsPageside(type);

    private static bool IsMemo(IOperation operation) =>
        operation is IInvocationOperation { TargetMethod: { Name: "Memo", ContainingType: { Name: "Reactive" } type } } && IsPageside(type);

    // ---- Lambdas

    private static IAnonymousFunctionOperation? Function(IOperation value)
    {
        while (value is IConversionOperation conversion)
        {
            value = conversion.Operand;
        }

        return (value as IDelegateCreationOperation)?.Target as IAnonymousFunctionOperation;
    }

    /// <summary>The call that a lambda is an argument to.</summary>
    private static IInvocationOperation? CallWith(IAnonymousFunctionOperation function)
    {
        var around = function.Parent;
        while (around is IDelegateCreationOperation or IConversionOperation or IArgumentOperation or IArrayInitializerOperation or IArrayCreationOperation)
        {
            around = around.Parent;
        }

        return around as IInvocationOperation;
    }

    /// <summary>The call in the lambda that a component tag is turned into.</summary>
    private static IEnumerable<IInvocationOperation> Calls(IBlockOperation component) =>
        component.Operations.OfType<IReturnOperation>().Select(r => r.ReturnedValue).OfType<IInvocationOperation>();

    private void Report(IOperation read, string message)
    {
        if (_reported.Add((read.Syntax.SyntaxTree, read.Syntax.Span)))
        {
            report(read.Syntax.GetLocation(), message);
        }
    }
}
