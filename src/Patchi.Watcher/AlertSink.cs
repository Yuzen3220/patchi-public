using Patchi.Core.Alerts;
using Patchi.Core.Analysis;

namespace Patchi.Watcher;

/// <summary>알림을 파일(캐릭터 앱이 읽음)과 콘솔에 쓴다.</summary>
public static class AlertSink
{
    public static string FilePath => AlertFile.FilePath;
    private static readonly object Gate = new();

    public static void Write(string source, AnalysisResult r) =>
        Write(new Alert(DateTimeOffset.Now, source, r.Subject, r.Verdict.ToString(),
            r.Findings.Where(f => f.Severity >= Severity.Caution || r.Verdict == Verdict.Unknown).Select(f => f.Reason).ToArray()));

    public static void Write(Alert a)
    {
        var json = AlertFile.Serialize(a);
        lock (Gate)
        {
            Directory.CreateDirectory(AlertFile.Dir);
            File.AppendAllText(FilePath, json + "\n");
        }
        var color = a.Verdict switch { "Danger" => ConsoleColor.Red, "Caution" => ConsoleColor.Yellow, "Unknown" => ConsoleColor.Cyan, _ => ConsoleColor.Gray };
        var old = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine($"[{a.Time:HH:mm:ss}] {a.Source} · {a.Verdict} · {a.Subject}");
        foreach (var reason in a.Reasons) Console.WriteLine("    " + reason);
        Console.ForegroundColor = old;
    }
}
