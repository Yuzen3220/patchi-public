import { VerdictLabel } from './lib/analyze.js';

const id = Number(new URLSearchParams(location.search).get('id'));
const data = (await chrome.storage.session.get(`dl:${id}`))[`dl:${id}`];
const $ = (s) => document.getElementById(s);

if (!data) {
  $('title').textContent = '이미 처리한 다운로드야';
  $('cancel').hidden = $('resume').hidden = true;
} else {
  const { result, paused } = data;
  if (result.verdict === 'Danger') {
    $('card').classList.add('danger');
    $('title').textContent = '잠깐! 이 파일 받으면 안 될 것 같아';
  }
  $('file').textContent = result.subject;
  $('verdict').textContent = VerdictLabel[result.verdict];
  for (const f of result.findings) {
    const li = document.createElement('li');
    li.textContent = f.reason;
    $('reasons').append(li);
  }
  if (!paused) {
    // 멈추기 전에 이미 다 받아진 작은 파일
    $('title').textContent = '이미 받아진 파일이야. 열지 말고 지우자';
    $('cancel').textContent = '파일 지우기';
    $('resume').textContent = '그냥 둘래';
  }

  const decide = async (action) => {
    await chrome.runtime.sendMessage({ type: 'download-decision', id, action });
    window.close();
  };
  $('cancel').onclick = () => decide(paused ? 'cancel' : 'delete');
  $('resume').onclick = () => decide(paused ? 'resume' : 'keep');
}
