class_name Analyzer
extends RefCounted
## 판정 규칙 (C# Patchi.Core, extension/lib/analyze.js 와 같은 규칙).
## 결과: { subject, verdict, findings: [{ code, severity, reason }] }
## verdict: "Danger" 위험 / "Caution" 주의 / "Unknown" 처음 보는 파일 / "NoKnownIssue" 확인된 문제 없음

const LABELS := {
	"Danger": "위험",
	"Caution": "주의",
	"Unknown": "처음 보는 파일",
	"NoKnownIssue": "확인된 문제 없음",
}

const HUGE_EXECUTABLE_BYTES := 300 * 1024 * 1024


static func label(verdict: String) -> String:
	return LABELS.get(verdict, verdict)


static func _finding(code: String, severity: String, reason: String) -> Dictionary:
	return {"code": code, "severity": severity, "reason": reason}


static func verdict_of(findings: Array, when_clean: String = "NoKnownIssue") -> String:
	for f in findings:
		if f["severity"] == "danger":
			return "Danger"
	for f in findings:
		if f["severity"] == "caution":
			return "Caution"
	return when_clean


# ───────────────────────── 도메인 ─────────────────────────

static func is_ip(host: String) -> bool:
	if host.begins_with("["):
		return true
	var r := RegEx.create_from_string("^\\d{1,3}(\\.\\d{1,3}){3}$")
	return r.search(host) != null


static func registrable_domain(host: String) -> String:
	host = host.to_lower().trim_suffix(".")
	if is_ip(host):
		return host
	var labels := host.split(".")
	if labels.size() <= 2:
		return host
	var last_two := labels[-2] + "." + labels[-1]
	var take := 3 if PatchiRules.get_rules()["multiPartSuffixes"].has(last_two) else 2
	return ".".join(labels.slice(labels.size() - take))


static func first_label(domain: String) -> String:
	var i := domain.find(".")
	return domain if i < 0 else domain.substr(0, i)


static func normalize_homoglyphs(s: String) -> String:
	return s.replace("rn", "m").replace("vv", "w").replace("0", "o").replace("1", "l").replace("3", "e").replace("5", "s")


