extends Control
## 캐릭터 앱 화면 (PC·웹 공통).
## - 채팅에 링크·파일 이름·명령어를 넣으면 검사 결과를 캐릭터가 말한다
## - PC: 투명·테두리 없는·항상 위 창, 창 끌기, 파일 끌어다 놓기, 감시 프로그램 알림 반응
## - 웹: 같은 캐릭터와 검사·비상 매뉴얼 (파일 끌어다 놓기·알림은 PC 전용)

var _character: CharacterView
var _bubble: Label
var _bubble_panel: PanelContainer
var _input: LineEdit
var _manual_panel: PanelContainer
var _manual_body: VBoxContainer

var _persona_index := 0
var _alert_offset := 0
var _idle_timer := 20.0
var _mood_timer := 0.0
var _web := OS.has_feature("web")


func _persona() -> Dictionary:
	return Speech.PERSONAS[_persona_index]


func _ready() -> void:
	randomize()
	theme = _build_theme()
	_build_layout()

	if not _web:
		get_window().files_dropped.connect(_on_files_dropped)
		var path := _alert_path()
		_alert_offset = FileAccess.get_file_as_bytes(path).size() if FileAccess.file_exists(path) else 0
		var timer := Timer.new()
		timer.wait_time = 2.0
		timer.autostart = true
		timer.timeout.connect(_poll_alerts)
		add_child(timer)

	_speak({"text": Speech.say(_persona(), Speech.pick(_persona()["greetings"])), "mood": "happy"})


func _process(delta: float) -> void:
	# 기쁨·걱정 표정은 잠시 뒤 평소로. 진지(비상) 모드는 사용자가 확인할 때까지 유지.
	if _mood_timer > 0.0:
		_mood_timer -= delta
		if _mood_timer <= 0.0 and (_character.mood == "happy" or _character.mood == "worried"):
			_character.mood = "normal"
	_idle_timer -= delta
	if _idle_timer <= 0.0:
		_idle_timer = 40.0 + randf() * 40.0
		if _character.mood == "normal" and not _manual_panel.visible:
			_speak({"text": Speech.say(_persona(), Speech.pick(_persona()["idle"])), "mood": "normal"})


# ───────────────────────── 화면 구성 ─────────────────────────

func _build_theme() -> Theme:
	# 웹에는 시스템 글꼴이 없어서 한글 글꼴(나눔고딕, OFL)을 함께 넣는다
	var t := Theme.new()
	t.default_font = load("res://fonts/NanumGothic.ttf")
	t.default_font_size = 14
	return t


func _build_layout() -> void:
	if _web:
		# 웹에서는 투명 창이 의미가 없어서 배경을 깐다
		var bg := ColorRect.new()
		bg.color = Color("#363d52")
		bg.mouse_filter = Control.MOUSE_FILTER_IGNORE
		bg.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
		add_child(bg)

	var root := VBoxContainer.new()
	root.mouse_filter = Control.MOUSE_FILTER_IGNORE
	root.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	root.add_theme_constant_override("separation", 6)
	add_child(root)
	if _web:
		root.offset_left = 12; root.offset_right = -12; root.offset_top = 10; root.offset_bottom = -10

	var top := HBoxContainer.new()
	top.mouse_filter = Control.MOUSE_FILTER_IGNORE
	top.add_child(_small_button("캐릭터 바꾸기", _switch_character))
	top.add_child(_small_button("비상!", _show_manual_list, Color("#e63946")))
	var spacer := Control.new()
	spacer.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	spacer.mouse_filter = Control.MOUSE_FILTER_IGNORE
	top.add_child(spacer)
	if not _web:
		top.add_child(_small_button("—", func(): get_window().mode = Window.MODE_MINIMIZED))
		top.add_child(_small_button("✕", func(): get_tree().quit()))
	root.add_child(top)

	_bubble_panel = PanelContainer.new()
	_bubble_panel.add_theme_stylebox_override("panel", _box(Color(1, 1, 1, 0.96), Color("#212532"), 14))
	_bubble = Label.new()
	_bubble.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_bubble.custom_minimum_size = Vector2(0, 40)
	_bubble.add_theme_color_override("font_color", Color("#212532"))
	_bubble_panel.add_child(_bubble)
	root.add_child(_bubble_panel)

	_character = CharacterView.new()
	_character.size_flags_vertical = Control.SIZE_EXPAND_FILL
	_character.poked.connect(_on_poked)
	root.add_child(_character)

	var chat := HBoxContainer.new()
	_input = LineEdit.new()
	_input.placeholder_text = "링크나 파일 이름을 붙여 넣거나 말을 걸어 봐"
	_input.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_input.text_submitted.connect(_on_chat_submitted)
	chat.add_child(_input)
	chat.add_child(_small_button("보내기", func(): _on_chat_submitted(_input.text)))
	root.add_child(chat)

	var hint := Label.new()
	hint.text = "웹 데모 · 파일 끌어다 놓기와 감시 알림은 PC 앱에서" if _web else "파일을 이 창에 끌어다 놓으면 검사해 줄게"
	hint.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	hint.add_theme_font_size_override("font_size", 11)
	hint.add_theme_color_override("font_color", Color(1, 1, 1, 0.85))
	hint.add_theme_color_override("font_shadow_color", Color(0, 0, 0, 0.8))
	root.add_child(hint)

	_manual_panel = PanelContainer.new()
	_manual_panel.visible = false
	_manual_panel.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	_manual_panel.add_theme_stylebox_override("panel", _box(Color("#1d2230"), Color("#e63946"), 12))
	var scroll := ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	_manual_body = VBoxContainer.new()
	_manual_body.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	_manual_body.add_theme_constant_override("separation", 8)
	scroll.add_child(_manual_body)
	_manual_panel.add_child(scroll)
	add_child(_manual_panel)


