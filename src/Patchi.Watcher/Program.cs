using Patchi.Watcher;

// 사용법:
//   PatchiWatcher                 기본 폴더(다운로드·바탕화면·카카오톡 받은 파일) 감시
//   PatchiWatcher <폴더> ...       지정한 폴더 감시
//   PatchiWatcher --scan <파일>    파일 하나만 검사하고 종료
Console.OutputEncoding = System.Text.Encoding.UTF8;

if (args.Length == 2 && args[0] == "--scan")
{
    await new FolderWatcher().InspectAsync(Path.GetFullPath(args[1]));
    return;
}

var folders = args.Length > 0 ? args.Select(Path.GetFullPath) : FolderWatcher.DefaultFolders();
using var watcher = new FolderWatcher();
watcher.Start(folders);

IDisposable? state = null;
if (OperatingSystem.IsWindows())
{
    var monitor = new SecurityStateMonitor();
    monitor.Start();
    state = monitor;
}
else
{
    Console.WriteLine("Windows 가 아니라서 Defender·자동 실행·확장 감시는 꺼져 있습니다.");
}

Console.WriteLine($"알림 파일: {AlertSink.FilePath}");
Console.WriteLine("Ctrl+C 로 종료");
var done = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; done.TrySetResult(); };
await done.Task;
state?.Dispose();
