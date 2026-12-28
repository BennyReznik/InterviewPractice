using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Practice;

/// <summary>What the simulation says about the reference solution: what each line does and why, and what each variable is.</summary>
public record SimulationTexts(List<SimulationLine> Lines, List<SimulationName> Names);

/// <summary>One explanation, for both languages: the numbers of the lines it's about, as the simulation shows the code.
/// Lines may be left out for one language, and a line with more than one explanation shows them in this order.</summary>
public record SimulationLine(string Text, List<int>? Csharp = null, List<int>? Javascript = null);

/// <summary>What a variable is, by its name in each language.</summary>
public record SimulationName(string Text, List<string>? Csharp = null, List<string>? Javascript = null);

/// <summary>
/// The reference solution, for the simulation: the app runs it with the debugger on one example and the page draws
/// each step (arrays with their pointers, maps, the other variables). The solutions come from verify/ and are copied
/// next to the app as solutions/{id}.reference.passed.cs, and .js for JavaScript. A real-world task has none.
/// </summary>
public static class Simulation
{
    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "solutions");

    public static bool Has(Problem p) => p.Project is null && File.Exists(PathFor(p));

    static string PathFor(Problem p) => Path.Combine(Folder, $"{p.Id}.reference.passed.{Languages.Extension(p.Lang)}");

    /// <summary>The solution laid out one statement to a line, so each step lights up one line. Null when there's none.
    /// The JavaScript ones are written that way.</summary>
    public static string? Code(Problem p) => !Has(p) ? null
        : p.Lang == Languages.JavaScript ? File.ReadAllText(PathFor(p)).ReplaceLineEndings("\n") : Format(File.ReadAllText(PathFor(p)));

    /// <summary>The explanation of each line, by its number.</summary>
    public static Dictionary<int, string> Lines(Problem p) => (p.Simulation?.Lines ?? [])
        .SelectMany(x => (p.Lang == Languages.JavaScript ? x.Javascript : x.Csharp) ?? [], (x, line) => (line, x.Text))
        .GroupBy(x => x.line, x => x.Text).ToDictionary(g => g.Key, g => string.Join(" ", g));

    /// <summary>What each variable is, by its name.</summary>
    public static Dictionary<string, string> Names(Problem p) => (p.Simulation?.Names ?? [])
        .SelectMany(x => (p.Lang == Languages.JavaScript ? x.Javascript : x.Csharp) ?? [], (x, name) => (name, x.Text))
        .ToDictionary(x => x.name, x => x.Text);

    /// <summary>What's wrong with the explanations: a line of code without one, one for a line that has no code, or a
    /// variable in these steps without one.</summary>
    public static List<string> Unexplained(Problem p, string code, IEnumerable<string> variables)
    {
        var lines = code.TrimEnd().Split('\n');
        var withCode = Enumerable.Range(1, lines.Length).Where(n => lines[n - 1].Replace("else", "").Any(c => !char.IsWhiteSpace(c) && !"{}();,".Contains(c))).ToHashSet();
        var explained = Lines(p).Keys.ToHashSet();
        withCode.SymmetricExceptWith(explained);
        return [.. withCode.Order().Select(n => $"{p.Id} {p.Lang} line {n}"), .. variables.Distinct().Except(Names(p).Keys).Select(v => $"{p.Id} {p.Lang} {v}")];
    }

    /// <summary>One statement to a line, indented with four spaces. Short lists such as new[] { j, i } stay on one line.</summary>
    public static string Format(string code)
    {
        var root = CSharpSyntaxTree.ParseText(code).GetRoot().NormalizeWhitespace("    ", "\n");
        var lists = root.DescendantNodes()
            .Where(n => n is InitializerExpressionSyntax or CollectionExpressionSyntax && n.ToString().Count(c => c == '\n') < 12)
            .Where(n => !n.Ancestors().Any(a => a is InitializerExpressionSyntax or CollectionExpressionSyntax))
            .ToList();
        var tokens = lists.SelectMany(n => n.DescendantTokens().Prepend(n.GetFirstToken().GetPreviousToken())).ToHashSet();
        root = root.ReplaceTokens(tokens, (original, _) => original.WithLeadingTrivia(Leading(original, lists)).WithTrailingTrivia(Trailing(original)));
        return root.ToFullString().Trim() + "\n";
    }

    // The token before a list keeps its own leading trivia (its indentation); the list's tokens get none.
    static SyntaxTriviaList Leading(SyntaxToken token, List<SyntaxNode> lists) =>
        lists.Any(n => n.Span.Contains(token.Span)) ? default : token.LeadingTrivia;

    static SyntaxTriviaList Trailing(SyntaxToken token)
    {
        var next = token.GetNextToken();
        bool afterOpening = token.Kind() is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken or SyntaxKind.DotToken;
        bool beforeClosing = next.Kind() is SyntaxKind.CommaToken or SyntaxKind.SemicolonToken or SyntaxKind.CloseParenToken
            or SyntaxKind.CloseBracketToken or SyntaxKind.DotToken;
        bool call = next.Kind() is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken
            && token.Kind() is SyntaxKind.IdentifierToken or SyntaxKind.NewKeyword or SyntaxKind.CloseBracketToken;
        return afterOpening || beforeClosing || call ? default : SyntaxFactory.TriviaList(SyntaxFactory.Space);
    }
}
