// 페이지 쪽(MAIN world)에서 클립보드 쓰기를 가로챈다.
// "Win+R 누르고 Ctrl+V" 가짜 인증 화면은 버튼을 누르면 명령어를 클립보드에 넣는다.
// 명령어로 보이면 클립보드에 넣지 않고 경고 문구로 바꾼 뒤, 콘텐츠 스크립트에 알린다.
//
// 이 파일은 chrome.* API 를 쓸 수 없어서 패턴을 직접 갖고 있다.
// rules.json 의 clipboardCommandPatterns 와 같아야 한다 (extension/test 에서 확인).
(() => {
  const PATTERNS = [
    "powershell",
    "\\bpwsh\\b",
    "mshta",
    "cmd(\\.exe)?\\s+/[ck]\\b",
    "rundll32",
    "regsvr32",
    "certutil",
    "bitsadmin",
    "\\biex\\b",
    "invoke-expression",
    "invoke-webrequest",
    "\\biwr\\b",
    "frombase64string",
    "\\s-e(nc|ncodedcommand)?\\s+[a-z0-9+/=]{20,}",
    "start-process",
    "\\b[wc]script\\b",
    "msiexec\\s.*https?:",
    "curl\\s.*\\|\\s*(sh|bash|cmd|powershell)"
  ];
  const regexes = PATTERNS.map((p) => new RegExp(p, 'i'));
  const SAFE_TEXT = '[패치] 이 페이지가 클립보드에 위험한 명령어를 넣으려 해서 막았어요. 실행 창(Win+R)에 아무것도 붙여 넣지 마세요.';
  const isCommand = (t) => typeof t === 'string' && regexes.some((r) => r.test(t));
  const report = (text) => window.postMessage({ __patchi: 'clipboard', text: String(text).slice(0, 2000) }, '*');

  const clip = globalThis.navigator?.clipboard;
  if (clip && clip.writeText) {
    const original = clip.writeText.bind(clip);
    clip.writeText = function (text) {
      if (isCommand(text)) {
        report(text);
        return original(SAFE_TEXT);
      }
      return original(text);
    };
  }

  const setData = DataTransfer.prototype.setData;
  DataTransfer.prototype.setData = function (format, data) {
    if (isCommand(data)) {
      report(data);
      return setData.call(this, format, SAFE_TEXT);
    }
    return setData.call(this, format, data);
  };

  // execCommand('copy'): 숨긴 textarea 를 선택해서 복사하는 방식. 복사 뒤에 내용을 확인한다.
  const exec = Document.prototype.execCommand;
  Document.prototype.execCommand = function (cmd, ...rest) {
    if (String(cmd).toLowerCase() === 'copy') {
      const el = document.activeElement;
      const selected = el && 'value' in el && typeof el.selectionStart === 'number'
        ? String(el.value).slice(el.selectionStart, el.selectionEnd)
        : String(document.getSelection() ?? '');
      if (isCommand(selected)) {
        report(selected);
        const ok = exec.call(this, cmd, ...rest);
        clip?.writeText?.(SAFE_TEXT).catch?.(() => {});
        return ok;
      }
    }
    return exec.call(this, cmd, ...rest);
  };
})();
