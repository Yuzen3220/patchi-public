using System.Buffers.Binary;
using Patchi.Core.Rules;

namespace Patchi.Core.Analysis;

/// <summary>
/// 파일 정적 분석: 형식, 이중 확장자, 확장자와 실제 형식 불일치, 압축 파일 내용, 인터넷 출처 표시.
/// 서명 확인·Defender 검사·해시 조회는 Windows 쪽(감시 프로그램)이 FileContext 로 넘겨준다.
/// </summary>
public sealed class FileAnalyzer(RuleSet rules)
{
    public FileAnalyzer() : this(RuleSet.Default) { }

    /// <summary>이 크기를 넘는 실행 파일은 검사 회피용일 수 있다.</summary>
    public const long HugeExecutableBytes = 300L * 1024 * 1024;
    private const int MaxZipCentralDirectoryBytes = 8 * 1024 * 1024;

    public AnalysisResult AnalyzeFile(string path, FileContext? ctx = null)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Analyze(Path.GetFileName(path), fs, ctx);
    }

    public AnalysisResult Analyze(string fileName, Stream content, FileContext? ctx = null)
    {
        ctx ??= new FileContext();
        var findings = new List<Finding>();
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var isExecutable = rules.ExecutableExtensions.Contains(ext);
        var isRisky = rules.RiskyExtensions.Contains(ext);

        // 1. 이중 확장자: 과제.pdf.exe
        var inner = Path.GetExtension(Path.GetFileNameWithoutExtension(fileName)).ToLowerInvariant();
        if ((isExecutable || isRisky) && rules.DecoyExtensions.Contains(inner))
            findings.Add(new("file.double_ext", Severity.Danger, $"'{fileName}'은(는) {inner} 문서인 척하지만 실제로는 {ext} 파일이야. 열면 프로그램이 실행돼."));
        else if (isExecutable)
            findings.Add(new("file.executable", Severity.Info, $"{ext} 파일은 열면 프로그램이 바로 실행돼."));
        else if (isRisky)
            findings.Add(new("file.risky_type", Severity.Caution, $"{ext} 파일은 악성코드가 자주 숨는 형식이야."));

        // 2. 실제 형식 확인 (매직 바이트)
        var header = ReadHeader(content, 16);
        var actual = DetectFormat(header);
        if (actual == FileFormat.WindowsExecutable && !isExecutable && ext is not (".sys" or ".ocx" or ".efi"))
            findings.Add(new("file.disguised_exe", Severity.Danger, $"확장자는 {(ext.Length > 0 ? ext : "없음")}인데 속은 실행 파일이야."));
        else if (actual == FileFormat.Shortcut && ext != ".lnk")
            findings.Add(new("file.disguised_lnk", Severity.Danger, "속은 바로가기(.lnk) 파일이야. 문서인 척하는 경우가 많아."));
        else if (ext == ".pdf" && header.Length >= 4 && actual != FileFormat.Pdf)
            findings.Add(new("file.mismatch", Severity.Caution, "PDF라고 되어 있는데 실제 내용은 PDF가 아니야."));

        // 3. 압축 파일 안 보기
        if (actual == FileFormat.Zip && (rules.ArchiveExtensions.Contains(ext) || ext.Length == 0))
            InspectZip(content, findings);
        else if (actual is FileFormat.Rar or FileFormat.SevenZip)
            findings.Add(new("archive.unsupported", Severity.Info, "이 압축 형식은 아직 안을 들여다볼 수 없어."));

        // 4. 크기
        if ((isExecutable || isRisky) && SafeLength(content) > HugeExecutableBytes && ctx.HasValidSignature != true)
            findings.Add(new("file.huge", Severity.Caution, "서명 없는 실행 파일인데 크기가 비정상적으로 커. 검사를 피하려고 부풀린 걸 수 있어."));

        // 5. 인터넷 출처 표시 (Zone.Identifier)
        if (ctx.ZoneIdentifier is { } zone && ParseZone(zone) is { } origin)
        {
            if (origin.HostUrl is { } host)
            {
                var url = new UrlAnalyzer(rules).Analyze(host);
                foreach (var f in url.Findings.Where(f => f.Severity >= Severity.Caution))
                    findings.Add(f with { Code = "origin." + f.Code, Reason = "받은 곳 주소: " + f.Reason });
            }
        }

        // 6. Windows 쪽에서 넘겨준 정보
        if (isExecutable || isRisky)
        {
            if (ctx.HasValidSignature == false)
                findings.Add(new("sign.none", Severity.Info, "만든 사람을 확인할 수 있는 서명이 없어."));
        }
        if (ctx.Defender == DefenderResult.Threat)
            findings.Add(new("defender.threat", Severity.Danger, "Windows Defender가 이 파일을 위협으로 판단했어."));
        if (ctx.HashReputation == Reputation.Malicious)
            findings.Add(new("hash.malicious", Severity.Danger, "다른 검사 엔진들에서 이미 악성으로 알려진 파일이야."));

        // 판정: 문제가 없더라도 아무도 확인해 준 적 없는 실행 파일은 "처음 보는 파일"
        var vouched = ctx.HasValidSignature == true || ctx.HashReputation == Reputation.Clean;
        var whenClean = (isExecutable || isRisky) && !vouched ? Verdict.Unknown : Verdict.NoKnownIssue;
        var verdict = VerdictExtensions.FromFindings(findings, whenClean);
        return new(fileName, verdict, findings);
    }

    private void InspectZip(Stream s, List<Finding> findings)
    {
        var entries = ReadZipEntries(s);
        if (entries is null)
        {
            findings.Add(new("archive.unreadable", Severity.Caution, "압축 파일 구조가 깨져 있어서 안을 볼 수가 없어."));
            return;
        }
        if (entries.Any(e => e.Encrypted))
            findings.Add(new("archive.encrypted", Severity.Caution, "비밀번호가 걸린 압축 파일이야. 검사를 피하려고 이렇게 보내는 경우가 많아."));

        var bad = entries
            .Select(e => e.Name)
            .Where(n => !n.EndsWith('/'))
            .Where(n => rules.ExecutableExtensions.Contains(Path.GetExtension(n).ToLowerInvariant())
                     || rules.RiskyExtensions.Contains(Path.GetExtension(n).ToLowerInvariant()))
            .Take(3)
            .ToList();
        if (bad.Count > 0)
            findings.Add(new("archive.contains_exe", Severity.Caution, $"압축 안에 실행되는 파일이 들어 있어: {string.Join(", ", bad.Select(Path.GetFileName))}"));
    }

    internal sealed record ZipEntry(string Name, bool Encrypted);

    /// <summary>ZIP 중앙 디렉터리를 직접 읽는다 (암호화 플래그를 보기 위해).</summary>
    internal static List<ZipEntry>? ReadZipEntries(Stream s)
    {
        if (!s.CanSeek) return null;
        var len = s.Length;
        if (len < 22) return null;
        // EOCD 는 파일 끝 22 + 최대 65535(주석) 바이트 안에 있다
        var tailLen = (int)Math.Min(len, 22 + 65535);
        var tail = new byte[tailLen];
        s.Seek(len - tailLen, SeekOrigin.Begin);
        s.ReadExactly(tail);
        var eocd = -1;
        for (var i = tailLen - 22; i >= 0; i--)
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i)) == 0x06054b50) { eocd = i; break; }
        if (eocd < 0) return null;

        var count = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(eocd + 10));
        var cdSize = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(eocd + 12));
        var cdOffset = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(eocd + 16));
        if (cdSize > MaxZipCentralDirectoryBytes || cdOffset + (long)cdSize > len) return null;

        var cd = new byte[cdSize];
        s.Seek(cdOffset, SeekOrigin.Begin);
        s.ReadExactly(cd);

        var result = new List<ZipEntry>();
        var p = 0;
        for (var n = 0; n < count && p + 46 <= cd.Length; n++)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(cd.AsSpan(p)) != 0x02014b50) return null;
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 8));
            var nameLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 28));
            var extraLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 30));
            var commentLen = BinaryPrimitives.ReadUInt16LittleEndian(cd.AsSpan(p + 32));
            if (p + 46 + nameLen > cd.Length) return null;
            // 비트 11 이 켜져 있으면 UTF-8, 아니면 보통 한국어 Windows 에서는 CP949 지만 여기선 이름의 확장자만 보면 된다
            var name = System.Text.Encoding.UTF8.GetString(cd, p + 46, nameLen);
            result.Add(new(name, (flags & 0x1) != 0));
            p += 46 + nameLen + extraLen + commentLen;
        }
        return result;
    }

    public enum FileFormat { Unknown, WindowsExecutable, Pdf, Zip, Rar, SevenZip, Shortcut, Ole }

    public static FileFormat DetectFormat(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 2 && h[0] == 'M' && h[1] == 'Z') return FileFormat.WindowsExecutable;
        if (h.StartsWith("%PDF"u8)) return FileFormat.Pdf;
        if (h.StartsWith("PK\x03\x04"u8) || h.StartsWith("PK\x05\x06"u8)) return FileFormat.Zip;
        if (h.StartsWith("Rar!"u8)) return FileFormat.Rar;
        if (h.StartsWith(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C })) return FileFormat.SevenZip;
        if (h.StartsWith(new byte[] { 0x4C, 0x00, 0x00, 0x00, 0x01, 0x14, 0x02, 0x00 })) return FileFormat.Shortcut;
        if (h.StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 })) return FileFormat.Ole;
        return FileFormat.Unknown;
    }

    public sealed record ZoneInfo(int ZoneId, string? HostUrl, string? ReferrerUrl);

    /// <summary>Zone.Identifier 원문을 읽는다. ZoneId 3 = 인터넷.</summary>
    public static ZoneInfo? ParseZone(string text)
    {
        int zone = -1; string? host = null, referrer = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq]; var value = line[(eq + 1)..];
            if (key.Equals("ZoneId", StringComparison.OrdinalIgnoreCase)) int.TryParse(value, out zone);
            else if (key.Equals("HostUrl", StringComparison.OrdinalIgnoreCase)) host = value;
            else if (key.Equals("ReferrerUrl", StringComparison.OrdinalIgnoreCase)) referrer = value;
        }
        return zone < 0 && host is null ? null : new(zone, host, referrer);
    }

    private static byte[] ReadHeader(Stream s, int n)
    {
        if (s.CanSeek) s.Seek(0, SeekOrigin.Begin);
        var buf = new byte[n];
        var read = s.ReadAtLeast(buf, n, throwOnEndOfStream: false);
        return buf[..read];
    }

    private static long SafeLength(Stream s) => s.CanSeek ? s.Length : 0;
}
