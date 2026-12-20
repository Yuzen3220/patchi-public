using System;
using System.IO;
using System.Linq;
using Godot;
using Patchi.Core.Alerts;
using Patchi.Core.Analysis;
using Patchi.Core.Manual;
using Patchi.Core.Speech;

namespace Patchi;

/// <summary>
/// 캐릭터 앱 프로토타입 화면.
/// - 투명·테두리 없는·항상 위 창에 캐릭터가 떠 있다
/// - 채팅에 링크를 붙여 넣으면 검사 결과를 캐릭터가 말한다
/// - 파일을 창에 끌어다 놓으면 분석한다
/// - 감시 프로그램(PatchiWatcher)의 알림을 읽어 반응한다
/// - 비상 매뉴얼 5종을 한 단계씩 진행한다
/// </summary>
public partial class Main : Control
{
    private readonly FileAnalyzer _files = new();
    private readonly ChatResponder _chat = new();

    private CharacterView _character = null!;
    private Label _bubble = null!;
    private PanelContainer _bubblePanel = null!;
    private LineEdit _input = null!;
    private PanelContainer _manualPanel = null!;
    private VBoxContainer _manualBody = null!;

    private int _personaIndex;
    private long _alertOffset;
    private double _idleTimer = 20;
    private double _moodTimer;

    private Persona Persona => Persona.All[_personaIndex];

    public override void _Ready()
    {
        Theme = BuildTheme();
        BuildLayout();

        GetWindow().FilesDropped += OnFilesDropped;

        // 앱을 켜기 전에 쌓인 알림은 건너뛴다
        _alertOffset = File.Exists(AlertFile.FilePath) ? new FileInfo(AlertFile.FilePath).Length : 0;
        var timer = new Timer { WaitTime = 2.0, Autostart = true };
        timer.Timeout += PollAlerts;
        AddChild(timer);

        Speak(new Line(Persona.Say(Persona.Greetings[GD.RandRange(0, Persona.Greetings.Length - 1)]), Mood.Happy));
    }

    public override void _Process(double delta)
    {
        // 기쁨·걱정 표정은 잠시 뒤 평소로 돌아온다. 진지(비상) 모드는 사용자가 확인할 때까지 유지.
        if (_moodTimer > 0 && (_moodTimer -= delta) <= 0 && _character.Mood is Mood.Happy or Mood.Worried)
            _character.Mood = Mood.Normal;

        if ((_idleTimer -= delta) <= 0)
        {
            _idleTimer = 40 + GD.Randf() * 40;
            if (_character.Mood == Mood.Normal && !_manualPanel.Visible)
                Speak(new Line(Persona.Say(Persona.Idle[GD.RandRange(0, Persona.Idle.Length - 1)]), Mood.Normal));
        }
    }

    // ───────────────────────── 화면 구성 ─────────────────────────

    private static Theme BuildTheme()
    {
        // 기본 글꼴에는 한글이 없어서 시스템 한글 글꼴을 쓴다
        var font = new SystemFont { FontNames = ["Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "sans-serif"] };
        return new Theme { DefaultFont = font, DefaultFontSize = 14 };
    }

    private void BuildLayout()
    {
        var root = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // 위쪽 버튼
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        top.AddChild(SmallButton("캐릭터 바꾸기", SwitchCharacter));
        top.AddChild(SmallButton("비상!", ShowManualList, new Color("#e63946")));
        top.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        top.AddChild(SmallButton("—", () => GetWindow().Mode = Window.ModeEnum.Minimized));
        top.AddChild(SmallButton("✕", () => GetTree().Quit()));
        root.AddChild(top);

        // 말풍선
        _bubblePanel = new PanelContainer();
        _bubblePanel.AddThemeStyleboxOverride("panel", Box(new Color(1, 1, 1, 0.96f), new Color("#212532"), 14));
        _bubble = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 40) };
        _bubble.AddThemeColorOverride("font_color", new Color("#212532"));
        _bubblePanel.AddChild(_bubble);
        root.AddChild(_bubblePanel);

        // 캐릭터
        _character = new CharacterView { SizeFlagsVertical = SizeFlags.ExpandFill, Persona = Persona };
        _character.Poked += OnPoked;
        root.AddChild(_character);

        // 채팅 입력
        var chat = new HBoxContainer();
        _input = new LineEdit { PlaceholderText = "링크를 붙여 넣거나 말을 걸어 봐", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _input.TextSubmitted += OnChatSubmitted;
        chat.AddChild(_input);
        chat.AddChild(SmallButton("보내기", () => OnChatSubmitted(_input.Text)));
        root.AddChild(chat);

        var hint = new Label { Text = "파일을 이 창에 끌어다 놓으면 검사해 줄게", HorizontalAlignment = HorizontalAlignment.Center };
        hint.AddThemeFontSizeOverride("font_size", 11);
        hint.AddThemeColorOverride("font_color", new Color(1, 1, 1, 0.85f));
        hint.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        root.AddChild(hint);

        // 비상 매뉴얼 패널 (위에 겹쳐 띄움)
        _manualPanel = new PanelContainer { Visible = false };
        _manualPanel.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _manualPanel.AddThemeStyleboxOverride("panel", Box(new Color("#1d2230"), new Color("#e63946"), 12));
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _manualBody = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _manualBody.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_manualBody);
        _manualPanel.AddChild(scroll);
        AddChild(_manualPanel);
    }

