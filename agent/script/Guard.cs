// Puts a small call into every place a script can spend time: each loop, label, case, local function, lambda and LINQ source.
// The host answers that call with the limits (time, Esc, depth, memory). Lines keep their numbers, so an error can name one.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace BIMja.Script
{
    internal sealed class Guard : CSharpSyntaxRewriter
    {
        public const string Name = "__bimja_guard";
        // Walk: LINQ on an endless or very deep source would otherwise run inside .NET where nothing stops it. Lists and arrays pass as they are.
        // Size: one call can ask for gigabytes, which no later check could take back.
        public const string Source = @"
static class " + Name + @" {
  public static System.Action Hook; public static System.Func<bool> Live;
  public static void Tick() { Hook(); }
  public static bool Ok(bool b) { Hook(); return b; }
  public static System.Collections.Generic.IEnumerable<T> Each<T>(System.Collections.Generic.IEnumerable<T> s) { return s == null || s is T[] || s is System.Collections.Generic.List<T> || s is System.Collections.Generic.HashSet<T> ? s : Walk(s); }
  static System.Collections.Generic.IEnumerable<T> Walk<T>(System.Collections.Generic.IEnumerable<T> s) { Hook(); foreach (var x in s) { Hook(); yield return x; } }
  public static System.Collections.IEnumerable Each(System.Collections.IEnumerable s) { return s == null || s is System.Collections.ICollection ? s : Walk(s); }
  static System.Collections.IEnumerable Walk(System.Collections.IEnumerable s) { Hook(); foreach (var x in s) { Hook(); yield return x; } }
  public static int Size(int n, int most) { if (n > most) throw new System.InvalidOperationException(""This asks for "" + n + "" places at once; a script can have at most "" + most + "" here.""); return n; }
  public static System.TimeSpan Soon(System.TimeSpan t) { return t.TotalSeconds > 10 || t.Ticks < 0 ? System.TimeSpan.FromSeconds(10) : t; }
}";
        static readonly string[] Sizes = { "capacity", "totalWidth", "repeatCount", "newSize", "size", "length", "count" };
        readonly SemanticModel m;
        public Guard(SemanticModel model) { m = model; }

        static readonly StatementSyntax Tick = ParseStatement("global::" + Name + ".Tick();");
        static ExpressionSyntax Call(string f, params ExpressionSyntax[] a) => InvocationExpression(ParseExpression("global::" + Name + "." + f), ArgumentList(SeparatedList(a.Select(x => Argument(x.WithoutTrivia()))))).WithTriviaFrom(a[0]);
        // on the line of the {, so a stop names the loop and not what follows
        static BlockSyntax In(StatementSyntax s) => s is BlockSyntax b ? b.WithOpenBraceToken(b.OpenBraceToken.WithTrailingTrivia()).WithStatements(b.Statements.Insert(0, Tick.WithTrailingTrivia(b.OpenBraceToken.TrailingTrivia))) : Block(Tick, s);

        // ---------- loops ----------
        public override SyntaxNode VisitForStatement(ForStatementSyntax n) { n = (ForStatementSyntax)base.VisitForStatement(n); return n.WithStatement(In(n.Statement)); }
        public override SyntaxNode VisitWhileStatement(WhileStatementSyntax n) { n = (WhileStatementSyntax)base.VisitWhileStatement(n); return n.WithStatement(In(n.Statement)); }
        public override SyntaxNode VisitDoStatement(DoStatementSyntax n) { n = (DoStatementSyntax)base.VisitDoStatement(n); return n.WithStatement(In(n.Statement)); }
        public override SyntaxNode VisitForEachStatement(ForEachStatementSyntax n) { var lazy = Lazy(n.Expression); n = (ForEachStatementSyntax)base.VisitForEachStatement(n); return (lazy ? n.WithExpression(Call("Each", n.Expression)) : n).WithStatement(In(n.Statement)); }
        public override SyntaxNode VisitForEachVariableStatement(ForEachVariableStatementSyntax n) { var lazy = Lazy(n.Expression); n = (ForEachVariableStatementSyntax)base.VisitForEachVariableStatement(n); return (lazy ? n.WithExpression(Call("Each", n.Expression)) : n).WithStatement(In(n.Statement)); }
        // goto: a label or a case is the head of a loop too. The tick goes behind the label, so a declaration after it keeps its scope.
        static SyntaxList<StatementSyntax> Labels(SyntaxList<StatementSyntax> l)
        {
            if (!l.Any(s => s is LabeledStatementSyntax)) return l; var o = new List<StatementSyntax>();
            foreach (var s in l) { var x = s; while (x is LabeledStatementSyntax k) { o.Add(k.WithStatement(Tick)); x = k.Statement; } o.Add(x); }
            return List(o);
        }
        public override SyntaxNode VisitBlock(BlockSyntax n) { n = (BlockSyntax)base.VisitBlock(n); return n.WithStatements(Labels(n.Statements)); }
        public override SyntaxNode VisitSwitchSection(SwitchSectionSyntax n) { n = (SwitchSectionSyntax)base.VisitSwitchSection(n); return n.WithStatements(Labels(n.Statements).Insert(0, Tick)); }

        // Once the script was told to stop, no catch may keep it going and no finally may start new work. Without this a function that calls itself
        // and catches everything fills the stack while it is being stopped, and that ends Revit.
        static readonly ExpressionSyntax Live = ParseExpression("global::" + Name + ".Live()");
        public override SyntaxNode VisitCatchClause(CatchClauseSyntax n)
        {
            n = (CatchClauseSyntax)base.VisitCatchClause(n); if (n.Filter != null) return n.WithFilter(n.Filter.WithFilterExpression(BinaryExpression(SyntaxKind.LogicalAndExpression, Live, ParenthesizedExpression(n.Filter.FilterExpression)))); var f = CatchFilterClause(Live);
            return n.Declaration != null ? n.WithFilter(f.WithTrailingTrivia(n.Declaration.GetTrailingTrivia())).WithDeclaration(n.Declaration.WithTrailingTrivia()) : n.WithFilter(f.WithTrailingTrivia(n.CatchKeyword.TrailingTrivia)).WithCatchKeyword(n.CatchKeyword.WithTrailingTrivia());
        }
        public override SyntaxNode VisitFinallyClause(FinallyClauseSyntax n) { n = (FinallyClauseSyntax)base.VisitFinallyClause(n); return n.WithBlock(Block(IfStatement(Live, n.Block))); }

        // ---------- functions ----------
        static BlockSyntax Body(ExpressionSyntax e, bool nothing, SyntaxTriviaList before, SyntaxTriviaList after)
        {
            e = e.WithLeadingTrivia(before.AddRange(e.GetLeadingTrivia())); var end = Token(SyntaxKind.SemicolonToken); var space = Token(TriviaList(), SyntaxKind.ReturnKeyword, TriviaList(Space));
            StatementSyntax s = e is ThrowExpressionSyntax t ? ThrowStatement(Token(TriviaList(before), SyntaxKind.ThrowKeyword, TriviaList(Space)), t.Expression, end) : nothing ? ExpressionStatement(e, end) : ReturnStatement(space, e, end);
            var b = Block(Tick, s); return b.WithCloseBraceToken(b.CloseBraceToken.WithTrailingTrivia(after));
        }
        bool Nothing(ExpressionSyntax lambda) => m.GetSymbolInfo(lambda).Symbol is IMethodSymbol { ReturnsVoid: true };
        public override SyntaxNode VisitSimpleLambdaExpression(SimpleLambdaExpressionSyntax n)
        {
            var v = Nothing(n); n = (SimpleLambdaExpressionSyntax)base.VisitSimpleLambdaExpression(n);
            return n.Block != null ? n.WithBlock(In(n.Block)) : n.WithExpressionBody(null).WithBlock(Body(n.ExpressionBody, v, default, default));
        }
        public override SyntaxNode VisitParenthesizedLambdaExpression(ParenthesizedLambdaExpressionSyntax n)
        {
            var v = Nothing(n); n = (ParenthesizedLambdaExpressionSyntax)base.VisitParenthesizedLambdaExpression(n);
            return n.Block != null ? n.WithBlock(In(n.Block)) : n.WithExpressionBody(null).WithBlock(Body(n.ExpressionBody, v, default, default));
        }
        public override SyntaxNode VisitAnonymousMethodExpression(AnonymousMethodExpressionSyntax n) { n = (AnonymousMethodExpressionSyntax)base.VisitAnonymousMethodExpression(n); return n.WithBlock(In(n.Block)); }
        public override SyntaxNode VisitLocalFunctionStatement(LocalFunctionStatementSyntax n)
        {
            var v = m.GetDeclaredSymbol(n) is IMethodSymbol { ReturnsVoid: true }; n = (LocalFunctionStatementSyntax)base.VisitLocalFunctionStatement(n); if (n.Body != null) return n.WithBody(In(n.Body)); if (n.ExpressionBody == null) return n;
            var arrow = n.ExpressionBody.ArrowToken; var end = n.SemicolonToken;
            return n.WithExpressionBody(null).WithSemicolonToken(default).WithBody(Body(n.ExpressionBody.Expression, v, arrow.LeadingTrivia.AddRange(arrow.TrailingTrivia), end.LeadingTrivia.AddRange(end.TrailingTrivia)));
        }
        public override SyntaxNode VisitMethodDeclaration(MethodDeclarationSyntax n) { if (n.Body == null) return n; n = (MethodDeclarationSyntax)base.VisitMethodDeclaration(n); return n.WithBody(In(n.Body)); }

        // ---------- LINQ and other calls ----------
        /// <summary>What is only known as "something to go through": it may be endless, or made of thousands of layers.</summary>
        bool Lazy(ExpressionSyntax e)
        {
            var t = m.GetTypeInfo(e).Type; if (t is ITypeParameterSymbol) return false; if (t == null || t.TypeKind != TypeKind.Interface) return false;
            return Rules.Full(t) is "System.Collections.IEnumerable" or "System.Collections.Generic.IEnumerable`1" or "System.Linq.IOrderedEnumerable`1" or "System.Linq.IGrouping`2" or "System.Linq.ILookup`2";
        }
        static bool Linq(ISymbol s) => s?.ContainingType != null && Rules.Full(s.ContainingType) == "System.Linq.Enumerable";
        // ThenBy needs the ordered list itself; the check only allows it right behind OrderBy, whose own source is wrapped.
        bool Wrapped(ExpressionSyntax call) => m.GetSymbolInfo(call).Symbol is IMethodSymbol { ReducedFrom: not null } s && Linq(s) && !s.Name.StartsWith("ThenBy", StringComparison.Ordinal);
        public override SyntaxNode VisitInvocationExpression(InvocationExpressionSyntax n)
        {
            var from = n.Expression as MemberAccessExpressionSyntax; var wrap = from != null && Wrapped(n) && Lazy(from.Expression); var late = Late(n, n.ArgumentList);
            n = (InvocationExpressionSyntax)base.VisitInvocationExpression(n);
            if (wrap) { from = (MemberAccessExpressionSyntax)n.Expression; n = n.WithExpression(from.WithExpression(Call("Each", from.Expression))); }
            return late == null ? n : n.WithArgumentList(late(n.ArgumentList));
        }
        public override SyntaxNode VisitConditionalAccessExpression(ConditionalAccessExpressionSyntax n)
        {
            var first = n.WhenNotNull; while (true) { if (first is InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax }) break; var next = first switch { InvocationExpressionSyntax i => i.Expression, MemberAccessExpressionSyntax a => a.Expression, ElementAccessExpressionSyntax a => a.Expression, ConditionalAccessExpressionSyntax c => c.Expression, PostfixUnaryExpressionSyntax p => p.Operand, _ => null }; if (next == null) { first = null; break; } first = next; }
            var wrap = first != null && Wrapped(first) && Lazy(n.Expression); n = (ConditionalAccessExpressionSyntax)base.VisitConditionalAccessExpression(n); return wrap ? n.WithExpression(Call("Each", n.Expression)) : n;
        }
        public override SyntaxNode VisitObjectCreationExpression(ObjectCreationExpressionSyntax n) { var late = Late(n, n.ArgumentList); n = (ObjectCreationExpressionSyntax)base.VisitObjectCreationExpression(n); return late == null ? n : n.WithArgumentList(late(n.ArgumentList)); }
        public override SyntaxNode VisitImplicitObjectCreationExpression(ImplicitObjectCreationExpressionSyntax n) { var late = Late(n, n.ArgumentList); n = (ImplicitObjectCreationExpressionSyntax)base.VisitImplicitObjectCreationExpression(n); return late == null ? n : n.WithArgumentList(late(n.ArgumentList)); }

        /// <summary>What has to change in the arguments, decided on the original text and done after the inner parts are.</summary>
        Func<ArgumentListSyntax, ArgumentListSyntax> Late(ExpressionSyntax call, ArgumentListSyntax args)
        {
            if (args == null || m.GetSymbolInfo(call).Symbol is not IMethodSymbol s) return null; var todo = new List<(int At, Func<ExpressionSyntax, ExpressionSyntax> Do)>(); var full = Rules.Full(s.ContainingType); var net = full.StartsWith("System.", StringComparison.Ordinal);
            for (int i = 0; i < args.Arguments.Count; i++)
            {
                var a = args.Arguments[i]; if (!a.RefKindKeyword.IsKind(SyntaxKind.None)) continue; var p = a.NameColon != null ? s.Parameters.FirstOrDefault(x => x.Name == a.NameColon.Name.Identifier.ValueText) : i < s.Parameters.Length ? s.Parameters[i] : null; if (p == null) continue;
                if (Rules.Full(p.Type) is "System.Collections.IEnumerable" or "System.Collections.Generic.IEnumerable`1" && Lazy(a.Expression)) todo.Add((i, e => Call("Each", e)));
                else if (net && !Linq(s) && p.Type.SpecialType == SpecialType.System_Int32 && Sizes.Contains(p.Name) && (s.MethodKind == MethodKind.Constructor || s.Name is "PadLeft" or "PadRight" or "Append" or "Insert" or "EnsureCapacity" or "Resize") && !(m.GetConstantValue(a.Expression) is { HasValue: true, Value: int and < 1000000 })) todo.Add((i, e => Call("Size", e, Number(20000000))));
                else if (full.StartsWith("System.Text.RegularExpressions.Regex", StringComparison.Ordinal) && p.Name == "matchTimeout") todo.Add((i, e => Call("Soon", e)));
            }
            // a pattern can take years on the wrong text; ten seconds is plenty
            var slow = full == "System.Text.RegularExpressions.Regex" && (s.MethodKind == MethodKind.Constructor || s.IsStatic && s.Parameters.Any(p => p.Name == "pattern")) && !s.Parameters.Any(p => p.Name == "matchTimeout");
            if (todo.Count == 0 && !slow) return null;
            return l =>
            {
                foreach (var (at, what) in todo) l = l.WithArguments(l.Arguments.Replace(l.Arguments[at], l.Arguments[at].WithExpression(what(l.Arguments[at].Expression))));
                if (!slow) return l; if (!s.Parameters.Any(p => p.Name == "options")) l = l.AddArguments(Argument(NameColon("options"), default, ParseExpression("global::System.Text.RegularExpressions.RegexOptions.None"))); return l.AddArguments(Argument(NameColon("matchTimeout"), default, ParseExpression("global::System.TimeSpan.FromSeconds(10)")));
            };
        }
        public override SyntaxNode VisitArrayRankSpecifier(ArrayRankSpecifierSyntax n)
        {
            var small = n.Sizes.Select(x => x is OmittedArraySizeExpressionSyntax || m.GetConstantValue(x) is { HasValue: true, Value: int and < 1000 } || m.GetTypeInfo(x).Type?.SpecialType != SpecialType.System_Int32).ToList(); n = (ArrayRankSpecifierSyntax)base.VisitArrayRankSpecifier(n); var most = n.Sizes.Count switch { 1 => 20000000, 2 => 4000, _ => 200 };
            return n.WithSizes(SeparatedList(n.Sizes.Select((x, i) => small[i] ? x : Call("Size", x, Number(most))), n.Sizes.GetSeparators()));
        }
        public override SyntaxNode VisitAssignmentExpression(AssignmentExpressionSyntax n) { var cap = m.GetSymbolInfo(n.Left).Symbol is IPropertySymbol { Name: "Capacity" or "Length" } p && Rules.Full(p.ContainingType).StartsWith("System.", StringComparison.Ordinal); n = (AssignmentExpressionSyntax)base.VisitAssignmentExpression(n); return cap && n.IsKind(SyntaxKind.SimpleAssignmentExpression) ? n.WithRight(Call("Size", n.Right, Number(20000000))) : n; }
        static ExpressionSyntax Number(int n) => LiteralExpression(SyntaxKind.NumericLiteralExpression, Literal(n));

        public override SyntaxNode VisitSpreadElement(SpreadElementSyntax n) { var lazy = Lazy(n.Expression); n = (SpreadElementSyntax)base.VisitSpreadElement(n); return lazy ? n.WithExpression(Call("Each", n.Expression)) : n; }

        // from ... in ... where: the sources and the conditions are the loop
        public override SyntaxNode VisitFromClause(FromClauseSyntax n) { var lazy = Lazy(n.Expression); n = (FromClauseSyntax)base.VisitFromClause(n); return lazy ? n.WithExpression(Call("Each", n.Expression)) : n; }
        public override SyntaxNode VisitJoinClause(JoinClauseSyntax n) { var lazy = Lazy(n.InExpression); n = (JoinClauseSyntax)base.VisitJoinClause(n); return lazy ? n.WithInExpression(Call("Each", n.InExpression)) : n; }
        public override SyntaxNode VisitWhereClause(WhereClauseSyntax n) { n = (WhereClauseSyntax)base.VisitWhereClause(n); return n.WithCondition(Call("Ok", n.Condition)); }
    }
}
