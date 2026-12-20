using Patchi.Core.Analysis;

namespace Patchi.Core.Speech;

public enum Mood { Normal, Happy, Worried, Serious }

/// <summary>캐릭터 말투. 판정은 바꾸지 않고 문장만 바꾼다.</summary>
public sealed record Persona(string Id, string Name, string Ending, string[] Greetings, string[] Idle, string[] SmallTalk)
{
    public static Persona Girl { get; } = new("girl", "패치", "",
        ["왔어? 오늘도 내가 지켜 줄게!", "안녕! 수상한 거 오면 바로 말해 줄게."],
        ["흐음~ 오늘은 조용하네.", "다운로드 폴더 정리 한 번 할까?", "비밀번호 돌려 쓰면 안 된다?"],
        ["응응, 듣고 있어!", "그렇구나~ 그래도 링크는 나한테 먼저 보여 줘.", "헤헤, 고마워!"]);

    public static Persona Dog { get; } = new("dog", "코코", " 멍!",
        ["주인 왔다! 오늘도 냄새 맡아 줄게", "킁킁, 아직은 수상한 냄새 없어"],
        ["꼬리 흔드는 중", "산책… 아니 검사 가자", "간식 대신 2단계 인증 켜 줘"],
        ["좋아좋아", "링크 생기면 나한테 먼저 줘", "주인 최고"]);

    public static IReadOnlyList<Persona> All { get; } = [Girl, Dog];

    public string Say(string s) => Ending.Length == 0 ? s : s.TrimEnd('.', '!', '?', '~') + Ending;
}

public sealed record Line(string Text, Mood Mood);

public static class Explainer
{
    /// <summary>판정 결과를 캐릭터 대사로 바꾼다. 위험하면 진지한 말투(비상 모드)로 바뀐다.</summary>
    public static Line Explain(AnalysisResult r, Persona p)
    {
        var reasons = r.Findings.Where(f => f.Severity >= Severity.Caution).Select(f => "• " + f.Reason).ToList();
        var infos = r.Findings.Where(f => f.Severity == Severity.Info).Select(f => "• " + f.Reason).ToList();

        switch (r.Verdict)
        {
            case Verdict.Danger:
                // 비상 모드: 말투 장식 없이 진지하게
                return new($"[위험] 잠깐, 멈춰. {r.Subject}\n{string.Join('\n', reasons)}\n열지도, 입력하지도 마.", Mood.Serious);
            case Verdict.Caution:
                return new(p.Say($"[주의] 조금 수상해.\n{string.Join('\n', reasons)}"), Mood.Worried);
            case Verdict.Unknown:
                return new(p.Say($"[처음 보는 파일] 아직 아무도 확인해 준 적 없는 파일이야. 문제가 없다는 뜻은 아니니까, 보낸 사람이 확실할 때만 열어.{(infos.Count > 0 ? "\n" + string.Join('\n', infos) : "")}"), Mood.Worried);
            default:
                return new(p.Say("[확인된 문제 없음] 지금 아는 범위에서는 이상한 점이 없어. 그래도 100% 안전 보장은 아니야!"), Mood.Happy);
        }
    }
}
