using System.Collections.Concurrent;
using Patchi.Core.Analysis;

namespace Patchi.Watcher;

/// <summary>다운로드·바탕화면·메신저 수신 폴더에 새로 생긴 파일을 검사한다.</summary>
public sealed class FolderWatcher : IDisposable
{
    private static readonly string[] Ignored = [".crdownload", ".part", ".tmp", ".download", ".partial"];
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly ConcurrentDictionary<string, DateTime> _recent = new(StringComparer.OrdinalIgnoreCase);
    private readonly FileAnalyzer _analyzer = new();

    public static IEnumerable<string> DefaultFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        yield return Path.Combine(home, "Downloads");
        yield return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        yield return Path.Combine(docs, "카카오톡 받은 파일");
        yield return Path.Combine(docs, "KakaoTalk Downloads");
    }

    public void Start(IEnumerable<string> folders)
    {
        foreach (var dir in folders.Where(Directory.Exists).Distinct())
        {
            var w = new FileSystemWatcher(dir) { IncludeSubdirectories = false, EnableRaisingEvents = true };
            w.Created += (_, e) => Queue(e.FullPath);
            w.Renamed += (_, e) => Queue(e.FullPath); // 브라우저는 .crdownload 를 마지막에 이름만 바꾼다
            _watchers.Add(w);
            Console.WriteLine($"감시 중: {dir}");
        }
    }

    private void Queue(string path)
    {
        if (Ignored.Any(x => path.EndsWith(x, StringComparison.OrdinalIgnoreCase))) return;
        if (Path.GetFileName(path).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) return;
        // 같은 파일 이벤트가 연달아 오면 한 번만
        var now = DateTime.UtcNow;
        if (_recent.TryGetValue(path, out var last) && now - last < TimeSpan.FromSeconds(10)) return;
        _recent[path] = now;
        _ = Task.Run(() => InspectAsync(path));
    }

    public async Task InspectAsync(string path)
    {
        if (!await WaitUntilStableAsync(path)) return;
        try
        {
            var ctx = WindowsChecks.Collect(path);
            var result = _analyzer.AnalyzeFile(path, ctx);
            if (result.Verdict != Verdict.NoKnownIssue)
                AlertSink.Write("folder", result with { Subject = path });
            else
                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] 문제 없음 · {path}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"검사 실패 ({e.Message}): {path}");
        }
    }

    /// <summary>파일 크기가 2초 동안 변하지 않고 열 수 있을 때까지 기다린다 (최대 60초).</summary>
    private static async Task<bool> WaitUntilStableAsync(string path)
    {
        long lastSize = -1;
        for (var i = 0; i < 30; i++)
        {
            await Task.Delay(2000);
            if (!File.Exists(path)) return false;
            long size;
            try { size = new FileInfo(path).Length; } catch (IOException) { continue; }
            if (size == lastSize)
            {
                try { using var _ = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return true; }
                catch (IOException) { }
            }
            lastSize = size;
        }
        return false;
    }

    public void Dispose()
    {
        foreach (var w in _watchers) w.Dispose();
    }
}