static func levenshtein(a: String, b: String) -> int:
	var prev: Array[int] = []
	for j in b.length() + 1:
		prev.append(j)
	for i in range(1, a.length() + 1):
		var cur: Array[int] = [i]
		for j in range(1, b.length() + 1):
			var cost := 0 if a[i - 1] == b[j - 1] else 1
			cur.append(mini(mini(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost))
		prev = cur
	return prev[b.length()]


static func official_brand(registrable: String) -> Variant:
	for b in PatchiRules.get_rules()["brands"]:
		if b["domains"].has(registrable):
			return b
	return null


static func lookalike_brand(host: String, registrable: String) -> Variant:
	var lbl := first_label(registrable)
	var normalized := normalize_homoglyphs(lbl)
	var host_labels := host.split(".")
	var sub_labels: PackedStringArray = host_labels.slice(0, host_labels.size() - 2) if host_labels.size() > 2 else PackedStringArray()
	for brand in PatchiRules.get_rules()["brands"]:
		for target: String in brand["lookalikeTargets"]:
			# rnicrosoft.com, g00gle.com 같은 눈속임 철자
			if normalized == target and lbl != target:
				return brand
			# steamcommunlty.com 같은 오타 도메인
			var max_distance := 2 if target.length() >= 8 else 1
			if lbl.length() >= 6:
				var d := levenshtein(lbl, target)
				if d > 0 and d <= max_distance:
					return brand
			# naver-login.xyz 처럼 브랜드 이름에 단어를 붙인 경우
			if lbl != target and lbl.contains(target) and lbl.contains("-"):
				return brand
			# naver.com.login-check.xyz 처럼 하위 도메인에 브랜드 이름을 넣은 경우
			if sub_labels.has(target):
				return brand
	return null


## 간이 URL 파서. 실패하면 빈 딕셔너리.
static func parse_url(raw: String) -> Dictionary:
	raw = raw.strip_edges()
	if not raw.contains("://"):
		raw = "http://" + raw
	var sep := raw.find("://")
	var scheme := raw.substr(0, sep).to_lower()
	if scheme != "http" and scheme != "https":
		return {}
	var rest := raw.substr(sep + 3)
	var end := rest.length()
	for c in ["/", "?", "#"]:
		var i := rest.find(c)
		if i >= 0 and i < end:
			end = i
	var authority := rest.substr(0, end)
	var userinfo := ""
	var at := authority.rfind("@")
	if at >= 0:
		userinfo = authority.substr(0, at)
		authority = authority.substr(at + 1)
	var host := authority
	if host.begins_with("["):
		host = host.substr(0, host.find("]") + 1)
	elif host.contains(":"):
		host = host.substr(0, host.find(":"))
	host = host.to_lower().trim_suffix(".")
	if host.is_empty() or host.contains(" "):
		return {}
	return {"scheme": scheme, "userinfo": userinfo, "host": host, "href": scheme + "://" + rest}


static func _has_non_ascii(s: String) -> bool:
	for i in s.length():
		if s.unicode_at(i) > 127:
			return true
	return false


# ───────────────────────── 주소 ─────────────────────────

## ctx: { "domain_age_days": int, "listed": bool } (선택)
static func analyze_url(raw: String, ctx: Dictionary = {}) -> Dictionary:
	var rules := PatchiRules.get_rules()
	var findings: Array = []
	var url := parse_url(raw)
	if url.is_empty():
		findings.append(_finding("url.invalid", "caution", "주소 형식이 이상해서 제대로 읽을 수가 없어."))
		return {"subject": raw, "verdict": "Caution", "findings": findings}

	var host: String = url["host"]
	var registrable := registrable_domain(host)
	var official: Variant = official_brand(registrable)

	if is_ip(host):
		findings.append(_finding("url.ip", "caution", "도메인 이름 대신 숫자 IP 주소로 된 링크야. 정상 서비스는 이렇게 잘 안 해."))
	if _has_non_ascii(host) or Array(host.split(".")).any(func(l: String): return l.begins_with("xn--")):
		findings.append(_finding("url.punycode", "caution", "주소에 특수 문자가 섞여 있어. 다른 사이트처럼 보이게 만든 주소일 수 있어."))
	if rules["shorteners"].has(registrable) or rules["shorteners"].has(host):
		findings.append(_finding("url.shortener", "caution", "단축 URL이라 진짜 도착지가 가려져 있어. 누르기 전에 보낸 사람한테 확인해."))
	if not String(url["userinfo"]).is_empty():
		findings.append(_finding("url.userinfo", "danger", "주소에 '@'가 숨어 있어. 앞부분은 눈속임이고 실제로는 %s(으)로 가." % host))

	var tld := registrable.substr(registrable.rfind(".") + 1) if registrable.contains(".") else ""
	if rules["suspiciousTlds"].has(tld):
		findings.append(_finding("url.tld", "caution", ".%s 주소는 피싱에 자주 쓰여서 조금 조심해야 해." % tld))

	if official == null:
		var look: Variant = lookalike_brand(host, registrable)
		if look != null:
			findings.append(_finding("url.lookalike", "danger", "%s 공식 주소가 아닌데 %s처럼 보이게 만든 주소야 (%s)." % [look["name"], look["name"], registrable]))
		if url["scheme"] == "http":
			findings.append(_finding("url.http", "info", "암호화(HTTPS)가 안 된 주소야. 여기에 비밀번호는 넣지 마."))

	if ctx.get("listed", false):
		findings.append(_finding("url.listed", "danger", "위험 사이트 목록에 이미 올라가 있는 주소야."))
	if ctx.has("domain_age_days") and official == null and int(ctx["domain_age_days"]) < 30:
		var age := int(ctx["domain_age_days"])
		findings.append(_finding("url.young", "danger" if age < 7 else "caution", "이 사이트 만든 지 %d일밖에 안 됐어." % age))

	return {"subject": url["href"], "verdict": verdict_of(findings), "findings": findings}


# ───────────────────────── 파일 ─────────────────────────

static func _ext(name: String) -> String:
	var i := name.rfind(".")
	return "" if i <= 0 else name.substr(i).to_lower()


## 파일 이름만 보는 규칙 (이중 확장자, 위험한 형식).
static func analyze_file_name(file_name: String) -> Dictionary:
	var rules := PatchiRules.get_rules()
	var findings: Array = []
	var base := file_name.get_file()
	var ext := _ext(base)
	var inner := _ext(base.substr(0, base.length() - ext.length()))
	var exe: bool = rules["executableExtensions"].has(ext)
	var risky: bool = rules["riskyExtensions"].has(ext)

	if (exe or risky) and rules["decoyExtensions"].has(inner):
		findings.append(_finding("file.double_ext", "danger", "'%s'은(는) %s 문서인 척하지만 실제로는 %s 파일이야. 열면 프로그램이 실행돼." % [base, inner, ext]))
	elif risky:
		findings.append(_finding("file.risky_type", "caution", "%s 파일은 악성코드가 자주 숨는 형식이야." % ext))
	elif exe:
		findings.append(_finding("file.executable", "info", "%s 파일은 열면 프로그램이 바로 실행돼." % ext))

	return {"subject": base, "verdict": verdict_of(findings, "Unknown" if exe or risky else "NoKnownIssue"), "findings": findings}


static func detect_format(h: PackedByteArray) -> String:
	if h.size() >= 2 and h[0] == 0x4D and h[1] == 0x5A:
		return "exe"
	if _starts(h, [0x25, 0x50, 0x44, 0x46]):
		return "pdf"
	if _starts(h, [0x50, 0x4B, 0x03, 0x04]) or _starts(h, [0x50, 0x4B, 0x05, 0x06]):
		return "zip"
	if _starts(h, [0x52, 0x61, 0x72, 0x21]):
		return "rar"
	if _starts(h, [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C]):
		return "7z"
	if _starts(h, [0x4C, 0x00, 0x00, 0x00, 0x01, 0x14, 0x02, 0x00]):
		return "lnk"
	return ""


static func _starts(h: PackedByteArray, sig: Array) -> bool:
	if h.size() < sig.size():
		return false
	for i in sig.size():
		if h[i] != sig[i]:
			return false
	return true


## 파일 내용까지 본다: 실제 형식, 압축 파일 안. (서명·Defender 는 감시 프로그램 몫)
static func analyze_file(path: String) -> Dictionary:
	var rules := PatchiRules.get_rules()
	var name := path.get_file()
	var result := analyze_file_name(name)
	var findings: Array = result["findings"]
	var ext := _ext(name)
	var exe: bool = rules["executableExtensions"].has(ext)
	var risky: bool = rules["riskyExtensions"].has(ext)

	var f := FileAccess.open(path, FileAccess.READ)
	if f == null:
		findings.append(_finding("file.unreadable", "caution", "파일을 열 수가 없어서 안을 못 봤어."))
		return {"subject": name, "verdict": verdict_of(findings), "findings": findings}

	var length := f.get_length()
	var header := f.get_buffer(16)
	var actual := detect_format(header)
	if actual == "exe" and not exe and not [".sys", ".ocx", ".efi"].has(ext):
		findings.append(_finding("file.disguised_exe", "danger", "확장자는 %s인데 속은 실행 파일이야." % (ext if ext != "" else "없음")))
	elif actual == "lnk" and ext != ".lnk":
		findings.append(_finding("file.disguised_lnk", "danger", "속은 바로가기(.lnk) 파일이야. 문서인 척하는 경우가 많아."))
	elif ext == ".pdf" and header.size() >= 4 and actual != "pdf":
		findings.append(_finding("file.mismatch", "caution", "PDF라고 되어 있는데 실제 내용은 PDF가 아니야."))

	if actual == "zip" and (rules["archiveExtensions"].has(ext) or ext == ""):
		_inspect_zip(f, length, findings)
	elif actual == "rar" or actual == "7z":
		findings.append(_finding("archive.unsupported", "info", "이 압축 형식은 아직 안을 들여다볼 수 없어."))

	if (exe or risky) and length > HUGE_EXECUTABLE_BYTES:
		findings.append(_finding("file.huge", "caution", "실행 파일인데 크기가 비정상적으로 커. 검사를 피하려고 부풀린 걸 수 있어."))

	return {"subject": name, "verdict": verdict_of(findings, "Unknown" if exe or risky else "NoKnownIssue"), "findings": findings}


static func _inspect_zip(f: FileAccess, length: int, findings: Array) -> void:
	var entries := read_zip_entries(f, length)
	if entries.is_empty():
		findings.append(_finding("archive.unreadable", "caution", "압축 파일 구조가 깨져 있어서 안을 볼 수가 없어."))
		return
	var rules := PatchiRules.get_rules()
	if entries.any(func(e: Dictionary): return e["encrypted"]):
		findings.append(_finding("archive.encrypted", "caution", "비밀번호가 걸린 압축 파일이야. 검사를 피하려고 이렇게 보내는 경우가 많아."))
	var bad: PackedStringArray = []
	for e in entries:
		var n: String = e["name"]
		if n.ends_with("/"):
			continue
		var x := _ext(n.get_file())
		if rules["executableExtensions"].has(x) or rules["riskyExtensions"].has(x):
			bad.append(n.get_file())
		if bad.size() >= 3:
			break
	if not bad.is_empty():
		findings.append(_finding("archive.contains_exe", "caution", "압축 안에 실행되는 파일이 들어 있어: " + ", ".join(bad)))


## ZIP 중앙 디렉터리를 직접 읽는다 (암호화 플래그를 보기 위해). 깨졌으면 빈 배열.
static func read_zip_entries(f: FileAccess, length: int) -> Array:
	if length < 22:
		return []
	var tail_len := mini(length, 22 + 65535)
	f.seek(length - tail_len)
	var tail := f.get_buffer(tail_len)
	var eocd := -1
	for i in range(tail_len - 22, -1, -1):
		if tail.decode_u32(i) == 0x06054b50:
			eocd = i
			break
	if eocd < 0:
		return []
	var count := tail.decode_u16(eocd + 10)
	var cd_size := tail.decode_u32(eocd + 12)
	var cd_offset := tail.decode_u32(eocd + 16)
	if cd_size > 8 * 1024 * 1024 or cd_offset + cd_size > length:
		return []
	f.seek(cd_offset)
	var cd := f.get_buffer(cd_size)
	var result: Array = []
	var p := 0
	for n in count:
		if p + 46 > cd.size() or cd.decode_u32(p) != 0x02014b50:
			return []
		var flags := cd.decode_u16(p + 8)
		var name_len := cd.decode_u16(p + 28)
		var extra_len := cd.decode_u16(p + 30)
		var comment_len := cd.decode_u16(p + 32)
		if p + 46 + name_len > cd.size():
			return []
		var name := cd.slice(p + 46, p + 46 + name_len).get_string_from_utf8()
		result.append({"name": name, "encrypted": (flags & 1) != 0})
		p += 46 + name_len + extra_len + comment_len
	return result


# ───────────────────────── 클립보드 ─────────────────────────

static func analyze_clipboard(text: String) -> Dictionary:
	var findings: Array = []
	for r in PatchiRules.clipboard_regexes():
		if r.search(text) != null:
			findings.append(_finding("clipboard.command", "danger", "이건 PC에서 프로그램을 내려받아 실행하는 명령어야. 'Win+R 누르고 붙여넣기' 하라는 화면이 이런 걸 시키면 전부 가짜야!"))
			break
	return {"subject": "클립보드", "verdict": verdict_of(findings), "findings": findings}
