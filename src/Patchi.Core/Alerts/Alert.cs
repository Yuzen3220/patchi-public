using System.Text.Json;

namespace Patchi.Core.Alerts;

/// <summary>감시 프로그램이 쓰고 캐릭터 앱이 읽는 알림 한 건.</summary>
public sealed record Alert(DateTimeOffset Time, string Source, string Subject, string Verdict, string[] Reasons);

/// <summary>
/// 알림 파일: %LOCALAPPDATA%/Patchi/alerts.jsonl (한 줄에 하나).
/// TODO: 이름 있는 파이프 + 메시지 검증으로 바꾸기 (기획서 '확장과 감시 프로그램 사이 통신 검증').
/// </summary>
public static class AlertFile
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Patchi");
    public static string FilePath => Path.Combine(Dir, "alerts.jsonl");

    public static string Serialize(Alert a) => JsonSerializer.Serialize(a);

    public static Alert? TryParse(string line)
    {
        try { return JsonSerializer.Deserialize<Alert>(line); }
        catch (JsonException) { return null; }
    }

    /// <summary>offset 이후에 추가된 알림을 읽는다. 파일이 줄었으면(새로 만들어졌으면) 처음부터 읽는다.</summary>
    public static (List<Alert> Alerts, long NewOffset) ReadSince(long offset)
    {
        var result = new List<Alert>();
        var path = FilePath;
        if (!File.Exists(path)) return (result, 0);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (fs.Length < offset) offset = 0;
        fs.Seek(offset, SeekOrigin.Begin);
        using var reader = new StreamReader(fs);
        var text = reader.ReadToEnd();
        var lastNewline = text.LastIndexOf('\n');
        if (lastNewline < 0) return (result, offset);
        foreach (var line in text[..lastNewline].Split('\n', StringSplitOptions.RemoveEmptyEntries))
            if (TryParse(line) is { } a) result.Add(a);
        return (result, offset + System.Text.Encoding.UTF8.GetByteCount(text[..(lastNewline + 1)]));
    }
}
