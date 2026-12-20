using Patchi.Core.Rules;

namespace Patchi.Core.Analysis;

/// <summary>페이지 규칙: 사칭 로그인 페이지, 클립보드 명령어 주입(가짜 인증 화면).</summary>
public sealed class PageAnalyzer(RuleSet rules)
{
    public PageAnalyzer() : this(RuleSet.Default) { }

    public AnalysisResult AnalyzeLoginPage(PageSignals page)
    {
        var url = new UrlAnalyzer(rules);
        var result = url.Analyze(page.Url);
        var findings = result.Findings.ToList();

        if (page.HasPasswordField && Uri.TryCreate(page.Url, UriKind.Absolute, out var uri))
        {
            var registrable = DomainUtil.RegistrableDomain(uri.IdnHost, rules);
            var text = page.BrandText.ToLowerInvariant();
            var claimed = rules.Brands.FirstOrDefault(b => b.Keywords.Any(k => text.Contains(k.ToLowerInvariant(), StringComparison.Ordinal)));
            if (claimed is not null && !claimed.Domains.Contains(registrable))
                findings.Add(new("page.impersonation", Severity.Danger,
                    $"화면은 {claimed.Name} 로그인처럼 생겼는데 주소는 {claimed.Name} 공식 주소가 아니야 ({registrable}). 비밀번호 넣지 마!"));
        }

        return new(page.Url, VerdictExtensions.FromFindings(findings, Verdict.NoKnownIssue), findings);
    }

    /// <summary>페이지가 클립보드에 넣은 글자를 검사한다 ("Win+R 누르고 Ctrl+V" 공격).</summary>
    public AnalysisResult AnalyzeClipboard(string text)
    {
        var findings = new List<Finding>();
        var hit = rules.ClipboardRegexes.FirstOrDefault(r => r.IsMatch(text));
        if (hit is not null)
            findings.Add(new("clipboard.command", Severity.Danger,
                "웹페이지가 몰래 클립보드에 명령어를 넣었어. 'Win+R 누르고 붙여넣기' 하라는 화면은 전부 가짜야. 절대 붙여 넣지 마!"));
        return new("클립보드", VerdictExtensions.FromFindings(findings, Verdict.NoKnownIssue), findings);
    }
}