    private static Button SmallButton(string text, Action onPressed, Color? color = null)
    {
        var b = new Button { Text = text, FocusMode = FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 12);
        if (color is { } c)
        {
            b.AddThemeStyleboxOverride("normal", Box(c, c.Darkened(0.3f), 6));
            b.AddThemeStyleboxOverride("hover", Box(c.Lightened(0.15f), c.Darkened(0.3f), 6));
        }
        b.Pressed += onPressed;
        return b;
    }

    private static StyleBoxFlat Box(Color bg, Color border, int radius)
    {
        var sb = new StyleBoxFlat { BgColor = bg, BorderColor = border };
        sb.SetBorderWidthAll(2);
        sb.SetCornerRadiusAll(radius);
        sb.SetContentMarginAll(10);
        return sb;
    }

    // ───────────────────────── 대화 ─────────────────────────

    private void Speak(Line line)
    {
        _bubble.Text = line.Text;
        _character.Mood = line.Mood;
        _moodTimer = 8;
        var border = line.Mood == Mood.Serious ? new Color("#e63946") : new Color("#212532");
        _bubblePanel.AddThemeStyleboxOverride("panel", Box(new Color(1, 1, 1, 0.96f), border, 14));
    }

    private void OnChatSubmitted(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        _input.Clear();
        var reply = _chat.Reply(text, Persona);
        Speak(reply.Line);
        if (reply.SuggestManual is { } kind) ShowManual(EmergencyManuals.Get(kind), 0);
    }

    private void OnPoked()
    {
        if (_character.Mood == Mood.Serious) { _character.Mood = Mood.Normal; return; } // 비상 표정 해제
        Speak(new Line(Persona.Say(Persona.SmallTalk[GD.RandRange(0, Persona.SmallTalk.Length - 1)]), Mood.Happy));
    }

    private void SwitchCharacter()
    {
        _personaIndex = (_personaIndex + 1) % Persona.All.Count;
        _character.Persona = Persona;
        Speak(new Line(Persona.Say(Persona.Greetings[0]), Mood.Happy));
    }

    // ───────────────────────── 파일 검사 ─────────────────────────

    private void OnFilesDropped(string[] files)
    {
        var path = files.FirstOrDefault(File.Exists);
        if (path is null)
        {
            Speak(new Line(Persona.Say("폴더는 아직 못 봐. 파일을 하나씩 줘"), Mood.Worried));
            return;
        }
        try
        {
            // 서명·Defender·출처 정보는 감시 프로그램이 모은다. 여기서는 정적 분석만.
            var result = _files.AnalyzeFile(path);
            Speak(Explainer.Explain(result, Persona));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Speak(new Line(Persona.Say($"파일을 열 수가 없어: {e.Message}"), Mood.Worried));
        }
    }

    // ───────────────────────── 감시 프로그램 알림 ─────────────────────────

