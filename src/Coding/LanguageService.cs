using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Classification;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Tags;
using Microsoft.CodeAnalysis.Text;

namespace Practice;

public record CodePosition(string Code, int Line, int Column, int? ProblemId = null);
public record CodeText(string Code, int? ProblemId = null);
public record CompletionEntry(string Label, string Insert, string Kind, string? Detail);
public record Completions(bool Incomplete, List<CompletionEntry> Items);
public record SignatureEntry(string Label, List<int[]> Parameters);
public record Signatures(List<SignatureEntry> Items, int ActiveSignature, int ActiveParameter);
public record RenameRequest(string Code, int Line, int Column, string? NewName, int? ProblemId = null);
public record RenameResult(string? Error, string? Name, List<int[]> Ranges);

/// <summary>
/// Editor help from Roslyn: completion, parameter hints and errors. It only analyzes the code and never
/// runs it, so it lives in the web service, not the runner.
/// </summary>
public static class LanguageService
{
    public const int MaxCode = 100_000;
    const int MaxItems = 200, MaxDescribed = 60;

    static readonly AdhocWorkspace Workspace = new(MefHostServices.DefaultHost);
    static readonly DocumentId DocumentId;

    static LanguageService()
    {
        var project = Workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Create(), "Practice", "Practice",
            LanguageNames.CSharp, compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
            metadataReferences: Judge.References));
        DocumentId = Workspace.AddDocument(project.Id, "Solution.cs", SourceText.From("")).Id;
        Workspace.AddDocument(project.Id, "ListNode.cs", SourceText.From(Lists.Source)); // as in Judge.CompilationFor
        Workspace.AddDocument(project.Id, "TreeNode.cs", SourceText.From(Trees.Source));
    }

    // The workspace never changes after setup, so each request gets its own immutable copy of the document.
    static (Document Document, int Position) Open(CodePosition p, Project? project)
    {
        var (document, start) = Open(p.Code, project);
        return (document, start + Offset(p.Code, p.Line, p.Column));
    }

    static (Document Document, int Start) Open(string code, Project? project)
    {
        var (source, start) = Judge.Wrap(code, project);
        return (SolutionFor(project, code).WithDocumentText(DocumentId, SourceText.From(source)).GetDocument(DocumentId)!, start);
    }

    /// <summary>The workspace, with a project's other files in it. When one of those files is itself the code, to color it
    /// in its read-only view, it isn't added a second time.</summary>
    static Solution SolutionFor(Project? project, string code)
    {
        var solution = Workspace.CurrentSolution;
        foreach (var file in project?.Files.Where(f => f.Code != code) ?? [])
            solution = solution.AddDocument(DocumentId.CreateNewId(DocumentId.ProjectId), file.Name, SourceText.From(file.Code));
        return solution;
    }

    static int Offset(string code, int line, int column)
    {
        int offset = 0;
        for (int l = 1; l < line && offset < code.Length; l++)
        {
            int next = code.IndexOf('\n', offset);
            if (next < 0) return code.Length;
            offset = next + 1;
        }
        return Math.Min(offset + column - 1, code.Length);
    }

    public static async Task<Completions> CompleteAsync(CodePosition p, CancellationToken token, Project? project = null)
    {
        var (document, position) = Open(p, project);
        var service = CompletionService.GetService(document);
        if (service is null) return new(false, []);
        var list = await service.GetCompletionsAsync(document, position, cancellationToken: token);

        // Only the word being typed counts; Monaco filters further as you type.
        var text = (await document.GetTextAsync(token)).ToString();
        int start = position;
        while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '_')) start--;
        var prefix = text[start..position];

        // After a dot, ask the compiler which members the type really has. Roslyn's own tags can't be trusted for this:
        // string.ToLower also exists as a span extension, and the merged item is sometimes marked as an extension.
        var members = await MembersBeforeDotAsync(document, start, token);
        bool IsOwn(CompletionItem i) => members?.Contains(i.DisplayText) ?? !i.Tags.Contains(WellKnownTags.ExtensionMethod);

        var matches = list.ItemsList
            .Where(i => Useful(i, IsOwn(i), p.Code, project))
            .Where(i => prefix.Length == 0 || i.FilterText.Contains(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => i.FilterText.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            // The type's own plain members first (TryGetValue), then generic and LINQ methods (TryGetAlternateLookup<>, Where<>).
            .ThenBy(i => IsOwn(i) && i.DisplayTextSuffix.Length == 0 ? 0 : 1)
            .ThenBy(i => i.SortText, StringComparer.OrdinalIgnoreCase)
            // One entry per name: List's own Count, not also LINQ's Count; one Max, not LINQ's two.
            .DistinctBy(i => i.DisplayText)
            .ToList();
        var shown = matches.Take(MaxItems).ToList();

        // Descriptions ("bool Dictionary<string, int>.ContainsKey(string key)") take time, so only for short lists.
        var items = new List<CompletionEntry>();
        foreach (var item in shown)
        {
            string? detail = null;
            if (shown.Count <= MaxDescribed)
                detail = (await service.GetDescriptionAsync(document, item, token))?.Text;
            items.Add(new(item.DisplayTextPrefix + item.DisplayText + item.DisplayTextSuffix, item.DisplayText, KindOf(item), detail));
        }
        return new(matches.Count > shown.Count, items);
    }

    // Roslyn offers everything in .NET. For interview problems a short list is easier to read, so only these
    // types, LINQ methods and keywords are shown, plus everything declared in your own code.
    static readonly HashSet<string> CommonTypes =
    [
        "Array", "ArgumentException", "Char", "Comparer", "Console", "Convert", "Dictionary", "Enumerable", "Exception",
        "Func", "HashSet", "ICollection", "IComparer", "IDictionary", "IEnumerable", "IList", "Int32", "Int64",
        "InvalidOperationException", "KeyValuePair", "LinkedList", "LinkedListNode", "List", "Math", "PriorityQueue",
        "NotImplementedException", "Queue", "Random", "SortedDictionary", "SortedList", "SortedSet", "Span", "Stack", "String", "StringBuilder", "Tuple"
    ];
    static readonly HashSet<string> CommonLinq =
    [
        "All", "Any", "Average", "Concat", "Contains", "Count", "Distinct", "ElementAt", "First", "FirstOrDefault",
        "GroupBy", "Last", "LastOrDefault", "Max", "MaxBy", "Min", "MinBy", "OrderBy", "OrderByDescending", "Reverse",
        "Select", "SequenceEqual", "Skip", "Sum", "Take", "ThenBy", "ToArray", "ToDictionary", "ToHashSet", "ToList",
        "Where", "Zip",
        // not LINQ, but the same kind of extension: dictionary.GetValueOrDefault(key)
        "GetValueOrDefault"
    ];
    static readonly HashSet<string> Plumbing =
    [
        "Equals", "GetHashCode", "GetType", "ReferenceEquals", "MemberwiseClone", "GetEnumerator", "EnsureCapacity",
        "TrimExcess", "Capacity", "Comparer", "GetAlternateLookup", "TryGetAlternateLookup", "GetTypeCode", "Clone",
        "Deconstruct", "OnDeserialization", "GetObjectData", "IsNormalized", "Normalize", "ReplaceLineEndings", "TryCopyTo", "CopyTo",
        "AsReadOnly", "EnumerateRunes", "Intern", "IsInterned", "Create", "this",
        // arrays
        "GetLongLength", "GetLowerBound", "GetUpperBound", "GetValue", "SetValue", "Initialize", "IsFixedSize",
        "IsReadOnly", "IsSynchronized", "LongLength", "Rank", "SyncRoot",
        // Math beyond what these problems need
        "Acos", "Acosh", "Asin", "Asinh", "Atan", "Atan2", "Atanh", "BigMul", "BitDecrement", "BitIncrement", "Cbrt",
        "CopySign", "Cos", "Cosh", "E", "Exp", "FusedMultiplyAdd", "IEEERemainder", "ILogB", "MaxMagnitude",
        "MinMagnitude", "ReciprocalEstimate", "ReciprocalSqrtEstimate", "ScaleB", "Sin", "SinCos", "Sinh", "Tan",
        "Tanh", "Tau"
    ];
    static readonly HashSet<string> RareKeywords =
    [
        "abstract", "checked", "unchecked", "fixed", "unsafe", "volatile", "extern", "implicit", "explicit", "operator",
        "event", "sealed", "virtual", "override", "goto", "lock", "stackalloc", "__arglist", "__makeref", "__reftype",
        "__refvalue", "delegate", "internal", "protected", "namespace", "interface", "enum", "struct", "record", "using"
    ];

    /// <summary>The member names of the type before the dot, including inherited ones; null when not after a dot.</summary>
    static async Task<HashSet<string>?> MembersBeforeDotAsync(Document document, int wordStart, CancellationToken token)
    {
        var root = await document.GetSyntaxRootAsync(token);
        var model = await document.GetSemanticModelAsync(token);
        if (root is null || model is null || wordStart == 0) return null;
        var dot = root.FindToken(wordStart - 1);
        if (!dot.IsKind(SyntaxKind.DotToken) || dot.Parent is not MemberAccessExpressionSyntax access) return null;

        // After a type name (Math.) only static members count; after a variable (s.) only instance ones,
        // so s.Join is LINQ's Join, not the static string.Join.
        var receiver = model.GetSymbolInfo(access.Expression, token).Symbol;
        bool isTypeName = receiver is ITypeSymbol;
        var type = receiver as ITypeSymbol ?? model.GetTypeInfo(access.Expression, token).Type;
        if (type is null) return null;
        var names = new HashSet<string>();
        foreach (var t in type.AllInterfaces.Prepend(type).Concat(BaseTypes(type)))
            foreach (var m in t.GetMembers().Where(m => m.IsStatic == isTypeName)) names.Add(m.Name);
        return names;

        static IEnumerable<ITypeSymbol> BaseTypes(ITypeSymbol t) { for (var b = t.BaseType; b is not null; b = b.BaseType) yield return b; }
    }

    static bool Useful(CompletionItem item, bool own, string code, Project? project)
    {
        var name = item.DisplayText;
        var tags = item.Tags;
        if (tags.Contains(WellKnownTags.Snippet) || tags.Contains(WellKnownTags.Namespace)) return false; // snippets don't expand here
        if (!own && tags.Contains(WellKnownTags.ExtensionMethod)) return CommonLinq.Contains(name);
        if (tags.Contains(WellKnownTags.Keyword)) return !RareKeywords.Contains(name);
        bool isType = tags.Any(t => t is WellKnownTags.Class or WellKnownTags.Structure or WellKnownTags.Interface or
            WellKnownTags.Enum or WellKnownTags.Delegate);
        // A type you declared yourself appears in your code; other types only if they're common.
        // In a project, the types its files use are offered too, such as Order and DateTime.
        if (isType) return CommonTypes.Contains(name) || code.Contains(name, StringComparison.Ordinal)
            || project?.Files.Any(f => f.Code.Contains(name, StringComparison.Ordinal)) == true;
        return !Plumbing.Contains(name);
    }

    static string KindOf(CompletionItem item) => item.Tags.FirstOrDefault(t => t is
        WellKnownTags.Method or WellKnownTags.ExtensionMethod or WellKnownTags.Property or WellKnownTags.Field or
        WellKnownTags.Local or WellKnownTags.Parameter or WellKnownTags.Class or WellKnownTags.Structure or
        WellKnownTags.Interface or WellKnownTags.Enum or WellKnownTags.EnumMember or WellKnownTags.Keyword or
        WellKnownTags.Namespace or WellKnownTags.Constant or WellKnownTags.Delegate or WellKnownTags.TypeParameter or
        WellKnownTags.Event) ?? "Text";

    /// <summary>Parameter hints for the call the cursor is in, for example "TryGetValue(string key, out int value)".</summary>
    public static async Task<Signatures?> SignatureAsync(CodePosition p, CancellationToken token, Project? project = null)
    {
        var (document, position) = Open(p, project);
        var root = await document.GetSyntaxRootAsync(token);
        var model = await document.GetSemanticModelAsync(token);
        if (root is null || model is null) return null;

        var arguments = root.FindToken(Math.Max(0, position - 1)).Parent?.AncestorsAndSelf().OfType<ArgumentListSyntax>()
            .FirstOrDefault(a => a.OpenParenToken.Span.End <= position && (a.CloseParenToken.IsMissing || position <= a.CloseParenToken.SpanStart));
        if (arguments is null) return null;

        var methods = arguments.Parent switch
        {
            InvocationExpressionSyntax call => model.GetMemberGroup(call.Expression, token).OfType<IMethodSymbol>(),
            BaseObjectCreationExpressionSyntax creation => (model.GetTypeInfo(creation, token).Type as INamedTypeSymbol)?.InstanceConstructors ?? [],
            _ => []
        };
        // The overload the compiler picks comes first; otherwise the ones using everyday types (Math.Max(int, int), not byte).
        var chosen = model.GetSymbolInfo(arguments.Parent, token).Symbol;
        var typed = arguments.Arguments.Where(a => !a.Expression.IsMissing).Select(a => model.GetTypeInfo(a.Expression, token).Type).ToList();
        int Matches(IMethodSymbol m) => typed.Where((t, i) => i < m.Parameters.Length && SymbolEqualityComparer.Default.Equals(t, m.Parameters[i].Type)).Count();
        var list = methods.Where(m => m.DeclaredAccessibility == Accessibility.Public || m.ContainingAssembly?.Name.StartsWith("Submission") == true)
            .OrderByDescending(m => SymbolEqualityComparer.Default.Equals(m, chosen))
            .ThenByDescending(Matches)
            .ThenByDescending(m => m.Parameters.Count(x => x.Type.SpecialType is SpecialType.System_Int32 or SpecialType.System_String or SpecialType.System_Char))
            .Take(20).ToList();
        if (list.Count == 0) return null;

        int active = arguments.Arguments.GetSeparators().Count(s => s.SpanStart < position);
        var signatures = list.Select(m => Describe(m, model, position)).ToList();
        int best = list.FindIndex(m => m.Parameters.Length > active || m.Parameters.LastOrDefault()?.IsParams == true);
        return new(signatures, Math.Max(best, 0), active);
    }

    static SignatureEntry Describe(IMethodSymbol method, SemanticModel model, int position)
    {
        var name = method.MethodKind == MethodKind.Constructor
            ? method.ContainingType.ToMinimalDisplayString(model, position)
            : $"{method.ReturnType.ToMinimalDisplayString(model, position)} {method.Name}";
        var label = name + "(";
        var ranges = new List<int[]>();
        foreach (var parameter in method.Parameters)
        {
            if (ranges.Count > 0) label += ", ";
            var text = parameter.ToMinimalDisplayString(model, position);
            ranges.Add([label.Length, label.Length + text.Length]);
            label += text;
        }
        return new(label + ")", ranges);
    }

    /// <summary>Errors while typing, without running anything.</summary>
    // Token types for coloring, in the order the editor's legend lists them.
    public static readonly string[] TokenTypes = ["class", "interface", "struct", "enum", "typeParameter", "method", "property", "variable", "parameter", "enumMember", "namespace"];

    static readonly Dictionary<string, string> TokenTypeOf = new()
    {
        [ClassificationTypeNames.ClassName] = "class", [ClassificationTypeNames.RecordClassName] = "class",
        [ClassificationTypeNames.DelegateName] = "class",
        [ClassificationTypeNames.InterfaceName] = "interface",
        [ClassificationTypeNames.StructName] = "struct", [ClassificationTypeNames.RecordStructName] = "struct",
        [ClassificationTypeNames.EnumName] = "enum", [ClassificationTypeNames.EnumMemberName] = "enumMember",
        [ClassificationTypeNames.TypeParameterName] = "typeParameter",
        [ClassificationTypeNames.MethodName] = "method", [ClassificationTypeNames.ExtensionMethodName] = "method",
        [ClassificationTypeNames.PropertyName] = "property", [ClassificationTypeNames.EventName] = "property",
        [ClassificationTypeNames.LocalName] = "variable", [ClassificationTypeNames.FieldName] = "variable",
        [ClassificationTypeNames.ConstantName] = "variable",
        [ClassificationTypeNames.ParameterName] = "parameter",
        [ClassificationTypeNames.NamespaceName] = "namespace",
    };

    /// <summary>What each name is (class, interface, method, local...), so the editor can color types it can't recognise
    /// by itself. Each token is [line, column, length, type], 0-based, in the order of the code.</summary>
    public static async Task<List<int[]>> ClassifyAsync(CodeText c, CancellationToken token, Project? project = null)
    {
        var (document, start) = Open(c.Code, project);
        var spans = await Classifier.GetClassifiedSpansAsync(document, new TextSpan(start, c.Code.Length), token);
        var lineStarts = new List<int> { 0 };
        for (int i = 0; i < c.Code.Length; i++) if (c.Code[i] == '\n') lineStarts.Add(i + 1);
        var tokens = new List<int[]>();
        int lastStart = -1;
        foreach (var span in spans.OrderBy(s => s.TextSpan.Start))
        {
            // A name can have several classifications, such as "class name" and "static symbol": keep the first known one.
            if (!TokenTypeOf.TryGetValue(span.ClassificationType, out var type) || span.TextSpan.Start == lastStart) continue;
            int offset = span.TextSpan.Start - start, length = span.TextSpan.Length;
            if (offset < 0 || offset + length > c.Code.Length || c.Code.AsSpan(offset, length).Contains('\n')) continue;
            int found = lineStarts.BinarySearch(offset), line = found >= 0 ? found : ~found - 1;
            tokens.Add([line, offset - lineStarts[line], length, Array.IndexOf(TokenTypes, type)]);
            lastStart = span.TextSpan.Start;
        }
        return tokens;
    }

    /// <summary>
    /// Renaming a name everywhere it's used, as F2 does in Visual Studio. Only names declared in the user's code
    /// (variables, parameters, their own methods) can be renamed, not List or Math. With no NewName it only checks
    /// whether the name at the position can be renamed. Ranges are [line, column, length], 0-based.
    /// </summary>
    public static async Task<RenameResult> RenameAsync(RenameRequest r, CancellationToken token, Project? project = null)
    {
        var (document, start) = Open(r.Code, project);
        int position = start + Offset(r.Code, r.Line, r.Column);
        var model = (await document.GetSemanticModelAsync(token))!;
        var root = await document.GetSyntaxRootAsync(token);
        var at = root!.FindToken(position);
        if (!at.IsKind(SyntaxKind.IdentifierToken) && position > 0) at = root.FindToken(position - 1); // the cursor just after a name
        if (!at.IsKind(SyntaxKind.IdentifierToken)) return new("Put the cursor on a name to rename it.", null, []);

        var symbol = model.GetDeclaredSymbol(at.Parent!, token) ?? model.GetSymbolInfo(at.Parent!, token).Symbol;
        if (symbol is IMethodSymbol { MethodKind: MethodKind.Constructor }) symbol = symbol.ContainingType;
        bool inUserCode(Location l) => l.SourceTree == root.SyntaxTree && l.SourceSpan.Start >= start && l.SourceSpan.End <= start + r.Code.Length;
        if (symbol is null || symbol.Locations.Length == 0 || !symbol.Locations.All(inUserCode))
            return new($"\"{at.ValueText}\" isn't declared in your code, so it can't be renamed here.", null, []);
        symbol = symbol.OriginalDefinition;

        // Every identifier that means the same thing: declarations and uses.
        var spans = root.DescendantTokens()
            .Where(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == symbol.Name && t.SpanStart >= start && t.Span.End <= start + r.Code.Length)
            .Where(t =>
            {
                var s = model.GetDeclaredSymbol(t.Parent!, token) ?? model.GetSymbolInfo(t.Parent!, token).Symbol;
                if (s is IMethodSymbol { MethodKind: MethodKind.Constructor }) s = s.ContainingType;
                return s is not null && SymbolEqualityComparer.Default.Equals(s.OriginalDefinition, symbol);
            })
            .Select(t => t.Span).ToList();

        if (r.NewName is { } name)
        {
            if (!SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
                return new($"\"{name}\" isn't a valid C# name.", null, []);
            if (name != symbol.Name && spans.Any(s => model.LookupSymbols(s.Start, name: name).Any(found => found.Locations.Any(inUserCode) || found.Kind != SymbolKind.Namespace && found.Kind != SymbolKind.NamedType)))
                return new($"\"{name}\" is already used here, so renaming would change what the code means.", null, []);
        }

        var lineStarts = new List<int> { 0 };
        for (int i = 0; i < r.Code.Length; i++) if (r.Code[i] == '\n') lineStarts.Add(i + 1);
        var ranges = spans.Select(s =>
        {
            int offset = s.Start - start, found = lineStarts.BinarySearch(offset), line = found >= 0 ? found : ~found - 1;
            return new[] { line, offset - lineStarts[line], s.Length };
        }).ToList();
        return new(null, symbol.Name, ranges);
    }

    /// <summary>
    /// The code laid out as Visual Studio does it (Ctrl+K Ctrl+D): indentation, braces on their own lines, spaces
    /// around operators. Methods written without a class are formatted inside one and moved back out.
    /// </summary>
    public static async Task<string> FormatAsync(CodeText c, CancellationToken token)
    {
        const string start = "//<format-start>", end = "//<format-end>";
        bool hasClass = CSharpSyntaxTree.ParseText(c.Code, cancellationToken: token).GetCompilationUnitRoot(token).Members
            .OfType<TypeDeclarationSyntax>().Any();
        var source = hasClass ? c.Code : $"public class Solution\n{{\n{start}\n{c.Code}\n{end}\n}}\n";
        var document = Workspace.CurrentSolution.WithDocumentText(DocumentId, SourceText.From(source)).GetDocument(DocumentId)!;
        var formatted = await Microsoft.CodeAnalysis.Formatting.Formatter.FormatAsync(document, cancellationToken: token);
        var text = (await formatted.GetTextAsync(token)).ToString().Replace("\r\n", "\n");
        if (hasClass) return text;

        // Back out of the class: the lines between the markers, one level (4 spaces) less indented.
        var lines = text.Split('\n');
        int from = Array.FindIndex(lines, l => l.Trim() == start), to = Array.FindIndex(lines, l => l.Trim() == end);
        if (from < 0 || to < from) return c.Code; // the code closed the class early, say: leave it as it was
        var inner = lines[(from + 1)..to].Select(l => l.StartsWith("    ") ? l[4..] : l.TrimStart());
        return string.Join("\n", inner).Trim('\n') + "\n";
    }

    public static List<Diagnostic> Check(string code, Project? project = null) =>
        Judge.Errors(Judge.CompilationFor(project, CSharpSyntaxTree.ParseText(Judge.Wrap(code, project).Source)).GetDiagnostics(), code);

    /// <summary>Loads Roslyn before the first real request, so the first suggestion isn't slow.</summary>
    public static Task WarmUpAsync() => Task.Run(async () =>
    {
        var code = "public int F(List<int> a)\n{\n    var d = new Dictionary<int, int>();\n    d.\n}\n";
        await CompleteAsync(new(code, 4, 7), CancellationToken.None);
        await SignatureAsync(new("public void F() { Math.Max( }", 1, 27), CancellationToken.None);
        Check(code);
    });
}
