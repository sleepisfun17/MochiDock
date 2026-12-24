'use strict';
const $ = id => document.getElementById(id);
const MAX_FILES = 10, MAX_FILE = 536870912, MAX_TOTAL = 1073741824, APPROVAL_MS = 60000;

// The secret arrives after the # of the link. It is taken out of the address bar and kept for this tab only, so a refresh still works.
let token = location.hash.slice(1);
try { if (token) sessionStorage.setItem('drop', token); else token = sessionStorage.getItem('drop') || ''; } catch { }
history.replaceState(null, '', location.pathname);

class Ended extends Error { }
class Offline extends Error { }

async function call(path, options = {}) {
  let response;
  try { response = await fetch(path, { ...options, headers: { ...options.headers, Authorization: 'Bearer ' + token } }); }
  catch { throw new Offline('Your PC did not answer.'); }
  let data = {};
  try { data = await response.json(); } catch { }
  if (response.status === 403) throw new Ended();
  if (!response.ok) throw new Error(data.error || 'Your PC refused this (' + response.status + ').');
  return data;
}
const post = (path, body) => call(path, body === undefined ? { method: 'POST' } : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
const wait = ms => new Promise(done => setTimeout(done, ms));

function el(tag, className, text) {
  const e = document.createElement(tag);
  if (className) e.className = className;
  if (text !== undefined) e.textContent = text;
  return e;
}
function icon(name) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg'), use = document.createElementNS('http://www.w3.org/2000/svg', 'use');
  use.setAttribute('href', '#i-' + name);
  svg.append(use);
  return svg;
}
function size(n) {
  return n < 1024 ? n + ' B' : n < 1048576 ? Math.round(n / 1024) + ' KB' : n < 1073741824 ? (n / 1048576).toFixed(1) + ' MB' : (n / 1073741824).toFixed(2) + ' GB';
}
const plural = (n, word) => n + ' ' + word + (n === 1 ? '' : 's');
function kind(name) {
  const dot = name.lastIndexOf('.');
  return el('span', 'kind', dot > 0 && name.length - dot <= 6 ? name.slice(dot + 1).toUpperCase() : 'FILE');
}
function note(id, text, bad) {
  $(id).hidden = !text;
  $(id).textContent = text || '';
  $(id).classList.toggle('bad', !!bad);
}

