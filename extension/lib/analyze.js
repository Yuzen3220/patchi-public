// 판정 규칙 (C# Patchi.Core 와 같은 rules.json 을 쓴다).
// 확장 프로그램은 모든 판정을 로컬에서 한다. 방문 주소를 서버로 보내지 않는다.

export const Verdict = Object.freeze({
  NoKnownIssue: 'NoKnownIssue',
  Unknown: 'Unknown',
  Caution: 'Caution',
  Danger: 'Danger',
});

export const VerdictLabel = {
  NoKnownIssue: '확인된 문제 없음',
  Unknown: '처음 보는 파일',
  Caution: '주의',
  Danger: '위험',
};

function verdictOf(findings, whenClean = Verdict.NoKnownIssue) {
  if (findings.some((f) => f.severity === 'danger')) return Verdict.Danger;
  if (findings.some((f) => f.severity === 'caution')) return Verdict.Caution;
  return whenClean;
}

export function registrableDomain(host, rules) {
  host = host.toLowerCase().replace(/\.$/, '');
  if (isIp(host)) return host;
  const labels = host.split('.');
  if (labels.length <= 2) return host;
  const lastTwo = labels.slice(-2).join('.');
  const take = rules.multiPartSuffixes.includes(lastTwo) ? 3 : 2;
  return labels.slice(-take).join('.');
}

function isIp(host) {
  return /^\d{1,3}(\.\d{1,3}){3}$/.test(host) || host.startsWith('[');
}

function firstLabel(domain) {
  const i = domain.indexOf('.');
  return i < 0 ? domain : domain.slice(0, i);
}

function normalizeHomoglyphs(s) {
  return s.replaceAll('rn', 'm').replaceAll('vv', 'w').replaceAll('0', 'o').replaceAll('1', 'l').replaceAll('3', 'e').replaceAll('5', 's');
}

