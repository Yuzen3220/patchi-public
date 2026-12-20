import { analyzeDownload, analyzeLoginPage, analyzeClipboard, Verdict } from './lib/analyze.js';

let rulesPromise = null;
const rules = () => (rulesPromise ??= fetch(chrome.runtime.getURL('rules.json')).then((r) => r.json()));

const handled = new Set();

// ── 다운로드: 위험·주의면 일시정지하고 경고 화면을 띄운다 ──────────────────
async function inspectDownload(item) {
  if (handled.has(item.id) || !item.url || item.url.startsWith('blob:') || item.url.startsWith('data:')) return;
  const result = analyzeDownload(
    { url: item.finalUrl || item.url, referrer: item.referrer, filename: item.filename },
    await rules(),
  );
  if (result.verdict !== Verdict.Danger && result.verdict !== Verdict.Caution) return;

  handled.add(item.id);
  let paused = true;
  try {
    await chrome.downloads.pause(item.id);
  } catch {
    paused = false; // 이미 끝난 작은 파일 — 경고 화면에서 지울 수 있게 한다
  }
  await chrome.storage.session.set({ [`dl:${item.id}`]: { result, paused, url: item.finalUrl || item.url } });
  await chrome.tabs.create({ url: chrome.runtime.getURL(`warning.html?id=${item.id}`) });
}

chrome.downloads.onCreated.addListener(inspectDownload);

// 처음에는 파일 이름이 비어 있는 경우가 많아서, 이름이 정해지면 다시 본다
chrome.downloads.onChanged.addListener(async (delta) => {
  if (!delta.filename?.current || handled.has(delta.id)) return;
  const [item] = await chrome.downloads.search({ id: delta.id });
  if (item) inspectDownload(item);
});

// ── 콘텐츠 스크립트 요청 ────────────────────────────────────────────
chrome.runtime.onMessage.addListener((msg, _sender, reply) => {
  (async () => {
    const r = await rules();
    if (msg.type === 'page') reply(analyzeLoginPage(msg, r));
    else if (msg.type === 'clipboard') reply(analyzeClipboard(msg.text, r));
    else if (msg.type === 'download-decision') {
      const { id, action } = msg;
      if (action === 'resume') await chrome.downloads.resume(id);
      else if (action === 'cancel') await chrome.downloads.cancel(id).catch(() => {});
      else if (action === 'delete') await chrome.downloads.removeFile(id).catch(() => {});
      await chrome.storage.session.remove(`dl:${id}`);
      reply({ ok: true });
    }
  })();
  return true; // 비동기 응답
});
