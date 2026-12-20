using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Patchi.Core.Rules;

public sealed class Brand
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string[] Keywords { get; init; } = [];
    public string[] Domains { get; init; } = [];
    /// <summary>사칭 여부를 볼 때 비교하는 이름 (예: steamcommunity). live, office 처럼 흔한 단어는 넣지 않는다.</summary>
    public string[] LookalikeTargets { get; init; } = [];
}

/// <summary>rules/rules.json 을 읽은 결과. C# 판정 코어와 브라우저 확장이 같은 파일을 쓴다.</summary>
public sealed class RuleSet
{
    public int Version { get; init; }
    public string[] ExecutableExtensions { get; init; } = [];
    public string[] RiskyExtensions { get; init; } = [];
    public string[] ArchiveExtensions { get; init; } = [];
    public string[] DecoyExtensions { get; init; } = [];
    public string[] Shorteners { get; init; } = [];
    public string[] SuspiciousTlds { get; init; } = [];
    public string[] MultiPartSuffixes { get; init; } = [];
    public Brand[] Brands { get; init; } = [];
    public string[] ClipboardCommandPatterns { get; init; } = [];

    [JsonIgnore]
    public IReadOnlyList<Regex> ClipboardRegexes => _clipboardRegexes ??=
        ClipboardCommandPatterns.Select(p => new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToList();
    private List<Regex>? _clipboardRegexes;

    private static readonly Lazy<RuleSet> _default = new(LoadEmbedded);
    public static RuleSet Default => _default.Value;

    public static RuleSet Parse(string json) =>
        JsonSerializer.Deserialize<RuleSet>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
        ?? throw new InvalidDataException("rules.json 을 읽을 수 없습니다.");

    private static RuleSet LoadEmbedded()
    {
        using var s = typeof(RuleSet).Assembly.GetManifestResourceStream("Patchi.Core.rules.json")
            ?? throw new InvalidOperationException("내장 rules.json 이 없습니다.");
        using var r = new StreamReader(s);
        return Parse(r.ReadToEnd());
    }
}
