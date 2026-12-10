using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CodeOutline
{
    public enum OutlineKind
    {
        Region, Namespace, Class, Interface, Struct, Enum, Delegate,
        Constant, Field, Event, Property, Indexer, Constructor, Destructor, Method, Operator, EnumMember
    }

    public enum OutlineAccess { Public, Internal, Protected, Private }

    /// <summary>개요 트리의 한 항목. Start/End는 파싱한 스냅샷 기준 위치.</summary>
    public sealed class OutlineNode
    {
        public OutlineKind Kind;
        public OutlineAccess Access;
        public string Name;
        public string Params;        // 메서드류만. null이면 괄호 없음
        public string Type;          // 필드·상수·속성·이벤트의 타입. 그 외 null
        public int NavPosition;      // 클릭 시 이동할 위치 (식별자 시작)
        public int Start;            // 범위 시작 (커서 따라가기/포함 관계 판정)
        public int End;
        public int Line;             // 0부터
        public string Key;           // 재파싱 후에도 접힘 상태를 유지하기 위한 키
        public OutlineNode Parent;
        public readonly List<OutlineNode> Children = new List<OutlineNode>();

        public bool IsContainer =>
            Kind == OutlineKind.Region || Kind == OutlineKind.Namespace || Kind == OutlineKind.Class ||
            Kind == OutlineKind.Interface || Kind == OutlineKind.Struct || Kind == OutlineKind.Enum;

        public string Label => (Params == null ? Name : Name + Params) + (Type == null ? "" : " : " + Type);
    }

    public static class OutlineBuilder
    {
        static readonly Regex Ws = new Regex(@"\s+", RegexOptions.Compiled);

        public static OutlineNode Build(string text)
        {
            var tree = CSharpSyntaxTree.ParseText(text);
            var root = tree.GetCompilationUnitRoot();
            var items = new List<OutlineNode>();

            CollectMembers(root.Members, items, tree, defaultAccess: OutlineAccess.Internal);
            CollectRegions(root, items, tree, text.Length);

            // 시작 위치 순, 같은 위치면 더 넓은 범위(컨테이너)가 먼저
            items.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.End.CompareTo(a.End));

            var result = new OutlineNode { Kind = OutlineKind.Namespace, Name = "", Start = 0, End = text.Length };
            var stack = new Stack<OutlineNode>();
            stack.Push(result);
            foreach (var item in items)
            {
                while (stack.Count > 1 && !Contains(stack.Peek(), item)) stack.Pop();
                var parent = stack.Peek();
                item.Parent = parent == result ? null : parent;
                parent.Children.Add(item);
                if (item.IsContainer) stack.Push(item);
            }
            AssignKeys(result.Children, "");
            return result;
        }

        static bool Contains(OutlineNode container, OutlineNode item) =>
            container.IsContainer && item.Start >= container.Start && item.Start < container.End;

        static void AssignKeys(List<OutlineNode> nodes, string prefix)
        {
            var seen = new Dictionary<string, int>();
            foreach (var n in nodes)
            {
                var k = n.Kind + ":" + n.Name;
                seen.TryGetValue(k, out var i);
                seen[k] = i + 1;
                n.Key = prefix + "/" + k + "#" + i;
                AssignKeys(n.Children, n.Key);
            }
        }

        static void CollectRegions(CompilationUnitSyntax root, List<OutlineNode> items, SyntaxTree tree, int textLength)
        {
            var open = new Stack<RegionDirectiveTriviaSyntax>();
            for (var d = root.GetFirstDirective(); d != null; d = d.GetNextDirective())
            {
                if (d is RegionDirectiveTriviaSyntax r) open.Push(r);
                else if (d is EndRegionDirectiveTriviaSyntax e && open.Count > 0) AddRegion(open.Pop(), e.Span.End);
            }
            while (open.Count > 0) AddRegion(open.Pop(), textLength);

            void AddRegion(RegionDirectiveTriviaSyntax r, int end)
            {
                var name = r.ToString();
                name = Regex.Replace(name, @"^\s*#\s*region\b", "").Trim();
                if (name.Length == 0) name = "(region)";
                items.Add(new OutlineNode
                {
                    Kind = OutlineKind.Region, Access = OutlineAccess.Public, Name = name,
                    NavPosition = r.SpanStart, Start = r.SpanStart, End = end,
                    Line = tree.GetLineSpan(r.Span).StartLinePosition.Line
                });
            }
        }

        static void CollectMembers(SyntaxList<MemberDeclarationSyntax> members, List<OutlineNode> items, SyntaxTree tree, OutlineAccess defaultAccess)
        {
            foreach (var m in members)
            {
                switch (m)
                {
                    case NamespaceDeclarationSyntax ns:
                        Add(items, tree, OutlineKind.Namespace, ns.Name.ToString(), null, ns.Name.SpanStart, ns, OutlineAccess.Public);
                        CollectMembers(ns.Members, items, tree, OutlineAccess.Internal);
                        break;

                    case EnumDeclarationSyntax en:
                        Add(items, tree, OutlineKind.Enum, en.Identifier.Text, null, en.Identifier.SpanStart, en, Access(en.Modifiers, defaultAccess));
                        foreach (var em in en.Members)
                            Add(items, tree, OutlineKind.EnumMember, em.Identifier.Text, null, em.Identifier.SpanStart, em, OutlineAccess.Public);
                        break;

                    case TypeDeclarationSyntax t:
                        var kind = t is InterfaceDeclarationSyntax ? OutlineKind.Interface
                                 : t is StructDeclarationSyntax ? OutlineKind.Struct
                                 : OutlineKind.Class;
                        Add(items, tree, kind, t.Identifier.Text + (t.TypeParameterList?.ToString() ?? ""), null, t.Identifier.SpanStart, t, Access(t.Modifiers, defaultAccess));
                        // 인터페이스 멤버는 기본 public, 클래스/구조체 멤버는 기본 private
                        CollectMembers(t.Members, items, tree, kind == OutlineKind.Interface ? OutlineAccess.Public : OutlineAccess.Private);
                        break;

                    case DelegateDeclarationSyntax dg:
                        Add(items, tree, OutlineKind.Delegate, dg.Identifier.Text + (dg.TypeParameterList?.ToString() ?? ""), Params(dg.ParameterList), dg.Identifier.SpanStart, dg, Access(dg.Modifiers, defaultAccess));
                        break;

                    case MethodDeclarationSyntax me:
                        Add(items, tree, OutlineKind.Method, me.Identifier.Text + (me.TypeParameterList?.ToString() ?? ""), Params(me.ParameterList), me.Identifier.SpanStart, me, Access(me.Modifiers, defaultAccess));
                        break;

                    case ConstructorDeclarationSyntax c:
                        Add(items, tree, OutlineKind.Constructor, c.Identifier.Text, Params(c.ParameterList), c.Identifier.SpanStart, c,
                            c.Modifiers.Any(SyntaxKind.StaticKeyword) ? OutlineAccess.Private : Access(c.Modifiers, defaultAccess));
                        break;

                    case DestructorDeclarationSyntax d:
                        Add(items, tree, OutlineKind.Destructor, "~" + d.Identifier.Text, "()", d.Identifier.SpanStart, d, OutlineAccess.Private);
                        break;

                    case PropertyDeclarationSyntax p:
                        Add(items, tree, OutlineKind.Property, p.Identifier.Text, null, p.Identifier.SpanStart, p, Access(p.Modifiers, defaultAccess), TypeText(p.Type));
                        break;

                    case IndexerDeclarationSyntax ix:
                        Add(items, tree, OutlineKind.Indexer, "this", Params(ix.ParameterList, "[", "]"), ix.ThisKeyword.SpanStart, ix, Access(ix.Modifiers, defaultAccess), TypeText(ix.Type));
                        break;

                    case EventDeclarationSyntax ev:
                        Add(items, tree, OutlineKind.Event, ev.Identifier.Text, null, ev.Identifier.SpanStart, ev, Access(ev.Modifiers, defaultAccess), TypeText(ev.Type));
                        break;

                    case BaseFieldDeclarationSyntax f:
                        var fk = f is EventFieldDeclarationSyntax ? OutlineKind.Event
                               : f.Modifiers.Any(SyntaxKind.ConstKeyword) ? OutlineKind.Constant
                               : OutlineKind.Field;
                        var fa = Access(f.Modifiers, defaultAccess);
                        var ft = TypeText(f.Declaration.Type);
                        foreach (var v in f.Declaration.Variables)
                            Add(items, tree, fk, v.Identifier.Text, null, v.Identifier.SpanStart, f, fa, ft);
                        break;

                    case OperatorDeclarationSyntax op:
                        Add(items, tree, OutlineKind.Operator, "operator " + op.OperatorToken.Text, Params(op.ParameterList), op.OperatorToken.SpanStart, op, Access(op.Modifiers, defaultAccess));
                        break;

                    case ConversionOperatorDeclarationSyntax co:
                        Add(items, tree, OutlineKind.Operator, co.ImplicitOrExplicitKeyword.Text + " operator " + co.Type, Params(co.ParameterList), co.Type.SpanStart, co, Access(co.Modifiers, defaultAccess));
                        break;
                }
            }
        }

        static string TypeText(TypeSyntax t) => t == null ? null : Ws.Replace(t.ToString(), " ").Trim();

        static void Add(List<OutlineNode> items, SyntaxTree tree, OutlineKind kind, string name, string parms, int nav, SyntaxNode node, OutlineAccess access, string type = null)
        {
            items.Add(new OutlineNode
            {
                Kind = kind, Access = access, Name = name, Params = parms, Type = type,
                NavPosition = nav, Start = node.SpanStart, End = node.Span.End,
                Line = tree.GetLineSpan(new Microsoft.CodeAnalysis.Text.TextSpan(nav, 0)).StartLinePosition.Line
            });
        }

        static string Params(BaseParameterListSyntax list, string open = "(", string close = ")")
        {
            if (list == null) return open + close;
            return open + string.Join(", ", list.Parameters.Select(p => Ws.Replace(p.ToString(), " ").Trim())) + close;
        }

        static OutlineAccess Access(SyntaxTokenList mods, OutlineAccess def)
        {
            if (mods.Any(SyntaxKind.PublicKeyword)) return OutlineAccess.Public;
            if (mods.Any(SyntaxKind.ProtectedKeyword)) return OutlineAccess.Protected; // protected internal 포함
            if (mods.Any(SyntaxKind.InternalKeyword)) return OutlineAccess.Internal;
            if (mods.Any(SyntaxKind.PrivateKeyword)) return OutlineAccess.Private;
            return def;
        }

        /// <summary>위치를 포함하는 가장 안쪽 기호 (region 제외).</summary>
        public static OutlineNode FindDeepest(OutlineNode root, int position)
        {
            OutlineNode best = null;
            Visit(root.Children);
            return best;

            void Visit(List<OutlineNode> nodes)
            {
                // 노드 수가 많지 않으므로 전체를 훑고, 포함하는 것 중 가장 늦게 시작하는(=가장 안쪽) 노드를 고름.
                // region도 포함: 메서드 밖이지만 region 안이면 region이, 메서드 안이면 메서드가 선택됨
                foreach (var n in nodes)
                {
                    if (n.Start <= position && position <= n.End
                        && (best == null || n.Start >= best.Start)) best = n;
                    Visit(n.Children);
                }
            }
        }
    }
}
