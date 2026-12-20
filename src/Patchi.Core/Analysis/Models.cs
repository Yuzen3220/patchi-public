namespace Patchi.Core.Analysis;

/// <summary>최종 판정. 기획서의 3단계 + "처음 보는 파일".</summary>
public enum Verdict
{
    /// <summary>확인된 문제 없음</summary>
    NoKnownIssue,
    /// <summary>처음 보는 파일 (조회 기록이 없어 판단 보류)</summary>
    Unknown,
    /// <summary>주의</summary>
    Caution,
    /// <summary>위험</summary>
    Danger,
}

public enum Severity
{
    Info,
    Caution,
    Danger,
}

/// <summary>판정 근거 하나. Reason 은 캐릭터가 그대로 읽어 줄 수 있는 한국어 문장이다.</summary>
public sealed record Finding(string Code, Severity Severity, string Reason);

public sealed record AnalysisResult(string Subject, Verdict Verdict, IReadOnlyList<Finding> Findings)
{
    public string VerdictLabel => Verdict.ToLabel();
}

public static class VerdictExtensions
{
    public static string ToLabel(this Verdict v) => v switch
    {
        Verdict.Danger => "위험",
        Verdict.Caution => "주의",
        Verdict.Unknown => "처음 보는 파일",
        _ => "확인된 문제 없음",
    };

    /// <summary>근거 목록에서 판정을 낸다. 위험 근거가 하나라도 있으면 위험, 주의가 있으면 주의.</summary>
    internal static Verdict FromFindings(IEnumerable<Finding> findings, Verdict whenClean)
    {
        var list = findings as ICollection<Finding> ?? findings.ToList();
        if (list.Any(f => f.Severity == Severity.Danger)) return Verdict.Danger;
        if (list.Any(f => f.Severity == Severity.Caution)) return Verdict.Caution;
        return whenClean;
    }
}

/// <summary>해시 평판 조회 결과 (중계 서버에서 채운다).</summary>
public enum Reputation
{
    NotChecked,
    NeverSeen,
    Clean,
    Malicious,
}

/// <summary>Defender 검사 결과.</summary>
public enum DefenderResult
{
    NotScanned,
    Clean,
    Threat,
}

/// <summary>파일 분석에 쓰는, 파일 바깥에서 얻은 정보. 모두 선택 사항이다.</summary>
public sealed class FileContext
{
    /// <summary>Zone.Identifier 대체 데이터 스트림 원문 (인터넷 출처 표시).</summary>
    public string? ZoneIdentifier { get; init; }
    /// <summary>디지털 서명 상태. null 이면 확인하지 않음.</summary>
    public bool? HasValidSignature { get; init; }
    public string? SignerName { get; init; }
    public Reputation HashReputation { get; init; } = Reputation.NotChecked;
    public DefenderResult Defender { get; init; } = DefenderResult.NotScanned;
}

/// <summary>URL 분석에 쓰는 외부 정보 (WHOIS/RDAP, 평판 조회). 모두 선택 사항이다.</summary>
public sealed class UrlContext
{
    public int? DomainAgeDays { get; init; }
    public bool? ListedAsMalicious { get; init; }
    public bool? CertificateProblem { get; init; }
}

/// <summary>확장 프로그램이 페이지에서 모은 신호.</summary>
public sealed class PageSignals
{
    public required string Url { get; init; }
    public bool HasPasswordField { get; init; }
    /// <summary>제목, og:site_name, 로고 alt, 큰 제목 등 "이 페이지가 누구인 척하는지" 보여 주는 글자.</summary>
    public string BrandText { get; init; } = "";
}