export function levenshtein(a, b) {
  let prev = Array.from({ length: b.length + 1 }, (_, j) => j);
  for (let i = 1; i <= a.length; i++) {
    const cur = [i];
    for (let j = 1; j <= b.length; j++) {
      cur[j] = Math.min(cur[j - 1] + 1, prev[j] + 1, prev[j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
    }
    prev = cur;
  }
  return prev[b.length];
}

function officialBrand(registrable, rules) {
  return rules.brands.find((b) => b.domains.includes(registrable)) ?? null;
}

function lookalikeBrand(host, registrable, rules) {
  const label = firstLabel(registrable);
  const normalized = normalizeHomoglyphs(label);
  const hostLabels = host.split('.');
  for (const brand of rules.brands) {
    for (const target of brand.lookalikeTargets) {
      if (normalized === target && label !== target) return brand;
      const max = target.length >= 8 ? 2 : 1;
      if (label.length >= 6) {
        const d = levenshtein(label, target);
        if (d > 0 && d <= max) return brand;
      }
      if (label !== target && label.includes(target) && label.includes('-')) return brand;
      if (hostLabels.length > 2 && hostLabels.slice(0, -2).includes(target)) return brand;
    }
  }
  return null;
}

/** 주소 규칙. URL 클래스가 퓨니코드로 바꿔 주므로 host 는 항상 ASCII 다. */
export function analyzeUrl(rawUrl, rules) {
  const findings = [];
  let url;
  try {
    url = new URL(rawUrl.includes('://') ? rawUrl : `http://${rawUrl}`);
    if (!['http:', 'https:'].includes(url.protocol) || !url.hostname) throw new Error('scheme');
  } catch {
    findings.push({ code: 'url.invalid', severity: 'caution', reason: '주소 형식이 이상해서 제대로 읽을 수가 없어.' });
    return { subject: rawUrl, verdict: Verdict.Caution, findings };
  }

  const host = url.hostname.toLowerCase().replace(/\.$/, '');
  const registrable = registrableDomain(host, rules);
  const official = officialBrand(registrable, rules);

  if (isIp(host)) findings.push({ code: 'url.ip', severity: 'caution', reason: '도메인 이름 대신 숫자 IP 주소로 된 링크야.' });
  if (host.split('.').some((l) => l.startsWith('xn--')))
    findings.push({ code: 'url.punycode', severity: 'caution', reason: '주소에 특수 문자가 섞여 있어. 다른 사이트처럼 보이게 만든 주소일 수 있어.' });
  if (rules.shorteners.includes(registrable) || rules.shorteners.includes(host))
    findings.push({ code: 'url.shortener', severity: 'caution', reason: '단축 URL이라 진짜 도착지가 가려져 있어.' });
  if (url.username || url.password)
    findings.push({ code: 'url.userinfo', severity: 'danger', reason: `주소에 '@'가 숨어 있어. 실제로는 ${host}(으)로 가.` });

  const tld = registrable.includes('.') ? registrable.slice(registrable.lastIndexOf('.') + 1) : '';
  if (rules.suspiciousTlds.includes(tld))
    findings.push({ code: 'url.tld', severity: 'caution', reason: `.${tld} 주소는 피싱에 자주 쓰여.` });

  if (!official) {
    const look = lookalikeBrand(host, registrable, rules);
    if (look)
      findings.push({ code: 'url.lookalike', severity: 'danger', reason: `${look.name} 공식 주소가 아닌데 ${look.name}처럼 보이게 만든 주소야 (${registrable}).` });
  }

  return { subject: url.href, verdict: verdictOf(findings), findings, registrable };
}

/** 파일 이름 규칙 (다운로드 시작 시점, 내용은 아직 없음). */
export function analyzeFileName(fileName, rules) {
  const findings = [];
  const base = fileName.split(/[\\/]/).pop() ?? fileName;
  const ext = extOf(base);
  const inner = extOf(base.slice(0, base.length - ext.length));
  const exe = rules.executableExtensions.includes(ext);
  const risky = rules.riskyExtensions.includes(ext);

  if ((exe || risky) && rules.decoyExtensions.includes(inner))
    findings.push({ code: 'file.double_ext', severity: 'danger', reason: `'${base}'은(는) ${inner} 문서인 척하지만 실제로는 ${ext} 파일이야.` });
  else if (risky) findings.push({ code: 'file.risky_type', severity: 'caution', reason: `${ext} 파일은 악성코드가 자주 숨는 형식이야.` });
  else if (exe) findings.push({ code: 'file.executable', severity: 'info', reason: `${ext} 파일은 열면 프로그램이 바로 실행돼.` });

  return { subject: base, verdict: verdictOf(findings, exe || risky ? Verdict.Unknown : Verdict.NoKnownIssue), findings };
}

function extOf(name) {
  const i = name.lastIndexOf('.');
  return i <= 0 ? '' : name.slice(i).toLowerCase();
}

/** 다운로드 한 건: 받는 주소 + 파일 이름. */
export function analyzeDownload({ url, referrer, filename }, rules) {
  const name = filename || decodeURIComponent(new URL(url).pathname.split('/').pop() || '');
  const file = analyzeFileName(name, rules);
  const src = analyzeUrl(url, rules);
  const ref = referrer ? analyzeUrl(referrer, rules) : null;
  const findings = [
    ...file.findings,
    ...src.findings.filter((f) => f.severity !== 'info').map((f) => ({ ...f, reason: `받는 곳: ${f.reason}` })),
    ...(ref ? ref.findings.filter((f) => f.severity === 'danger').map((f) => ({ ...f, reason: `링크가 있던 페이지: ${f.reason}` })) : []),
  ];
  return { subject: name, verdict: verdictOf(findings, file.verdict), findings };
}

/** 사칭 로그인 페이지: 화면은 유명 서비스인데 도메인이 공식이 아님. */
export function analyzeLoginPage({ url, hasPasswordField, brandText }, rules) {
  const base = analyzeUrl(url, rules);
  const findings = [...base.findings];
  if (hasPasswordField && base.registrable) {
    const text = (brandText || '').toLowerCase();
    const claimed = rules.brands.find((b) => b.keywords.some((k) => text.includes(k.toLowerCase())));
    if (claimed && !claimed.domains.includes(base.registrable))
      findings.push({
        code: 'page.impersonation',
        severity: 'danger',
        reason: `화면은 ${claimed.name} 로그인처럼 생겼는데 주소는 ${claimed.name} 공식 주소가 아니야 (${base.registrable}). 비밀번호 넣지 마!`,
      });
  }
  return { subject: url, verdict: verdictOf(findings), findings };
}

/** 클립보드 명령어 주입 ("Win+R 누르고 Ctrl+V"). */
export function analyzeClipboard(text, rules) {
  const hit = rules.clipboardCommandPatterns.some((p) => new RegExp(p, 'i').test(text));
  const findings = hit
    ? [{ code: 'clipboard.command', severity: 'danger', reason: "웹페이지가 몰래 클립보드에 명령어를 넣었어. 'Win+R 누르고 붙여넣기' 하라는 화면은 전부 가짜야!" }]
    : [];
  return { subject: '클립보드', verdict: verdictOf(findings), findings };
}