func _small_button(text: String, on_pressed: Callable, color: Variant = null) -> Button:
	var b := Button.new()
	b.text = text
	b.focus_mode = Control.FOCUS_NONE
	b.add_theme_font_size_override("font_size", 12)
	if color != null:
		b.add_theme_stylebox_override("normal", _box(color, color.darkened(0.3), 6))
		b.add_theme_stylebox_override("hover", _box(color.lightened(0.15), color.darkened(0.3), 6))
	b.pressed.connect(on_pressed)
	return b


func _box(bg: Color, border: Color, radius: int) -> StyleBoxFlat:
	var sb := StyleBoxFlat.new()
	sb.bg_color = bg
	sb.border_color = border
	sb.set_border_width_all(2)
	sb.set_corner_radius_all(radius)
	sb.set_content_margin_all(10)
	return sb


# ───────────────────────── 대화 ─────────────────────────

func _speak(line: Dictionary) -> void:
	_bubble.text = line["text"]
	_character.mood = line["mood"]
	_mood_timer = 8.0
	var border := Color("#e63946") if line["mood"] == "serious" else Color("#212532")
	_bubble_panel.add_theme_stylebox_override("panel", _box(Color(1, 1, 1, 0.96), border, 14))


func _on_chat_submitted(text: String) -> void:
	text = text.strip_edges()
	if text.is_empty():
		return
	_input.clear()
	var r := Speech.reply(text, _persona())
	_speak(r)
	if r["manual"] != "":
		_show_manual(Manuals.get_manual(r["manual"]), 0)


func _on_poked() -> void:
	if _character.mood == "serious":
		_character.mood = "normal"
		return
	_speak({"text": Speech.say(_persona(), Speech.pick(_persona()["small_talk"])), "mood": "happy"})


func _switch_character() -> void:
	_persona_index = (_persona_index + 1) % Speech.PERSONAS.size()
	_character.persona = _persona()
	_speak({"text": Speech.say(_persona(), _persona()["greetings"][0]), "mood": "happy"})


# ───────────────────────── 파일 검사 (PC) ─────────────────────────

func _on_files_dropped(files: PackedStringArray) -> void:
	for path in files:
		if FileAccess.file_exists(path):
			# 서명·Defender·출처 정보는 감시 프로그램이 모은다. 여기서는 정적 분석만.
			_speak(Speech.explain(Analyzer.analyze_file(path), _persona()))
			return
	_speak({"text": Speech.say(_persona(), "폴더는 아직 못 봐. 파일을 하나씩 줘"), "mood": "worried"})


# ───────────────────────── 감시 프로그램 알림 (PC) ─────────────────────────

## 감시 프로그램(.NET)이 쓰는 위치와 같다: Windows %LOCALAPPDATA%, 그 밖에는 ~/.local/share
func _alert_path() -> String:
	var base := OS.get_environment("LOCALAPPDATA")
	if base.is_empty():
		base = OS.get_environment("XDG_DATA_HOME")
	if base.is_empty():
		base = OS.get_environment("HOME").path_join(".local/share")
	return base.path_join("Patchi").path_join("alerts.jsonl")


