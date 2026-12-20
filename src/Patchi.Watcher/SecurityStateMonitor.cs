using System.Diagnostics.Eventing.Reader;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Patchi.Core.Alerts;

namespace Patchi.Watcher;

/// <summary>
/// 보안 상태 감시 (읽기 전용):
/// - Defender 이벤트 로그: 위협 탐지(1116), 실시간 보호 꺼짐(5001), 설정 변경(5007, 검사 예외 추가 포함)
/// - 새 자동 실행 항목 (Run 레지스트리 키)
/// - 새 브라우저 확장 (Chrome·Edge·Whale 기본 프로필)
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SecurityStateMonitor : IDisposable
{
    private const string DefenderLog = "Microsoft-Windows-Windows Defender/Operational";
    private EventLogWatcher? _eventWatcher;
    private Timer? _pollTimer;
    private HashSet<string> _runEntries = [];
    private HashSet<string> _extensions = [];

    public void Start()
    {
        try
        {
            var query = new EventLogQuery(DefenderLog, PathType.LogName, "*[System[(EventID=1116 or EventID=5001 or EventID=5007)]]");
            _eventWatcher = new EventLogWatcher(query);
            _eventWatcher.EventRecordWritten += (_, e) => { if (e.EventRecord is { } rec) OnDefenderEvent(rec); };
            _eventWatcher.Enabled = true;
            Console.WriteLine("Defender 이벤트 감시 중");
        }
        catch (Exception e) when (e is EventLogException or UnauthorizedAccessException)
        {
            Console.WriteLine($"Defender 이벤트 로그를 읽을 수 없음: {e.Message}");
        }

        _runEntries = ReadRunEntries();
        _extensions = ReadBrowserExtensions();
        _pollTimer = new Timer(_ => Poll(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    private static void OnDefenderEvent(EventRecord rec)
    {
        string desc;
        try { desc = rec.FormatDescription() ?? ""; } catch (EventLogException) { desc = ""; }
        var first = desc.Split('\n').FirstOrDefault()?.Trim() ?? "";
        var (verdict, subject, reason) = rec.Id switch
        {
            1116 => ("Danger", "Defender 위협 탐지", "Windows Defender가 위협을 찾았어. " + first),
            5001 => ("Danger", "실시간 보호 꺼짐", "실시간 보호가 꺼졌어! 네가 끈 게 아니라면 악성 프로그램이 끈 걸 수도 있어."),
            _ when desc.Contains("Exclusions", StringComparison.OrdinalIgnoreCase)
                => ("Danger", "검사 예외 추가", "Defender 검사 예외가 바뀌었어. 악성 프로그램이 자기를 숨기려고 자주 하는 짓이야."),
            _ => ("Caution", "Defender 설정 변경", "Defender 설정이 바뀌었어. " + first),
        };
        AlertSink.Write(new Alert(DateTimeOffset.Now, "defender", subject, verdict, [reason]));
    }

    private void Poll()
    {
        var run = ReadRunEntries();
        foreach (var added in run.Except(_runEntries))
            AlertSink.Write(new Alert(DateTimeOffset.Now, "autorun", added, "Caution",
                ["컴퓨터를 켤 때마다 자동으로 실행되는 프로그램이 새로 생겼어. 네가 설치한 게 맞아?"]));
        _runEntries = run;

        var ext = ReadBrowserExtensions();
        foreach (var added in ext.Except(_extensions))
            AlertSink.Write(new Alert(DateTimeOffset.Now, "extension", added, "Caution",
                ["브라우저에 새 확장 프로그램이 설치됐어. 네가 설치한 게 아니면 바로 지워."]));
        _extensions = ext;
    }

    private static HashSet<string> ReadRunEntries()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Run";
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = root.OpenSubKey(path);
                if (key is null) continue;
                foreach (var name in key.GetValueNames())
                    set.Add($"{root.Name}\\{name} = {key.GetValue(name)}");
            }
            catch (System.Security.SecurityException) { }
        }
        return set;
    }

    private static HashSet<string> ReadBrowserExtensions()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var browsers = new Dictionary<string, string>
        {
            ["Chrome"] = Path.Combine(local, @"Google\Chrome\User Data\Default\Extensions"),
            ["Edge"] = Path.Combine(local, @"Microsoft\Edge\User Data\Default\Extensions"),
            ["Whale"] = Path.Combine(local, @"Naver\Naver Whale\User Data\Default\Extensions"),
        };
        foreach (var (name, dir) in browsers)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var id in Directory.EnumerateDirectories(dir)) set.Add($"{name} 확장 {Path.GetFileName(id)}");
        }
        return set;
    }

    public void Dispose()
    {
        _eventWatcher?.Dispose();
        _pollTimer?.Dispose();
    }
}