    private void PollAlerts()
    {
        try
        {
            var (alerts, offset) = AlertFile.ReadSince(_alertOffset);
            _alertOffset = offset;
            var top = alerts.OrderByDescending(a => Rank(a.Verdict)).FirstOrDefault();
            if (top is null) return;

            var serious = top.Verdict == nameof(Verdict.Danger);
            var name = Path.GetFileName(top.Subject);
            var text = $"[{VerdictText(top.Verdict)}] {(string.IsNullOrEmpty(name) ? top.Subject : name)}\n" + string.Join("\n", top.Reasons.Select(r => "• " + r));
            Speak(serious ? new Line(text, Mood.Serious) : new Line(Persona.Say(text), Mood.Worried));
            GetWindow().GrabFocus();

            // 실시간 보호 꺼짐, 새 자동 실행 항목 등 "이미 실행했을 수 있는" 신호면 매뉴얼을 권한다
            if (serious && top.Source is "defender" or "autorun")
                ShowManual(EmergencyManuals.Get(EmergencyKind.MalwareSuspected), 0);
        }
        catch (IOException) { /* 감시 프로그램이 쓰는 중 — 다음에 다시 */ }
    }

    private static int Rank(string verdict) => verdict switch { "Danger" => 3, "Caution" => 2, "Unknown" => 1, _ => 0 };

    private static string VerdictText(string verdict) =>
        Enum.TryParse<Verdict>(verdict, out var v) ? v.ToLabel() : verdict;

    // ───────────────────────── 비상 매뉴얼 ─────────────────────────

    private void ClearManual()
    {
        foreach (var child in _manualBody.GetChildren()) child.QueueFree();
    }

    private Label ManualLabel(string text, int size = 14, Color? color = null)
    {
        var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? Colors.White);
        _manualBody.AddChild(l);
        return l;
    }

    private void ShowManualList()
    {
        ClearManual();
        _manualPanel.Visible = true;
        _character.Mood = Mood.Serious;
        ManualLabel("무슨 일이 있었어?", 18);
        ManualLabel("차분하게 하나씩 같이 하자.", 13, new Color(1, 1, 1, 0.7f));
        foreach (var m in EmergencyManuals.All)
        {
            var manual = m;
            var b = new Button { Text = manual.Title, Alignment = HorizontalAlignment.Left };
            b.Pressed += () => ShowManual(manual, 0);
            _manualBody.AddChild(b);
        }
        var close = new Button { Text = "닫기" };
        close.Pressed += CloseManual;
        _manualBody.AddChild(close);
    }

    private void ShowManual(EmergencyManual manual, int step)
    {
        ClearManual();
        _manualPanel.Visible = true;
        _character.Mood = Mood.Serious;

        ManualLabel(manual.Title, 18);
        ManualLabel($"{step + 1} / {manual.Steps.Count}", 12, new Color(1, 1, 1, 0.6f));

        for (var i = 0; i < manual.Steps.Count; i++)
        {
            var s = manual.Steps[i];
            var done = i < step;
            var current = i == step;
            var mark = done ? "✔" : current ? "▶" : "○";
            var color = done ? new Color(1, 1, 1, 0.45f) : current ? new Color("#ffd166") : new Color(1, 1, 1, 0.75f);
            ManualLabel($"{mark} {s.Title}", current ? 15 : 13, color);
            if (current) ManualLabel("    " + s.Detail, 13);
        }

        var buttons = new HBoxContainer();
        if (step > 0)
        {
            var back = new Button { Text = "이전" };
            back.Pressed += () => ShowManual(manual, step - 1);
            buttons.AddChild(back);
        }
        var last = step >= manual.Steps.Count - 1;
        var next = new Button { Text = last ? "다 했어" : "했어, 다음", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        next.Pressed += () =>
        {
            if (!last) { ShowManual(manual, step + 1); return; }
            CloseManual();
            Speak(new Line(Persona.Say("잘했어. 끝까지 같이 해 줘서 고마워. 혹시 또 이상하면 바로 불러"), Mood.Happy));
        };
        buttons.AddChild(next);
        _manualBody.AddChild(buttons);

        var list = new Button { Text = "다른 상황 고르기" };
        list.Pressed += ShowManualList;
        _manualBody.AddChild(list);

        ManualLabel("출처: " + manual.Source, 11, new Color(1, 1, 1, 0.55f));
    }

    private void CloseManual()
    {
        _manualPanel.Visible = false;
        _character.Mood = Mood.Normal;
    }
}
