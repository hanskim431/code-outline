using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using CodeOutline;

// 사용법: OutlineDump <파일.cs> [커서줄번호]
// 개요 트리를 출력하고 분석 시간을 잰다. 커서 줄을 주면 커서 따라가기 결과도 출력.
class Program
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0) { Console.WriteLine("usage: OutlineDump <file.cs> [line]"); return 1; }
        var text = File.ReadAllText(args[0]);

        OutlineBuilder.Build(text); // 워밍업 (JIT)
        var sw = Stopwatch.StartNew();
        const int runs = 5;
        OutlineNode root = null;
        for (int i = 0; i < runs; i++) root = OutlineBuilder.Build(text);
        sw.Stop();

        int count = 0;
        Print(root.Children, 0, ref count);
        var lines = text.Split('\n').Length;
        Console.WriteLine($"--- {lines:N0}줄, 기호 {count}개, 분석 평균 {sw.Elapsed.TotalMilliseconds / runs:F1}ms");

        // 숫자가 아니면 기호 이름으로 보고, 더블클릭 시 선택될 범위를 출력
        if (args.Length > 1 && !int.TryParse(args[1], out _))
        {
            OutlineNode found = null;
            void Find(List<OutlineNode> ns) { foreach (var x in ns) { if (found == null && x.Name == args[1]) found = x; Find(x.Children); } }
            Find(root.Children);
            if (found == null) { Console.WriteLine($"--- '{args[1]}' 없음"); return 1; }
            var sel = text.Substring(found.Start, found.End - found.Start).Replace("\r", "").Split('\n');
            int startLine = text.Substring(0, found.Start).Split('\n').Length;
            Console.WriteLine($"--- 더블클릭 '{found.Label}' → {startLine}~{startLine + sel.Length - 1}행 ({sel.Length}줄)");
            Console.WriteLine($"    첫 줄: {sel[0].Trim()}");
            Console.WriteLine($"    끝 줄: {sel[sel.Length - 1].Trim()}");
            return 0;
        }

        if (args.Length > 1 && int.TryParse(args[1], out var line))
        {
            var pos = 0; var ls = text.Split('\n');
            for (int i = 0; i < line - 1 && i < ls.Length; i++) pos += ls[i].Length + 1;
            var n = OutlineBuilder.FindDeepest(root, pos);
            var path = new List<string>();
            for (var p = n; p != null; p = p.Parent) path.Insert(0, p.Label);
            Console.WriteLine($"--- 커서 {line}행 → {string.Join(" > ", path)}");
        }
        return 0;
    }

    static void Print(List<OutlineNode> nodes, int level, ref int count)
    {
        foreach (var n in nodes)
        {
            count++;
            Console.WriteLine($"{new string(' ', level * 2)}[{n.Kind}/{n.Access}] {n.Label}  ({n.Line + 1}행)");
            Print(n.Children, level + 1, ref count);
        }
    }
}
