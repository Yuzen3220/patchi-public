using System.Text.RegularExpressions;
using Patchi.Core.Analysis;
using Patchi.Core.Manual;

namespace Patchi.Core.Speech;

public sealed record ChatReply(Line Line, EmergencyKind? SuggestManual = null);

/// <summary>
/// 프로토타입용 규칙 기반 채팅. 링크가 있으면 검사하고, 피해 상황이면 비상 매뉴얼을 권한다.
/// 나중에 일상 대화는 LLM 으로 바꾸되, 판정과 매뉴얼은 계속 이 규칙이 낸다.
/// </summary>
public sealed partial class ChatResponder(UrlAnalyzer urls)
{
    private readonly Random _rng = new();

    public ChatResponder() : this(new UrlAnalyzer()) { }

    [GeneratedRegex(@"(https?://[^\s<>""']+|\b(?:[a-z0-9-]+\.)+[a-z]{2,}(?:/[^\s<>""']*)?)", RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();

    private static readonly (string[] Words, EmergencyKind Kind)[] Emergencies =
    [
        (["돈 보냈", "돈을 보냈", "송금했", "입금했", "이체했"], EmergencyKind.MoneyLost),
        (["실행했", "깔았", "설치했", "열어버렸", "열었어"], EmergencyKind.InfostealerExecuted),
        (["입력했", "넣었어", "로그인했"], EmergencyKind.PhishingInfoEntered),
        (["해킹", "털렸", "도용", "누가 로그인"], EmergencyKind.AccountHacked),
        (["바이러스", "감염", "악성코드", "느려졌"], EmergencyKind.MalwareSuspected),
    ];

    public ChatReply Reply(string message, Persona p)
    {
        var m = UrlPattern().Match(message);
        if (m.Success)
            return new(Explainer.Explain(urls.Analyze(m.Value), p));

        foreach (var (words, kind) in Emergencies)
            if (words.Any(message.Contains))
            {
                var manual = EmergencyManuals.Get(kind);
                return new(new($"괜찮아, 같이 수습하자. '{manual.Title}' 매뉴얼을 하나씩 따라가 보자.", Mood.Serious), kind);
            }

        return new(new(p.Say(p.SmallTalk[_rng.Next(p.SmallTalk.Length)]), Mood.Happy));
    }
}
