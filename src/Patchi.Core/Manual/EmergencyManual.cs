namespace Patchi.Core.Manual;

public enum EmergencyKind
{
    AccountHacked,
    MalwareSuspected,
    InfostealerExecuted,
    PhishingInfoEntered,
    MoneyLost,
}

public sealed record ManualStep(string Title, string Detail);

public sealed record EmergencyManual(EmergencyKind Kind, string Title, IReadOnlyList<ManualStep> Steps, string Source);

/// <summary>
/// 비상 매뉴얼. LLM 이 만들지 않는 고정 스크립트다.
/// TODO(출시 전): KISA 보호나라·경찰청 공식 가이드와 문장 단위로 대조해 검증하고 Source 에 문서명을 적는다.
/// </summary>
public static class EmergencyManuals
{
    private const string Kisa = "KISA 보호나라 (boho.or.kr) · 상담 118";
    private const string Police = "경찰청 사이버범죄 신고시스템 (ecrm.police.go.kr) · 신고 112";

    public static IReadOnlyList<EmergencyManual> All { get; } =
    [
        new(EmergencyKind.AccountHacked, "계정이 해킹당했어",
        [
            new("다른 기기에서 비밀번호 바꾸기", "이 PC가 감염됐을 수 있으니 휴대폰이나 다른 기기에서 바꿔."),
            new("모든 기기 로그아웃", "계정 보안 설정에서 '모든 기기에서 로그아웃'을 눌러."),
            new("2단계 인증 켜기", "문자보다 인증 앱 방식이 더 안전해."),
            new("같은 비밀번호 쓴 사이트도 바꾸기", "공격자는 같은 비밀번호를 다른 사이트에도 넣어 봐."),
            new("지인에게 알리기", "내 계정으로 이상한 메시지나 링크가 가면 누르지 말라고 알려 줘."),
        ], Kisa),
        new(EmergencyKind.MalwareSuspected, "악성코드에 감염된 것 같아",
        [
            new("인터넷 연결 끊기", "와이파이를 끄거나 랜선을 뽑아. 정보가 더 나가는 걸 막을 수 있어."),
            new("Defender 전체 검사", "Windows 보안 → 바이러스 및 위협 방지 → 검사 옵션 → 전체 검사."),
            new("깨끗한 기기에서 중요 계정 비밀번호 바꾸기", "이메일, 메신저, 금융 계정부터."),
        ], Kisa),
        new(EmergencyKind.InfostealerExecuted, "계정 털어 가는 프로그램을 실행해 버렸어",
        [
            new("인터넷 연결 끊기", "지금 바로 와이파이를 끄거나 랜선을 뽑아."),
            new("깨끗한 기기에서 모든 세션 로그아웃", "로그인 기록(쿠키)을 훔쳐 가면 비밀번호 없이도 들어올 수 있어."),
            new("비밀번호 바꾸기", "브라우저에 저장해 둔 비밀번호는 전부 털렸다고 생각해."),
            new("Defender 전체 검사", "검사가 끝날 때까지 이 PC로 로그인하지 마."),
            new("저장된 카드·결제 수단 확인", "브라우저·쇼핑몰에 저장된 카드는 카드사에 알려 두는 게 좋아."),
        ], Kisa),
        new(EmergencyKind.PhishingInfoEntered, "가짜 사이트에 정보를 넣어 버렸어",
        [
            new("그 계정 비밀번호 바로 바꾸기", "같은 비밀번호를 쓰는 다른 사이트도 함께."),
            new("금융 정보였다면 카드사·은행에 연락", "카드 정지나 재발급을 요청해."),
        ], Kisa),
        new(EmergencyKind.MoneyLost, "돈을 보내 버렸어",
        [
            new("은행에 지급정지 요청", "보낸 은행과 받은 은행 고객센터 어디든 바로 전화해. 빠를수록 좋아."),
            new("경찰에 신고", "112에 전화하거나 경찰청 사이버범죄 신고시스템에 신고해."),
            new("KISA 상담", "118에 전화하면 피해 대응을 도와줘."),
        ], Police),
    ];

    public static EmergencyManual Get(EmergencyKind kind) => All.First(m => m.Kind == kind);
}
