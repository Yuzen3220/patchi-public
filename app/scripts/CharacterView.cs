using Godot;
using Patchi.Core.Speech;

namespace Patchi;

/// <summary>
/// 프로토타입 캐릭터. 그림 대신 도형으로 그린다 (그림체 미정).
/// 표정은 Mood 로 바뀐다: 평소 / 기쁨 / 걱정 / 진지(비상 모드).
/// 왼쪽 버튼으로 끌면 창이 따라 움직인다.
/// </summary>
public partial class CharacterView : Control
{
    private Persona _persona = Persona.Girl;
    private Mood _mood = Mood.Normal;
    private float _t;
    private float _blink = 3f;
    private bool _dragging;
    private Vector2I _dragOffset;
    private Vector2I _pressPos;

    [Signal] public delegate void PokedEventHandler();

    public Persona Persona
    {
        get => _persona;
        set { _persona = value; QueueRedraw(); }
    }

    public Mood Mood
    {
        get => _mood;
        set { _mood = value; QueueRedraw(); }
    }

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(220, 240);
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = "끌어서 옮기기 · 클릭해서 쓰다듬기";
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        _blink -= (float)delta;
        if (_blink < -0.12f) _blink = 2.5f + GD.Randf() * 3f;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed)
            {
                _dragging = true;
                _pressPos = DisplayServer.MouseGetPosition();
                _dragOffset = DisplayServer.MouseGetPosition() - GetWindow().Position;
            }
            else
            {
                if (_dragging && (DisplayServer.MouseGetPosition() - _pressPos).LengthSquared() < 16)
                    EmitSignal(SignalName.Poked);
                _dragging = false;
            }
        }
        else if (e is InputEventMouseMotion && _dragging)
        {
            GetWindow().Position = DisplayServer.MouseGetPosition() - _dragOffset;
        }
    }

    public override void _Draw()
    {
        var bob = _mood == Mood.Serious ? 0f : Mathf.Sin(_t * 2.2f) * 4f;
        var c = new Vector2(Size.X / 2, Size.Y / 2 + 10 + bob);
        if (_persona.Id == "dog") DrawDog(c); else DrawGirl(c);
        DrawMoodMark(c);
    }

    private bool EyesClosed => _blink < 0 && _mood != Mood.Serious;

    private void DrawGirl(Vector2 c)
    {
        var skin = new Color("#ffe0c7");
        var hair = new Color("#4a3554");
        var dress = _mood == Mood.Serious ? new Color("#2f3b52") : new Color("#478cbf");

        // 몸
        DrawColoredPolygon([c + new Vector2(-48, 110), c + new Vector2(48, 110), c + new Vector2(30, 40), c + new Vector2(-30, 40)], dress);
        // 뒷머리
        DrawCircle(c + new Vector2(0, -8), 66, hair);
        DrawRect(new Rect2(c + new Vector2(-66, -8), new Vector2(132, 70)), hair);
        // 얼굴
        DrawCircle(c + new Vector2(0, 0), 54, skin);
        // 앞머리
        DrawColoredPolygon([c + new Vector2(-58, -10), c + new Vector2(-40, -58), c + new Vector2(40, -58), c + new Vector2(58, -10), c + new Vector2(20, -30), c + new Vector2(-10, -18)], hair);
        // 머리핀 (방패 모양 = 보안 캐릭터 표시)
        DrawColoredPolygon([c + new Vector2(32, -44), c + new Vector2(48, -44), c + new Vector2(48, -34), c + new Vector2(40, -26), c + new Vector2(32, -34)], new Color("#ffd166"));
        DrawFace(c + new Vector2(0, 8), new Color("#2b2233"));
        // 볼
        if (_mood is Mood.Happy or Mood.Normal)
        {
            DrawCircle(c + new Vector2(-30, 22), 7, new Color(1, 0.6f, 0.6f, 0.5f));
            DrawCircle(c + new Vector2(30, 22), 7, new Color(1, 0.6f, 0.6f, 0.5f));
        }
    }

    private void DrawDog(Vector2 c)
    {
        var fur = new Color("#d9a066");
        var dark = new Color("#8f5a2e");
        var wag = _mood == Mood.Happy ? Mathf.Sin(_t * 14f) * 0.5f : Mathf.Sin(_t * 3f) * 0.15f;

        // 꼬리
        var tailBase = c + new Vector2(42, 80);
        DrawLine(tailBase, tailBase + new Vector2(Mathf.Cos(-1.2f + wag), Mathf.Sin(-1.2f + wag)) * 40, dark, 10);
        // 몸
        DrawCircle(c + new Vector2(0, 78), 46, fur);
        // 목걸이 (방패 태그)
        DrawLine(c + new Vector2(-30, 44), c + new Vector2(30, 44), new Color("#e63946"), 7);
        DrawCircle(c + new Vector2(0, 52), 8, new Color("#ffd166"));
        // 귀
        var earDrop = _mood is Mood.Worried or Mood.Serious ? 14f : 0f;
        DrawColoredPolygon([c + new Vector2(-50, -30), c + new Vector2(-28, -44), c + new Vector2(-50, 20 + earDrop), c + new Vector2(-64, 8 + earDrop)], dark);
        DrawColoredPolygon([c + new Vector2(50, -30), c + new Vector2(28, -44), c + new Vector2(50, 20 + earDrop), c + new Vector2(64, 8 + earDrop)], dark);
        // 머리
        DrawCircle(c, 50, fur);
        // 주둥이
        DrawCircle(c + new Vector2(0, 22), 22, new Color("#f3d2a8"));
        DrawCircle(c + new Vector2(0, 12), 7, new Color("#2b2233"));
        DrawFace(c + new Vector2(0, -4), new Color("#2b2233"), dog: true);
    }

    private void DrawFace(Vector2 c, Color ink, bool dog = false)
    {
        var eyeY = -8f;
        var eyeX = dog ? 20f : 20f;
        foreach (var side in new[] { -1f, 1f })
        {
            var e = c + new Vector2(side * eyeX, eyeY);
            if (EyesClosed || _mood == Mood.Happy)
                DrawArc(e + new Vector2(0, 3), 7, Mathf.Pi * 1.1f, Mathf.Pi * 1.9f, 8, ink, 3);
            else if (_mood == Mood.Serious)
            {
                DrawCircle(e, 5, ink);
                // 진지한 눈썹
                DrawLine(e + new Vector2(-9 * side, -14), e + new Vector2(7 * side, -9), ink, 3);
            }
            else
            {
                DrawCircle(e, 7, ink);
                DrawCircle(e + new Vector2(-2, -2), 2.5f, Colors.White);
                if (_mood == Mood.Worried) DrawLine(e + new Vector2(-8 * side, -12), e + new Vector2(6 * side, -15), ink, 2.5f);
            }
        }

        var m = c + new Vector2(0, dog ? 34 : 18);
        switch (_mood)
        {
            case Mood.Happy:
                DrawArc(m, 9, 0.2f, Mathf.Pi - 0.2f, 10, ink, 3);
                break;
            case Mood.Worried:
                DrawArc(m + new Vector2(0, 8), 8, Mathf.Pi + 0.4f, Mathf.Tau - 0.4f, 10, ink, 3);
                break;
            case Mood.Serious:
                DrawLine(m + new Vector2(-9, 2), m + new Vector2(9, 2), ink, 3);
                break;
            default:
                DrawArc(m, 6, 0.3f, Mathf.Pi - 0.3f, 8, ink, 3);
                break;
        }
    }

    private void DrawMoodMark(Vector2 c)
    {
        var p = c + new Vector2(70, -70);
        switch (_mood)
        {
            case Mood.Serious:
                DrawCircle(p, 16, new Color("#e63946"));
                DrawLine(p + new Vector2(0, -9), p + new Vector2(0, 3), Colors.White, 4);
                DrawCircle(p + new Vector2(0, 9), 2.5f, Colors.White);
                break;
            case Mood.Worried:
                DrawColoredPolygon([p + new Vector2(0, -12), p + new Vector2(7, 2), p + new Vector2(-7, 2)], new Color("#8ecae6"));
                DrawCircle(p + new Vector2(0, 3), 7, new Color("#8ecae6"));
                break;
            case Mood.Happy:
                DrawStar(p, 10, new Color("#ffd166"));
                break;
        }
    }

    private void DrawStar(Vector2 c, float r, Color col)
    {
        var pts = new Vector2[10];
        for (var i = 0; i < 10; i++)
        {
            var a = -Mathf.Pi / 2 + i * Mathf.Pi / 5;
            pts[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? r : r * 0.45f);
        }
        DrawColoredPolygon(pts, col);
    }
}
