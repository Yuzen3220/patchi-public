using System.Globalization;
using System.Net;
using Patchi.Core.Rules;

namespace Patchi.Core.Analysis;

/// <summary>주소 규칙: 사칭 도메인, 퓨니코드, 단축 URL, IP 주소, 신생 도메인 등.</summary>
public sealed class UrlAnalyzer(RuleSet rules)
{
    public UrlAnalyzer() : this(RuleSet.Default) { }

    public AnalysisResult Analyze(string rawUrl, UrlContext? ctx = null)
    {
        var findings = new List<Finding>();
        if (!TryParse(rawUrl, out var uri))
        {
            findings.Add(new("url.invalid", Severity.Caution, "주소 형식이 이상해서 제대로 읽을 수가 없어."));
            return new(rawUrl, Verdict.Caution, findings);
        }

        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
        var registrable = DomainUtil.RegistrableDomain(host, rules);
        var official = FindOfficialBrand(registrable);

        if (IPAddress.TryParse(host.Trim('[', ']'), out _))
            findings.Add(new("url.ip", Severity.Caution, "도메인 이름 대신 숫자 IP 주소로 된 링크야. 정상 서비스는 이렇게 잘 안 해."));

        if (host.Split('.').Any(l => l.StartsWith("xn--", StringComparison.Ordinal)))
            findings.Add(new("url.punycode", Severity.Caution, $"주소에 특수 문자가 섞여 있어. 실제로는 '{SafeUnicode(host)}'처럼 보이게 만든 주소야."));

        if (rules.Shorteners.Contains(registrable) || rules.Shorteners.Contains(host))
            findings.Add(new("url.shortener", Severity.Caution, "단축 URL이라 진짜 도착지가 가려져 있어. 내가 대신 열어 봐야 알 수 있어."));

        if (uri.UserInfo.Length > 0)
            findings.Add(new("url.userinfo", Severity.Danger, $"주소에 '@'가 숨어 있어. 앞부분은 눈속임이고 실제로는 {host}(으)로 가."));

        var tld = registrable.Contains('.') ? registrable[(registrable.LastIndexOf('.') + 1)..] : "";
        if (rules.SuspiciousTlds.Contains(tld))
            findings.Add(new("url.tld", Severity.Caution, $".{tld} 주소는 피싱에 자주 쓰여서 조금 조심해야 해."));

        if (official is null)
        {
            var look = FindLookalike(host, registrable);
            if (look is not null)
                findings.Add(new("url.lookalike", Severity.Danger, $"{look.Name} 공식 주소가 아닌데 {look.Name}처럼 보이게 만든 주소야 ({registrable})."));
        }

        if (uri.Scheme == Uri.UriSchemeHttp && official is null)
            findings.Add(new("url.http", Severity.Info, "암호화(HTTPS)가 안 된 주소야. 여기에 비밀번호는 넣지 마."));

        if (ctx?.ListedAsMalicious == true)
            findings.Add(new("url.listed", Severity.Danger, "위험 사이트 목록에 이미 올라가 있는 주소야."));
        if (ctx?.DomainAgeDays is int age && age < 30 && official is null)
            findings.Add(new("url.young", age < 7 ? Severity.Danger : Severity.Caution, $"이 사이트 만든 지 {age}일밖에 안 됐어."));
        if (ctx?.CertificateProblem == true)
            findings.Add(new("url.cert", Severity.Caution, "HTTPS 인증서에 문제가 있어."));

        return new(uri.ToString(), VerdictExtensions.FromFindings(findings, Verdict.NoKnownIssue), findings);
    }

    /// <summary>도메인이 어떤 브랜드의 공식 도메인(또는 그 하위 도메인)이면 그 브랜드를 돌려준다.</summary>
    public Brand? FindOfficialBrand(string registrableDomain) =>
        rules.Brands.FirstOrDefault(b => b.Domains.Contains(registrableDomain));

    private Brand? FindLookalike(string host, string registrable)
    {
        var label = DomainUtil.FirstLabel(registrable);
        var normalized = DomainUtil.NormalizeHomoglyphs(label);
        var hostLabels = host.Split('.');

        foreach (var brand in rules.Brands)
        {
            foreach (var target in brand.LookalikeTargets)
            {
                // rnicrosoft.com, g00gle.com 같은 눈속임 철자
                if (normalized == target && label != target) return brand;
                // steamcommunlty.com, gooogle.com 같은 오타 도메인
                var maxDistance = target.Length >= 8 ? 2 : 1;
                if (label.Length >= 6 && DomainUtil.Levenshtein(label, target) is var d && d > 0 && d <= maxDistance) return brand;
                // naver-login.xyz, steamcommunity-gift.com 처럼 브랜드 이름에 단어를 붙인 경우
                if (label != target && label.Contains(target, StringComparison.Ordinal) && label.Contains('-'))
                    return brand;
                // naver.com.login-check.xyz 처럼 하위 도메인에 브랜드 이름을 넣은 경우
                if (hostLabels.Length > 2 && hostLabels[..^2].Contains(target)) return brand;
            }
        }
        return null;
    }

    private static bool TryParse(string raw, out Uri uri)
    {
        raw = raw.Trim();
        if (!raw.Contains("://", StringComparison.Ordinal)) raw = "http://" + raw;
        return Uri.TryCreate(raw, UriKind.Absolute, out uri!)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && uri.Host.Length > 0;
    }

    private static string SafeUnicode(string host)
    {
        try { return new IdnMapping().GetUnicode(host); }
        catch (ArgumentException) { return host; }
    }
}

public static class DomainUtil
{
    /// <summary>등록 가능한 도메인 (예: login.naver.com → naver.com, a.b.co.kr → b.co.kr). 간이 구현이다.</summary>
    public static string RegistrableDomain(string host, RuleSet rules)
    {
        host = host.ToLowerInvariant().TrimEnd('.');
        if (IPAddress.TryParse(host.Trim('[', ']'), out _)) return host;
        var labels = host.Split('.');
        if (labels.Length <= 2) return host;
        var lastTwo = string.Join('.', labels[^2..]);
        var take = rules.MultiPartSuffixes.Contains(lastTwo) ? 3 : 2;
        return string.Join('.', labels[^Math.Min(take, labels.Length)..]);
    }

    public static string FirstLabel(string domain)
    {
        var i = domain.IndexOf('.');
        return i < 0 ? domain : domain[..i];
    }

    /// <summary>눈속임 철자를 원래 글자로 되돌린다 (0→o, 1→l, rn→m, vv→w).</summary>
    public static string NormalizeHomoglyphs(string s) =>
        s.Replace("rn", "m").Replace("vv", "w").Replace('0', 'o').Replace('1', 'l').Replace('3', 'e').Replace('5', 's');

    public static int Levenshtein(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
