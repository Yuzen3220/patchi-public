using System.IO.Compression;
using System.Text;
using Patchi.Core.Analysis;
using Xunit;

namespace Patchi.Core.Tests;

public class FileAnalyzerTests
{
    private readonly FileAnalyzer _a = new();
    private static readonly byte[] Pe = [(byte)'M', (byte)'Z', 0x90, 0, 3, 0, 0, 0];
    private static readonly byte[] Pdf = "%PDF-1.7\n"u8.ToArray();
    private static readonly byte[] Lnk = [0x4C, 0, 0, 0, 0x01, 0x14, 0x02, 0, 0, 0, 0, 0];

    private AnalysisResult Run(string name, byte[] bytes, FileContext? ctx = null) =>
        _a.Analyze(name, new MemoryStream(bytes), ctx);

    [Fact]
    public void Double_extension_is_danger()
    {
        var r = Run("과제.pdf.exe", Pe);
        Assert.Equal(Verdict.Danger, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == "file.double_ext");
    }

    [Fact]
    public void Wedding_invitation_lnk_is_danger() =>
        Assert.Equal(Verdict.Danger, Run("청첩장.pdf.lnk", Lnk).Verdict);

    [Fact]
    public void Exe_disguised_as_pdf_is_danger()
    {
        var r = Run("견적서.pdf", Pe);
        Assert.Equal(Verdict.Danger, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == "file.disguised_exe");
    }

    [Fact]
    public void Real_pdf_is_fine() => Assert.Equal(Verdict.NoKnownIssue, Run("보고서.pdf", Pdf).Verdict);

    [Fact]
    public void Unsigned_unknown_exe_is_first_seen()
    {
        var r = Run("cheat.exe", Pe, new FileContext { HasValidSignature = false, HashReputation = Reputation.NeverSeen });
        Assert.Equal(Verdict.Unknown, r.Verdict);
        Assert.Equal("처음 보는 파일", r.VerdictLabel);
    }

    [Fact]
    public void Signed_installer_passes_quietly() =>
        Assert.Equal(Verdict.NoKnownIssue,
            Run("GodotSetup.exe", Pe, new FileContext { HasValidSignature = true, SignerName = "Godot Foundation" }).Verdict);

    [Fact]
    public void Defender_threat_is_danger() =>
        Assert.Equal(Verdict.Danger, Run("tool.exe", Pe, new FileContext { Defender = DefenderResult.Threat }).Verdict);

    [Fact]
    public void Zip_with_exe_inside_is_caution()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var w = new StreamWriter(zip.CreateEntry("readme.txt").Open())) w.Write("hi");
            using (var s = zip.CreateEntry("free_hack/hack.exe").Open()) s.Write(Pe);
        }
        var r = Run("무료핵.zip", ms.ToArray());
        Assert.Equal(Verdict.Caution, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == "archive.contains_exe" && f.Reason.Contains("hack.exe"));
    }

    [Fact]
    public void Encrypted_zip_is_detected()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            using (var w = new StreamWriter(zip.CreateEntry("a.txt").Open())) w.Write("hello");
        var bytes = ms.ToArray();
        // 중앙 디렉터리 항목의 일반 목적 플래그 비트 0(암호화)을 켠다
        for (var i = 0; i < bytes.Length - 4; i++)
            if (bytes[i] == 0x50 && bytes[i + 1] == 0x4b && bytes[i + 2] == 0x01 && bytes[i + 3] == 0x02) bytes[i + 8] |= 1;
        var r = Run("비번은1234.zip", bytes);
        Assert.Contains(r.Findings, f => f.Code == "archive.encrypted");
    }

    [Fact]
    public void Plain_zip_is_fine()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            using (var w = new StreamWriter(zip.CreateEntry("photo.jpg").Open())) w.Write("x");
        Assert.Equal(Verdict.NoKnownIssue, Run("사진.zip", ms.ToArray()).Verdict);
    }

    [Fact]
    public void Zone_identifier_origin_is_checked()
    {
        var zone = "[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://discord.com/\r\nHostUrl=https://steamcommunlty.com/files/gift.zip\r\n";
        var info = FileAnalyzer.ParseZone(zone);
        Assert.Equal(3, info!.ZoneId);
        var r = Run("gift.pdf", Pdf, new FileContext { ZoneIdentifier = zone });
        Assert.Equal(Verdict.Danger, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == "origin.url.lookalike");
    }

    [Fact]
    public void Empty_file_does_not_crash() =>
        Assert.Equal(Verdict.NoKnownIssue, Run("empty.txt", []).Verdict);

    [Fact]
    public void Corrupt_zip_is_caution() =>
        Assert.Equal(Verdict.Caution, Run("broken.zip", Encoding.ASCII.GetBytes("PK\x03\x04garbage")).Verdict);
}
