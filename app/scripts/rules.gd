class_name PatchiRules
extends RefCounted
## rules.json (확장 프로그램·C# 코어와 같은 내용) 을 읽어 둔다.
## app/data/rules.json 은 저장소 루트 rules/rules.json 의 복사본이다 (테스트가 같은지 확인한다).

static var _data: Dictionary = {}
static var _clipboard: Array[RegEx] = []


static func get_rules() -> Dictionary:
	if _data.is_empty():
		var json: JSON = load("res://data/rules.json")
		_data = json.data
	return _data


static func clipboard_regexes() -> Array[RegEx]:
	if _clipboard.is_empty():
		for p in get_rules()["clipboardCommandPatterns"]:
			var r := RegEx.new()
			r.compile("(?i)" + p)
			_clipboard.append(r)
	return _clipboard
