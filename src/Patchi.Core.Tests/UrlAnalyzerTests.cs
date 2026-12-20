using Patchi.Core.Analysis;
using Xunit;

namespace Patchi.Core.Tests;

public class UrlAnalyzerTests
{
    private readonly UrlAnalyzer _a = new();

    [Theory]
    [InlineData("https://www.naver.com")]
    [InlineData("https://nid.naver.com/nidlogin.login")]
    [InlineData("https://store.steampowered.com/app/730")]
    [InlineData("https://steamcommunity.com/id/someone")]
    [InlineData("https://accounts.google.com/signin")]
    [InlineData("https://www.youtube.com/watch?v=abc")]
    [InlineData("https://login.microsoftonline.com")]
    [InlineData("https://github.com/godotengine/godot")]
    [InlineData("https://live-stream-example.com")]
    [InlineData("https://www.never.com")]
    [InlineData("https://www.epost.go.kr")]
    public void Legit_sites_have_no_danger(string url) =>
        Assert.NotEqual(Verdict.Danger, _a.Analyze(url).Verdict);

    [Theory]
    [InlineData("https://steamcommunlty.com/gift/123", "url.lookalike")]
    [InlineData("https://steamcommunity-gift.com/redeem", "url.lookalike")]
    [InlineData("http://naver-login.xyz/", "url.lookalike")]
    [InlineData("https://rnicrosoft.com/login", "url.lookalike")]
    [InlineData("https://g00gle.com", "url.lookalike")]
    [InlineData("https://naver.com.secure-check.top/login", "url.lookalike")]
    [InlineData("https://www.naver.com@evil.example/", "url.userinfo")]
    public void Impersonation_is_danger(string url, string code)
    {
        var r = _a.Analyze(url);
        Assert.Equal(Verdict.Danger, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == code);
    }

    [Theory]
    [InlineData("https://bit.ly/3abcdEF", "url.shortener")]
    [InlineData("http://192.168.0.10/login", "url.ip")]
    [InlineData("https://xn--80ak6aa92e.com", "url.punycode")]
    [InlineData("https://free-gift.xyz", "url.tld")]
    public void Suspicious_shapes_are_caution(string url, string code)
    {
        var r = _a.Analyze(url);
        Assert.Equal(Verdict.Caution, r.Verdict);
        Assert.Contains(r.Findings, f => f.Code == code);
    }

    [Fact]
    public void Young_domain_from_reputation_is_flagged()
    {
        var r = _a.Analyze("https://some-random-shop.com", new UrlContext { DomainAgeDays = 2 });
        Assert.Equal(Verdict.Danger, r.Verdict);
        Assert.Contains("2일", r.Findings.Single(f => f.Code == "url.young").Reason);
    }

    [Fact]
    public void Young_official_domain_is_not_flagged() =>
        Assert.Equal(Verdict.NoKnownIssue, _a.Analyze("https://naver.com", new UrlContext { DomainAgeDays = 1 }).Verdict);

    [Theory]
    [InlineData("a.b.naver.com", "naver.com")]
    [InlineData("www.epost.go.kr", "epost.go.kr")]
    [InlineData("shop.example.co.kr", "example.co.kr")]
    [InlineData("localhost", "localhost")]
    public void Registrable_domain(string host, string expected) =>
        Assert.Equal(expected, DomainUtil.RegistrableDomain(host, Rules.RuleSet.Default));
}
