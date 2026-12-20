class_name CharacterView
extends Control
## 프로토타입 캐릭터. 그림 대신 도형으로 그린다 (그림체 미정).
## 표정은 mood 로 바뀐다: normal / happy / worried / serious(비상 모드).
## PC 에서는 왼쪽 버튼으로 끌면 창이 따라 움직인다.

signal poked

var persona: Dictionary = Speech.PERSONAS[0]:
	set(v):
		persona = v
		queue_redraw()
var mood := "normal":
	set(v):
		mood = v
		queue_redraw()

var _t := 0.0
var _blink := 3.0
var _dragging := false
var _drag_offset := Vector2i.ZERO
var _press_pos := Vector2i.ZERO
var _press_local := Vector2.ZERO

const INK := Color("#2b2233")


func _ready() -> void:
	custom_minimum_size = Vector2(220, 240)
	mouse_filter = Control.MOUSE_FILTER_STOP
	tooltip_text = "클릭해서 쓰다듬기" if OS.has_feature("web") else "끌어서 옮기기 · 클릭해서 쓰다듬기"


func _process(delta: float) -> void:
	_t += delta
	_blink -= delta
	if _blink < -0.12:
		_blink = 2.5 + randf() * 3.0
	queue_redraw()


func _gui_input(event: InputEvent) -> void:
	var can_move_window := not OS.has_feature("web")
	if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if event.pressed:
			_dragging = true
			_press_local = event.position
			if can_move_window:
				_press_pos = DisplayServer.mouse_get_position()
				_drag_offset = DisplayServer.mouse_get_position() - get_window().position
		else:
			var moved: bool = (DisplayServer.mouse_get_position() - _press_pos).length_squared() >= 16 if can_move_window \
				else event.position.distance_squared_to(_press_local) >= 16
			if _dragging and not moved:
				poked.emit()
			_dragging = false
	elif event is InputEventMouseMotion and _dragging and can_move_window:
		get_window().position = DisplayServer.mouse_get_position() - _drag_offset


func _draw() -> void:
	var bob := 0.0 if mood == "serious" else sin(_t * 2.2) * 4.0
	var c := Vector2(size.x / 2.0, size.y / 2.0 + 10.0 + bob)
	if persona["id"] == "dog":
		_draw_dog(c)
	else:
		_draw_girl(c)
	_draw_mood_mark(c)


func _eyes_closed() -> bool:
	return _blink < 0.0 and mood != "serious"


func _poly(points: Array, color: Color) -> void:
	draw_colored_polygon(PackedVector2Array(points), color)


func _draw_girl(c: Vector2) -> void:
	var skin := Color("#ffe0c7")
	var hair := Color("#4a3554")
	var dress := Color("#2f3b52") if mood == "serious" else Color("#478cbf")
	_poly([c + Vector2(-48, 110), c + Vector2(48, 110), c + Vector2(30, 40), c + Vector2(-30, 40)], dress)
	draw_circle(c + Vector2(0, -8), 66, hair)
	draw_rect(Rect2(c + Vector2(-66, -8), Vector2(132, 70)), hair)
	draw_circle(c, 54, skin)
	_poly([c + Vector2(-58, -10), c + Vector2(-40, -58), c + Vector2(40, -58), c + Vector2(58, -10), c + Vector2(20, -30), c + Vector2(-10, -18)], hair)
	# 머리핀 (방패 모양 = 보안 캐릭터 표시)
	_poly([c + Vector2(32, -44), c + Vector2(48, -44), c + Vector2(48, -34), c + Vector2(40, -26), c + Vector2(32, -34)], Color("#ffd166"))
	_draw_face(c + Vector2(0, 8), false)
	if mood == "happy" or mood == "normal":
		draw_circle(c + Vector2(-30, 22), 7, Color(1, 0.6, 0.6, 0.5))
		draw_circle(c + Vector2(30, 22), 7, Color(1, 0.6, 0.6, 0.5))


func _draw_dog(c: Vector2) -> void:
	var fur := Color("#d9a066")
	var dark := Color("#8f5a2e")
	var wag := sin(_t * 14.0) * 0.5 if mood == "happy" else sin(_t * 3.0) * 0.15
	var tail := c + Vector2(42, 80)
	draw_line(tail, tail + Vector2(cos(-1.2 + wag), sin(-1.2 + wag)) * 40.0, dark, 10)
	draw_circle(c + Vector2(0, 78), 46, fur)
	draw_line(c + Vector2(-30, 44), c + Vector2(30, 44), Color("#e63946"), 7)
	draw_circle(c + Vector2(0, 52), 8, Color("#ffd166"))
	var drop := 14.0 if mood == "worried" or mood == "serious" else 0.0
	_poly([c + Vector2(-50, -30), c + Vector2(-28, -44), c + Vector2(-50, 20 + drop), c + Vector2(-64, 8 + drop)], dark)
	_poly([c + Vector2(50, -30), c + Vector2(28, -44), c + Vector2(50, 20 + drop), c + Vector2(64, 8 + drop)], dark)
	draw_circle(c, 50, fur)
	draw_circle(c + Vector2(0, 22), 22, Color("#f3d2a8"))
	draw_circle(c + Vector2(0, 12), 7, INK)
	_draw_face(c + Vector2(0, -4), true)


func _draw_face(c: Vector2, dog: bool) -> void:
	for side in [-1.0, 1.0]:
		var e := c + Vector2(side * 20.0, -8.0)
		if _eyes_closed() or mood == "happy":
			draw_arc(e + Vector2(0, 3), 7, PI * 1.1, PI * 1.9, 8, INK, 3)
		elif mood == "serious":
			draw_circle(e, 5, INK)
			draw_line(e + Vector2(-9 * side, -14), e + Vector2(7 * side, -9), INK, 3)
		else:
			draw_circle(e, 7, INK)
			draw_circle(e + Vector2(-2, -2), 2.5, Color.WHITE)
			if mood == "worried":
				draw_line(e + Vector2(-8 * side, -12), e + Vector2(6 * side, -15), INK, 2.5)

	var m := c + Vector2(0, 34 if dog else 18)
	match mood:
		"happy":
			draw_arc(m, 9, 0.2, PI - 0.2, 10, INK, 3)
		"worried":
			draw_arc(m + Vector2(0, 8), 8, PI + 0.4, TAU - 0.4, 10, INK, 3)
		"serious":
			draw_line(m + Vector2(-9, 2), m + Vector2(9, 2), INK, 3)
		_:
			draw_arc(m, 6, 0.3, PI - 0.3, 8, INK, 3)


func _draw_mood_mark(c: Vector2) -> void:
	var p := c + Vector2(70, -70)
	match mood:
		"serious":
			draw_circle(p, 16, Color("#e63946"))
			draw_line(p + Vector2(0, -9), p + Vector2(0, 3), Color.WHITE, 4)
			draw_circle(p + Vector2(0, 9), 2.5, Color.WHITE)
		"worried":
			_poly([p + Vector2(0, -12), p + Vector2(7, 2), p + Vector2(-7, 2)], Color("#8ecae6"))
			draw_circle(p + Vector2(0, 3), 7, Color("#8ecae6"))
		"happy":
			var pts: Array = []
			for i in 10:
				var a := -PI / 2.0 + i * PI / 5.0
				pts.append(p + Vector2(cos(a), sin(a)) * (10.0 if i % 2 == 0 else 4.5))
			_poly(pts, Color("#ffd166"))