// ---- Tabs
const tabs = ['send', 'get'];
function showTab(name, focus) {
  document.body.dataset.tab = name;
  for (const t of tabs) {
    $('tab-' + t).setAttribute('aria-selected', t === name);
    $('tab-' + t).tabIndex = t === name ? 0 : -1;
  }
  if (focus) $('tab-' + name).focus();
}
for (const t of tabs) {
  $('tab-' + t).onclick = () => showTab(t);
  $('tab-' + t).onkeydown = e => { if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') showTab(tabs.find(o => o !== t), true); };
}

// ---- Connection
let away = '', misses = 0, look = null;
function showAway(kindOfAway) {
  if (away === kindOfAway) return;
  away = kindOfAway;
  $('main').hidden = !!away;
  $('away').hidden = !away;
  $('retry').hidden = away !== 'offline';
  $('connection').textContent = away === 'ended' ? 'Not connected' : away ? 'Your PC does not answer' : 'Connected to your PC';
  if (!away) return;
  $('awayTitle').textContent = away === 'ended' ? 'This link has ended' : 'Can’t reach your PC';
  $('awayText').textContent = away === 'ended'
    ? 'Press Start Phone Drop on your PC, then scan the new code with your camera.'
    : 'Check that Phone Drop is running and that this device is on the same Wi-Fi.';
  $('awayTitle').focus();
}
function lost(error) {
  if (error instanceof Ended) showAway('ended');
  else if (error instanceof Offline) showAway('offline');
  return error instanceof Ended || error instanceof Offline;
}
function useLook(version) {
  if (look !== null && look !== version) {
    $('theme').href = '/theme.css?v=' + version;
    for (const img of document.querySelectorAll('img[data-mood]')) img.src = '/mascot-' + img.dataset.mood + '.png?v=' + version;
  }
  look = version;
  colorBrowser();
}
function colorBrowser() { document.querySelector('meta[name=theme-color]').content = getComputedStyle(document.documentElement).getPropertyValue('--surface').trim() || '#000'; }
$('theme').onload = colorBrowser;

// ---- Sending
let items = [], phase = 'pick', upload = null, stopped = false;   // phase: pick, waiting, sending, done, failed
const problem = (item, index, total) => item.file.size > MAX_FILE ? 'Too large, 512 MB at most' : index >= MAX_FILES ? 'Only 10 files at a time' : total > MAX_TOTAL ? 'More than 1 GB together' : '';
function check() {
  let index = 0, total = 0;
  for (const item of items) {
    if (item.state === 'sent') continue;
    item.problem = problem(item, index, total + item.file.size);
    if (!item.problem) { index++; total += item.file.size; }
  }
}
const ready = () => items.filter(i => i.state !== 'sent' && !i.problem);

function thumbnail(item) {
  const box = kind(item.file.name);
  if (!item.file.type.startsWith('image/') || item.file.size > 30000000) return box;
  const label = box.textContent, img = el('img');
  img.alt = '';
  item.url = URL.createObjectURL(item.file);
  img.onerror = () => box.replaceChildren(label);   // a format this browser cannot show
  img.src = item.url;
  box.replaceChildren(img);
  return box;
}
function add(files) {
  if (phase === 'waiting' || phase === 'sending' || !files.length) return;
  if (phase === 'done') clear();
  for (const file of files) items.push(build({ file, state: 'new', sent: 0 }));
  phase = 'pick';
  draw();
}
function forget(item) { if (item.url) URL.revokeObjectURL(item.url); item.row.remove(); }
function clear() { items.forEach(forget); items = []; }
function build(item) {
  const row = el('li', 'row'), middle = el('div', 'grow');
  item.meta = el('div', 'meta');
  item.bar = el('div', 'bar');
  item.bar.append(el('i'));
  item.end = el('div');
  middle.append(el('div', 'name', item.file.name), item.meta, item.bar);
  row.append(thumbnail(item), middle, item.end);
  item.row = row;
  item.remove = el('button', 'icon');
  item.remove.append(icon('x'));
  item.remove.setAttribute('aria-label', 'Remove ' + item.file.name);
  item.remove.onclick = () => { forget(item); items = items.filter(i => i !== item); if (!items.length) phase = 'pick'; draw(); };
  $('list').append(row);
  return item;
}
function drawItem(item) {
  const sending = item.state === 'sending', bad = item.problem || (item.state === 'failed' ? 'Not sent' : '');
  const percent = item.file.size ? Math.floor(item.sent * 100 / item.file.size) : 100;
  item.meta.textContent = bad || (sending ? 'Sending, ' + percent + '%' : size(item.file.size));
  item.meta.classList.toggle('bad', !!bad);
  item.bar.hidden = !sending;
  item.bar.firstChild.style.transform = 'scaleX(' + percent / 100 + ')';
  const end = item.state === 'sent' ? 'sent' : phase === 'pick' || phase === 'failed' ? 'remove' : '';
  if (item.shown === end) return;
  item.shown = end;
  if (end === 'sent') { const s = el('span', 'state good'); s.append(icon('ok'), 'Sent'); item.end.replaceChildren(s); }
  else item.end.replaceChildren(...(end ? [item.remove] : []));
}
function hero(mood, title, text) {
  const fresh = $('hero').hidden || $('heroTitle').textContent !== title;
  $('hero').hidden = !mood;
  if (!mood) return;
  $('heroMascot').dataset.mood = mood;
  const src = '/mascot-' + mood + '.png' + (look === null ? '' : '?v=' + look);
  if ($('heroMascot').getAttribute('src') !== src) $('heroMascot').src = src;
  $('heroTitle').textContent = title;
  $('heroText').textContent = text;
  if (fresh) $('heroTitle').focus({ preventScroll: true });
}
function draw(message) {
  check();
  const sent = items.filter(i => i.state === 'sent').length, next = ready(), busy = phase === 'waiting' || phase === 'sending';
  items.forEach(drawItem);
  $('files').hidden = !items.length;
  $('filesTitle').textContent = phase === 'sending' ? sent + ' of ' + (sent + next.length) + ' sent' : phase === 'done' ? plural(sent, 'file') + ' sent' : plural(items.length, 'file');
  $('filesSize').textContent = size(items.filter(i => i.state === 'sent' || !i.problem).reduce((n, i) => n + i.file.size, 0));
  $('go').hidden = phase === 'done';
  $('go').className = busy ? 'big soft' : 'big';
  $('go').disabled = !busy && !next.length;
  $('go').textContent = phase === 'waiting' ? 'Cancel request' : phase === 'sending' ? 'Stop sending' : phase === 'failed' ? 'Try again' : next.length ? 'Send ' + plural(next.length, 'file') : 'Nothing to send';
  $('pick').hidden = busy;
  $('pick').className = items.length && phase !== 'done' ? 'big soft' : 'big';
  $('pick').lastElementChild.textContent = phase === 'done' ? 'Send more files' : items.length ? 'Add more files' : 'Choose files';
  $('limits').hidden = !!items.length;
  $('textCard').hidden = phase === 'waiting' || phase === 'done';
  note('filesNote', message, true);
  if (phase === 'done') hero('happy', 'Sent to your PC', 'Find ' + (sent === 1 ? 'it' : 'them') + ' on the File shelf in MochiDock.');
  else if (phase !== 'waiting') hero('');
}
function put(item, path) {
  return new Promise((done, fail) => {
    const request = upload = new XMLHttpRequest();
    request.open('POST', path);
    request.setRequestHeader('Authorization', 'Bearer ' + token);
    request.upload.onprogress = e => { item.sent = Math.min(e.loaded, item.file.size); drawItem(item); };
    request.onload = () => {
      if (request.status === 200) return done();
      if (request.status === 403) return fail(new Ended());
      let error = '';
      try { error = JSON.parse(request.responseText).error; } catch { }
      fail(new Error(error || 'Your PC refused this file (' + request.status + ').'));
    };
    request.onerror = () => fail(new Error('The connection was interrupted.'));
    request.onabort = () => fail(new Error('Stopped.'));
    request.send(item.file);
  });
}
async function send() {
  const batch = ready();
  if (!batch.length) return;
  for (const item of batch) { item.state = 'new'; item.sent = 0; }
  stopped = false;
  phase = 'waiting';
  let id = '';
  const bar = $('heroBar').firstElementChild, started = Date.now();
  const count = () => {
    const left = Math.max(0, APPROVAL_MS - (Date.now() - started));
    hero('waiting', 'Waiting for your PC', 'Press Approve in MochiDock. This request ends in ' + plural(Math.ceil(left / 1000), 'second') + '.');
    bar.style.transform = 'scaleX(' + left / APPROVAL_MS + ')';
  };
  draw();
  $('heroBar').hidden = false;
  count();
  try {
    id = (await post('/requests', batch.map(i => ({ name: i.file.name, size: i.file.size })))).id;
    cancel = () => { stopped = true; upload?.abort(); post('/requests/' + id + '/cancel').catch(() => { }); };
    if (stopped) cancel();
    for (let state = 'pending', missed = 0; state !== 'approved';) {
      for (let i = 0; i < 4 && !stopped; i++) { count(); await wait(250); }
      if (stopped) throw new Error('');
      try { state = (await call('/requests/' + id)).state; missed = 0; }
      catch (e) { if (!(e instanceof Offline) || ++missed > 3) throw e; }   // a phone's Wi-Fi may skip a beat
      if (state === 'rejected') throw new Error('Your PC said no to these files.');
      if (state !== 'pending' && state !== 'approved') throw new Error('Nobody approved it in time. Try again.');
    }
    phase = 'sending';
    $('heroBar').hidden = true;
    for (const [index, item] of batch.entries()) {
      if (stopped) throw new Error('');
      item.state = 'sending';
      draw();
      await put(item, '/uploads/' + id + '/' + index);
      item.state = 'sent';
    }
    phase = 'done';
    draw();
  } catch (error) {
    for (const item of batch) if (item.state === 'sending') item.state = stopped ? 'new' : 'failed';
    phase = stopped ? 'pick' : 'failed';
    lost(error);
    draw(stopped ? '' : error.message || 'The files were not sent.');
  } finally {
    $('heroBar').hidden = true;
    upload = null;
    cancel = () => { stopped = true; };
  }
}
let cancel = () => { stopped = true; };
$('go').onclick = () => { if (phase === 'waiting' || phase === 'sending') cancel(); else send(); };
$('pick').onclick = () => $('picker').click();
$('picker').onchange = () => { add([...$('picker').files]); $('picker').value = ''; };
window.addEventListener('beforeunload', e => { if (phase === 'sending') e.preventDefault(); });
const hasFiles = e => e.dataTransfer && [...e.dataTransfer.types].includes('Files');
document.addEventListener('dragover', e => { if (hasFiles(e)) { e.preventDefault(); document.body.classList.add('dragging'); } });
document.addEventListener('dragleave', e => { if (!e.relatedTarget) document.body.classList.remove('dragging'); });
document.addEventListener('drop', e => { if (hasFiles(e)) { e.preventDefault(); document.body.classList.remove('dragging'); add([...e.dataTransfer.files]); } });

// ---- Text
$('note').oninput = () => { $('sendNote').disabled = !$('note').value.trim(); note('noteStatus', ''); };
$('textCard').onsubmit = async e => {
  e.preventDefault();
  $('sendNote').disabled = true;
  try {
    await post('/text', $('note').value);
    $('note').value = '';
    note('noteStatus', 'Copied on your PC. Press Ctrl+V there.');
  } catch (error) {
    lost(error);
    note('noteStatus', error.message, true);
    $('sendNote').disabled = false;
  }
};

// ---- From the PC
function copy(text) {
  // The clipboard API needs HTTPS, which a page on your own network does not have.
  const box = el('textarea');
  box.value = text;
  box.readOnly = true;
  box.style.cssText = 'position:fixed;top:0;opacity:0';
  document.body.append(box);
  box.focus();
  box.setSelectionRange(0, text.length);
  let ok = false;
  try { ok = document.execCommand('copy'); } catch { }
  box.remove();
  return ok;
}
function textItem(text) {
  const li = el('li'), acts = el('div', 'acts'), button = el('button', '', 'Copy');
  button.onclick = () => { button.textContent = copy(text) ? 'Copied' : 'Hold the text to copy it'; button.focus(); setTimeout(() => button.textContent = 'Copy', 2500); };
  acts.append(button);
  if (/^https?:\/\/\S+$/i.test(text)) {
    const a = el('a', 'link', 'Open link');
    a.href = text;
    a.target = '_blank';
    a.rel = 'noopener noreferrer';
    acts.append(a);
  }
  li.append(el('div', 'text', text), acts);
  return li;
}
function fileItem(file) {
  const li = el('li', 'row'), middle = el('div', 'grow'), button = el('button', 'icon');
  middle.append(el('div', 'name', file.name), el('div', 'meta', size(file.size)));
  button.append(icon('down'));
  button.setAttribute('aria-label', 'Download ' + file.name);
  button.onclick = async () => {
    button.disabled = true;
    try {
      const a = el('a');
      a.href = (await post('/files/' + file.id + '/ticket')).path;
      a.download = file.name;
      document.body.append(a);
      a.click();
      a.remove();
      note('getStatus', 'Downloading ' + file.name + '. Keep Phone Drop running until it is saved.');
    } catch (error) { lost(error); note('getStatus', error.message, true); }
    finally { button.disabled = false; }
  };
  li.append(kind(file.name), middle, button);
  return li;
}
let listed = null;
async function refresh(quiet) {
  try {
    const data = await call(quiet ? '/files?quiet=1' : '/files');
    misses = 0;
    showAway('');
    $('connection').textContent = 'Connected to your PC';
    useLook(data.look);
    const signature = JSON.stringify([data.files, data.texts]);
    if (signature === listed) return;   // nothing is redrawn under a finger
    listed = signature;
    const count = data.files.length + data.texts.length;
    $('shared').replaceChildren(...data.texts.map(textItem), ...data.files.map(fileItem));
    $('nothing').hidden = count > 0;
    $('count').hidden = !count;
    $('count').textContent = count;
    note('getStatus', '');
  } catch (error) {
    if (error instanceof Ended || !quiet || ++misses > 1) lost(error);
  }
}
$('retry').onclick = () => refresh();
document.addEventListener('visibilitychange', () => { if (!document.hidden && away !== 'ended') refresh(); });
setInterval(() => { if (!document.hidden && away !== 'ended') refresh(true); }, 4000);

draw();
if (token) refresh(); else showAway('ended');
