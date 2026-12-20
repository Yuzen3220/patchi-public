class_name Speech
extends RefCounted
## 캐릭터 말투와 채팅. 판정은 바꾸지 않고 문장만 바꾼다.
## 결과 대사: { text, mood }  mood: "normal" / "happy" / "worried" / "serious"

const PERSONAS := [
	{
		"id": "girl", "name": "패치", "ending": "",
		"greetings": ["왔어? 오늘도 내가 지켜 줄게!", "안녕! 수상한 거 오면 바로 말해 줄게."],
		"idle": ["흐음~ 오늘은 조용하네.", "다운로드 폴더 정리 한 번 할까?", "비밀번호 돌려 쓰면 안 된다?"],
		"small_talk": ["응응, 듣고 있어!", "그렇구나~ 그래도 링크는 나한테 먼저 보여 줘.", "헤헤, 고마워!"],
	},
	{
		"id": "dog", "name": "코코", "ending": " 멍!",
		"greetings": ["주인 왔다! 오늘도 냄새 맡아 줄게", "킁킁, 아직은 수상한 냄새 없어"],
		"idle": ["꼬리 흔드는 중", "산책… 아니 검사 가자", "간식 대신 2단계 인증 켜 줘"],
		"small_talk": ["좋아좋아", "링크 생기면 나한테 먼저 줘", "주인 최고"],
	},
]

const EMERGENCIES := [
	[["돈 보냈", "돈을 보냈", "송금했", "입금했", "이체했"], "money_lost"],
	[["실행했", "깔았", "설치했", "열어버렸", "열었어"], "infostealer_executed"],
	[["입력했", "넣었어", "로그인했"], "phishing_info_entered"],
	[["해킹", "털렸", "도용", "누가 로그인"], "account_hacked"],
	[["바이러스", "감염", "악성코드", "느려졌"], "malware_suspected"],
]


static func say(persona: Dictionary, s: String) -> String:
	var ending: String = persona["ending"]
	if ending.is_empty():
		return s
	return s.rstrip(".!?~") + ending


static func pick(list: Array) -> String:
	return list[randi() % list.size()]


## 판정 결과를 대사로 바꾼다. 위험하면 말투 장식 없이 진지하게 (비상 모드).
static func explain(r: Dictionary, persona: Dictionary) -> Dictionary:
	var reasons: PackedStringArray = []
	var infos: PackedStringArray = []
	for f in r["findings"]:
		if f["severity"] == "info":
			infos.append("• " + f["reason"])
		else:
			reasons.append("• " + f["reason"])
	match r["verdict"]:
		"Danger":
			return {"text": "[위험] 잠깐, 멈춰. %s\n%s\n열지도, 입력하지도 마." % [r["subject"], "\n".join(reasons)], "mood": "serious"}
		"Caution":
			return {"text": say(persona, "[주의] 조금 수상해.\n" + "\n".join(reasons)), "mood": "worried"}
		"Unknown":
			var extra := ("\n" + "\n".join(infos)) if not infos.is_empty() else ""
			return {"text": say(persona, "[처음 보는 파일] 아직 아무도 확인해 준 적 없는 파일이야. 문제가 없다는 뜻은 아니니까, 보낸 사람이 확실할 때만 열어." + extra), "mood": "worried"}
		_:
			return {"text": say(persona, "[확인된 문제 없음] 지금 아는 범위에서는 이상한 점이 없어. 그래도 100% 안전 보장은 아니야!"), "mood": "happy"}


static var _url_regex: RegEx


static func _looks_like_file(s: String) -> bool:
	var r := RegEx.create_from_string("(?i)^[^\\s/]+\\.(exe|scr|bat|cmd|pif|js|jse|msi|lnk|iso|img|vhdx?|hta|ps1|vbs|vbe|wsf|chm|jar|msix|reg|zip|rar|7z|alz|egg)$")
	return r.search(s) != null


## 채팅 한 줄에 답한다: { text, mood, manual }  manual 은 권할 비상 매뉴얼 kind (없으면 "").
static func reply(message: String, persona: Dictionary) -> Dictionary:
	var msg := message.strip_edges()

	if Analyzer.analyze_clipboard(msg)["verdict"] == "Danger":
		var line := explain(Analyzer.analyze_clipboard(msg), persona)
		line["manual"] = ""
		return line

	if _looks_like_file(msg):
		var file_line := explain(Analyzer.analyze_file_name(msg), persona)
		file_line["manual"] = ""
		return file_line

	if _url_regex == null:
		_url_regex = RegEx.create_from_string("(?i)(https?://[^\\s<>\"']+|\\b(?:[a-z0-9-]+\\.)+[a-z]{2,}(?:/[^\\s<>\"']*)?)")
	var m := _url_regex.search(msg)
	if m != null:
		var url_line := explain(Analyzer.analyze_url(m.get_string()), persona)
		url_line["manual"] = ""
		return url_line

	for e in EMERGENCIES:
		for w: String in e[0]:
			if msg.contains(w):
				var manual := Manuals.get_manual(e[1])
				return {"text": "괜찮아, 같이 수습하자. '%s' 매뉴얼을 하나씩 따라가 보자." % manual["title"], "mood": "serious", "manual": e[1]}

	return {"text": say(persona, pick(persona["small_talk"])), "mood": "happy", "manual": ""}
