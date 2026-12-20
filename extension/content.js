// 콘텐츠 스크립트: 사칭 로그인 페이지 탐지 + 클립보드 경고 표시.
(() => {
  let warned = false;

  function brandText() {
    const parts = [
      document.title,
      document.querySelector('meta[property="og:site_name"]')?.content,
      document.querySelector('meta[property="og:title"]')?.content,
      ...[...document.querySelectorAll('h1, h2, header img[alt], form img[alt], img[alt*="logo" i]')]
        .slice(0, 10)
        .map((e) => e.alt || e.textContent),
    ];
    return parts.filter(Boolean).join(' ').slice(0, 600);
  }

  async function checkPage() {
    if (warned) return;
    const hasPasswordField = !!document.querySelector('input[type="password"]');
    if (!hasPasswordField) return;
    const result = await chrome.runtime.sendMessage({ type: 'page', url: location.href, hasPasswordField, brandText: brandText() });
    if (result?.verdict === 'Danger') showWarning('여기에 비밀번호 넣지 마!', result.findings);
  }

  // 비밀번호 입력란이 나중에 생기는 페이지(SPA)도 있어서, 입력란에 포커스가 갈 때 한 번 더 본다
  document.addEventListener('focusin', (e) => {
    if (e.target instanceof HTMLInputElement && e.target.type === 'password') checkPage();
  }, true);
  checkPage();

  window.addEventListener('message', async (e) => {
    if (e.source !== window || e.data?.__patchi !== 'clipboard') return;
    const result = await chrome.runtime.sendMessage({ type: 'clipboard', text: e.data.text });
    if (result?.verdict === 'Danger') {
      showWarning('붙여 넣지 마! 가짜 인증 화면이야', [
        ...result.findings,
        { reason: '클립보드에 들어가려던 명령어는 패치가 경고 문구로 바꿔 놨어.' },
      ]);
    }
  });

  function showWarning(title, findings) {
    warned = true;
    document.getElementById('patchi-guard')?.remove();
    const host = document.createElement('div');
    host.id = 'patchi-guard';
    const root = host.attachShadow({ mode: 'closed' });
    root.innerHTML = `
      <style>
        .back { position: fixed; inset: 0; z-index: 2147483647; background: rgba(20, 22, 30, .78);
                display: flex; align-items: center; justify-content: center; font-family: 'Malgun Gothic', sans-serif; }
        .card { background: #1d2230; color: #fff; border: 3px solid #e63946; border-radius: 16px;
                max-width: 440px; padding: 24px 26px; box-shadow: 0 12px 40px rgba(0,0,0,.5); }
        .who { font-size: 13px; opacity: .7; margin-bottom: 4px; }
        h1 { font-size: 22px; margin: 0 0 12px; color: #ffd166; }
        ul { padding-left: 18px; margin: 0 0 18px; line-height: 1.55; font-size: 14px; }
        .row { display: flex; gap: 8px; }
        button { flex: 1; padding: 10px; border-radius: 8px; border: 0; font-size: 14px; cursor: pointer; }
        .leave { background: #e63946; color: #fff; font-weight: bold; }
        .stay { background: transparent; color: #aaa; border: 1px solid #555; }
      </style>
      <div class="back"><div class="card">
        <div class="who">패치</div>
        <h1></h1>
        <ul></ul>
        <div class="row"><button class="leave">이 페이지 나가기</button><button class="stay">알고 있어, 계속</button></div>
      </div></div>`;
    root.querySelector('h1').textContent = title;
    const ul = root.querySelector('ul');
    for (const f of findings) {
      const li = document.createElement('li');
      li.textContent = f.reason;
      ul.append(li);
    }
    root.querySelector('.leave').onclick = () => { location.replace('about:blank'); };
    root.querySelector('.stay').onclick = () => host.remove();
    document.documentElement.append(host);
  }
})();
