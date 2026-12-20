using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Patchi.Core.Analysis;

namespace Patchi.Watcher;

/// <summary>Windows 에서만 되는 정보 수집: 인터넷 출처 표시, 서명, Defender 검사, 해시.</summary>
public static class WindowsChecks
{
    public static FileContext Collect(string path)
    {
        if (!OperatingSystem.IsWindows()) return new FileContext();
        var (signed, signer) = CheckSignature(path);
        return new FileContext
        {
            ZoneIdentifier = ReadZoneIdentifier(path),
            HasValidSignature = signed,
            SignerName = signer,
            Defender = ScanWithDefender(path),
            HashReputation = Reputation.NotChecked, // TODO: 중계 서버에 Sha256(path) 조회
        };
    }

    [SupportedOSPlatform("windows")]
    private static string? ReadZoneIdentifier(string path)
    {
        try { return File.ReadAllText(path + ":Zone.Identifier"); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// 프로토타입: 서명 인증서를 꺼내 체인만 검증한다. 파일 해시와 서명의 일치는 확인하지 않는다.
    /// TODO: WinVerifyTrust 로 교체.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static (bool? Signed, string? Signer) CheckSignature(string path)
    {
        try
        {
#pragma warning disable SYSLIB0057 // 프로토타입: 서명된 파일에서 인증서 꺼내기
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            return (chain.Build(cert), cert.GetNameInfo(X509NameType.SimpleName, false));
        }
        catch (CryptographicException)
        {
            return (false, null); // 서명 없음
        }
    }

    /// <summary>MpCmdRun 으로 파일 하나를 검사한다. 종료 코드 0 = 위협 없음, 2 = 위협 발견.</summary>
    [SupportedOSPlatform("windows")]
    private static DefenderResult ScanWithDefender(string path)
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Windows Defender", "MpCmdRun.exe");
        if (!File.Exists(exe)) return DefenderResult.NotScanned;
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var a in new[] { "-Scan", "-ScanType", "3", "-File", path, "-DisableRemediation" }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(60_000)) { p.Kill(); return DefenderResult.NotScanned; }
            return p.ExitCode switch { 0 => DefenderResult.Clean, 2 => DefenderResult.Threat, _ => DefenderResult.NotScanned };
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return DefenderResult.NotScanned;
        }
    }

    public static string Sha256(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }
}