func _poll_alerts() -> void:
	var path := _alert_path()
	if not FileAccess.file_exists(path):
		return
	var bytes := FileAccess.get_file_as_bytes(path)
	if bytes.size() < _alert_offset:
		_alert_offset = 0
	if bytes.size() == _alert_offset:
		return
	var chunk := bytes.slice(_alert_offset)
	var last_newline := -1
	for i in range(chunk.size() - 1, -1, -1):
		if chunk[i] == 10:
			last_newline = i
			break
	if last_newline < 0:
		return
	_alert_offset += last_newline + 1

	var rank := {"Danger": 3, "Caution": 2, "Unknown": 1}
	var top: Dictionary = {}
	for line in chunk.slice(0, last_newline).get_string_from_utf8().split("\n", false):
		var a: Variant = JSON.parse_string(line)
		if a is Dictionary and (top.is_empty() or rank.get(a.get("Verdict"), 0) > rank.get(top.get("Verdict"), 0)):
			top = a
	if top.is_empty():
		return

	var serious: bool = top["Verdict"] == "Danger"
	var subject: String = top["Subject"]
	var name := subject.get_file() if not subject.get_file().is_empty() else subject
	var reasons: PackedStringArray = []
	for r in top["Reasons"]:
		reasons.append("• " + r)
	var text := "[%s] %s\n%s" % [Analyzer.label(top["Verdict"]), name, "\n".join(reasons)]
	_speak({"text": text if serious else Speech.say(_persona(), text), "mood": "serious" if serious else "worried"})
	get_window().grab_focus()
	# 실시간 보호 꺼짐, 새 자동 실행 항목 등 "이미 실행했을 수 있는" 신호면 매뉴얼을 권한다
	if serious and (top["Source"] == "defender" or top["Source"] == "autorun"):
		_show_manual(Manuals.get_manual("malware_suspected"), 0)


# ───────────────────────── 비상 매뉴얼 ─────────────────────────

func _clear_manual() -> void:
	for child in _manual_body.get_children():
		child.queue_free()


func _manual_label(text: String, font_size: int = 14, color: Color = Color.WHITE) -> Label:
	var l := Label.new()
	l.text = text
	l.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	l.add_theme_font_size_override("font_size", font_size)
	l.add_theme_color_override("font_color", color)
	_manual_body.add_child(l)
	return l


func _manual_button(text: String, on_pressed: Callable) -> Button:
	var b := Button.new()
	b.text = text
	b.alignment = HORIZONTAL_ALIGNMENT_LEFT
	b.pressed.connect(on_pressed)
	return b


func _show_manual_list() -> void:
	_clear_manual()
	_manual_panel.visible = true
	_character.mood = "serious"
	_manual_label("무슨 일이 있었어?", 18)
	_manual_label("차분하게 하나씩 같이 하자.", 13, Color(1, 1, 1, 0.7))
	for m in Manuals.ALL:
		_manual_body.add_child(_manual_button(m["title"], _show_manual.bind(m, 0)))
	_manual_body.add_child(_manual_button("닫기", _close_manual))


func _show_manual(manual: Dictionary, step: int) -> void:
	_clear_manual()
	_manual_panel.visible = true
	_character.mood = "serious"
	var steps: Array = manual["steps"]
	_manual_label(manual["title"], 18)
	_manual_label("%d / %d" % [step + 1, steps.size()], 12, Color(1, 1, 1, 0.6))
	for i in steps.size():
		var done := i < step
		var current := i == step
		var mark := "✔" if done else ("▶" if current else "○")
		var color := Color(1, 1, 1, 0.45) if done else (Color("#ffd166") if current else Color(1, 1, 1, 0.75))
		_manual_label("%s %s" % [mark, steps[i][0]], 15 if current else 13, color)
		if current:
			_manual_label("    " + steps[i][1], 13)

	var buttons := HBoxContainer.new()
	if step > 0:
		var back := Button.new()
		back.text = "이전"
		back.pressed.connect(_show_manual.bind(manual, step - 1))
		buttons.add_child(back)
	var last := step >= steps.size() - 1
	var next := Button.new()
	next.text = "다 했어" if last else "했어, 다음"
	next.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	if last:
		next.pressed.connect(func():
			_close_manual()
			_speak({"text": Speech.say(_persona(), "잘했어. 끝까지 같이 해 줘서 고마워. 혹시 또 이상하면 바로 불러"), "mood": "happy"}))
	else:
		next.pressed.connect(_show_manual.bind(manual, step + 1))
	buttons.add_child(next)
	_manual_body.add_child(buttons)
	_manual_body.add_child(_manual_button("다른 상황 고르기", _show_manual_list))
	_manual_label("출처: " + manual["source"], 11, Color(1, 1, 1, 0.55))


func _close_manual() -> void:
	_manual_panel.visible = false
	_character.mood = "normal"
