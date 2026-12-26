'use strict';
const $ = id => document.getElementById(id), $$ = (q, r = document) => [...r.querySelectorAll(q)];
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
let I, S, sel, cat = 'video', st = {}, tests = new Map(), runSel = null, runNums = [], seenResult = '', histOpen = null, spark = [], history_ = [], lastRun = '';

async function api(path, body) {
  const r = await fetch('/api/' + path, { method: body === undefined ? 'GET' : 'POST', headers: { 'X-Token': TOKEN, 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body) });
  const j = await r.json(); if (!r.ok) throw new Error(j.error || 'The app did not answer.'); return j;
}
const thumb = n => `thumbs/${String(n).padStart(3, '0')}.jpg`;
const num = (x, d = 1) => x == null ? '–' : Number(x).toFixed(d);
const clock = s => { s = Math.floor(s || 0); const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60; return (h ? h + ':' + String(m).padStart(2, '0') : m) + ':' + String(s % 60).padStart(2, '0'); };
const FPS = { '24000/1001': '23.976', '30000/1001': '29.97', '60000/1001': '59.94' }, CODEC = { h264: 'H.264', hevc: 'HEVC', mpeg2: 'MPEG-2' };

/* ---------- settings ---------- */
function fmtText() { return `${S.size.replace('x', ' × ')}, ${FPS[S.fps] || S.fps} fps, ${CODEC[S.codec]}, ${num(S.kbps / 1000, S.kbps % 1000 ? 1 : 0)} Mb/s`; }
let saveT; function save() { clearTimeout(saveT); saveT = setTimeout(() => api('settings', S).catch(() => { }), 200); }
async function flush() { clearTimeout(saveT); await api('settings', S); }
function showSettings() {
  for (const e of $$('[data-s]')) { const v = S[e.dataset.s]; if (e.type === 'checkbox') e.checked = !!v; else if (document.activeElement !== e) e.value = v ?? ''; }
  for (const e of $$('[data-n]')) if (document.activeElement !== e) e.value = (S.net || {})[e.dataset.n] ?? (e.dataset.n === 'burst' ? 1 : 0);
  for (const e of $$('[data-for]')) e.hidden = !e.dataset.for.split(' ').includes(S.proto);
  $('hostF').hidden ||= S.proto === 'srt' && S.mode === 'listener';
  $('more').textContent = fmtText() + (S.passphrase ? ', encrypted' : '') + (S.net ? ', network simulated' : '');
}
function bindSettings() {
  for (const e of $$('[data-s]')) e.addEventListener(e.tagName === 'SELECT' || e.type === 'checkbox' ? 'change' : 'input', () => {
    const k = e.dataset.s; let v = e.type === 'checkbox' ? e.checked : e.value;
    if (typeof S[k] === 'number' && e.type !== 'checkbox') { v = parseFloat(v); if (!isFinite(v)) return; }
    S[k] = v; if (k === 'proto' && v === 'file' && !S.seconds) S.seconds = 30; if (k === 'proto' && v !== 'file') S.seconds = 0;
    showSettings(); save(); drawSide();
  });
  for (const e of $$('[data-n]')) e.addEventListener('input', () => {
    const n = {}; for (const x of $$('[data-n]')) { const v = parseFloat(x.value) || 0; if (v && !(x.dataset.n === 'burst' && v <= 1)) n[x.dataset.n] = v; }
    S.net = Object.keys(n).some(k => k !== 'burst') ? n : null; showSettings(); save();
  });
}

/* ---------- library ---------- */
function drawCats() { $('cats').innerHTML = I.cats.map(c => `<button data-c="${c.id}" class="${c.id === cat && !$('q').value ? 'on' : ''}" title="${esc(c.blurb)}">${esc(c.name)}<i>${I.tests.filter(t => t.cat === c.id).length}</i></button>`).join(''); }
function drawGrid(top = true) {
  const words = $('q').value.trim().toLowerCase().split(/\s+/).filter(Boolean), hay = t => `${t.num} ${t.name} ${t.group} ${t.cat} ${t.what} ${t.look} ${t.sets} ${t.netText}`.toLowerCase();
  const list = I.tests.filter(t => words.length ? words.every(w => /^\d+$/.test(w) && w.length < 4 ? String(t.num) === w || t.name.toLowerCase().includes(w) : hay(t).includes(w)) : t.cat === cat);
  $('count').textContent = words.length ? `${list.length} found` : `${list.length} tests`;
  let h = '', g = null; for (const t of list) { const k = (words.length ? I.cats.find(c => c.id === t.cat).name + ': ' : '') + t.group; if (k !== g) { h += (g === null ? '' : '</div>') + `<h3>${esc(k)}</h3><div class="cards">`; g = k; } h += `<button class="card" data-t="${t.num}"><img loading="lazy" alt="" src="${thumb(t.num)}"><div><b>${t.num}</b>${esc(t.name)}</div></button>`; }
  $('grid').innerHTML = h ? h + '</div>' : '<div class="none">No test matches. Try a shorter word, such as "loss", "bars" or "5.1".</div>'; if (top) $('grid').scrollTop = 0; mark();
}
function mark() { const on = st.send?.running ? st.send.test : 0; for (const c of $$('.card')) { c.classList.toggle('on', +c.dataset.t === sel); c.classList.toggle('air', +c.dataset.t === on); } }
function pick(n) { sel = n; mark(); drawSide(); }

/* ---------- side panel ---------- */
let sideKey = '';
function drawSide() {
  const t = tests.get(sel), live = st.send?.running, onAir = live && st.send.test === sel, busy = st.run?.running, file = S.proto === 'file';
  const key = [sel, onAir, live, busy, file, st.send?.error].join(); if (key === sideKey) return drawLive(); sideKey = key;
  const go = busy ? '' : live ? (onAir ? '' : `<button class="btn go" id="sgo">Switch to this</button>`) : `<button class="btn go" id="sgo">${file ? 'Save file' : 'Send'}</button>`;
  $('side').innerHTML = `<div class="glass"><img class="pic" id="pic" alt="${esc(t.name)}" src="${thumb(t.num)}">
    <h2 class="t"><b>${t.num}</b>${esc(t.name)}</h2><p>${esc(t.what)}</p>${t.look ? `<p><strong>At the far end:</strong> ${esc(t.look)}</p>` : ''}
    ${t.sets ? `<p><strong>Sets:</strong> ${esc(t.sets)}</p>` : ''}${t.netText ? `<p><strong>Link:</strong> ${esc(t.netText)}</p>` : ''}${t.warn ? `<div class="warnbox">${esc(t.warn)}</div>` : ''}
    <div class="acts">${go}${live && !busy ? '<button class="btn stop" id="sstop">Stop</button>' : ''}${!live && !busy ? '<button class="btn" id="sloop" title="Sends this test over a real SRT link on this computer and measures it">Try it here</button>' : ''}</div>
    <div class="err" id="serr"></div>${busy ? '<p class="tip">An automatic run is sending. Stop it on the Auto run page.</p>' : ''}</div><div class="glass" id="live" hidden></div>`;
  $('sgo')?.addEventListener('click', start); $('sstop')?.addEventListener('click', stop); $('sloop')?.addEventListener('click', () => loop(sel)); drawLive();
}
async function start() { const e = $('serr'); e.textContent = ''; $('sgo').disabled = true; try { await flush(); spark = []; await api('start', { test: sel }); await poll(); } catch (x) { ($('serr') || e).textContent = x.message; } if ($('sgo')) $('sgo').disabled = false; }
async function stop() { try { await api('stop', {}); await poll(); } catch (x) { $('serr').textContent = x.message; } }
async function loop(n) { try { await flush(); await api('looptest', { test: n }); histOpen = null; tab('check'); await poll(); } catch (x) { $('serr').textContent = x.message; } }
const STATE = { connected: 'Connected', waiting: S => S.mode === 'listener' ? 'Waiting for them to connect' : 'Trying to connect', sending: 'Sending', writing: 'Writing', starting: 'Starting', done: 'Finished', saved: 'Saved' };
function sparkSvg(a) { if (a.length < 3) return ''; const m = Math.max(...a) * 1.15 || 1; return `<svg class="spark" viewBox="0 0 119 40" preserveAspectRatio="none" aria-hidden="true"><polyline fill="none" stroke="var(--a1)" stroke-width="1.6" vector-effect="non-scaling-stroke" points="${a.map((v, i) => `${i + 120 - a.length},${(39 - v / m * 37).toFixed(1)}`).join(' ')}"/></svg>`; }
function drawLive() {
  const s = st.send, el = $('live'); if (!el) return; if (!s || !(s.running || s.error || s.fileProgress >= 0)) { el.hidden = true; return; } el.hidden = false;
  if (s.running && s.test === sel) { const im = new Image(), p = $('pic'); im.onload = () => { if (p.isConnected && st.send?.test === sel) p.src = im.src; }; im.src = `/api/preview?t=${TOKEN}&n=${Date.now()}`; }
  const o = s.outputs || [], r = o.map(x => x.srt).filter(Boolean), q = r[0];
  const outs = o.slice(0, 6).map(x => { let t = STATE[x.state] ?? x.state; if (typeof t === 'function') t = t(S); if (x.srt && !x.srt.connected) t = x.srt.reject || STATE.waiting(S); const lvl = x.error ? 'error' : /connect(ed)$|Sending|Writing|Finished|Saved/i.test(t) && !/Trying|Waiting/.test(t) ? 'ok' : 'warn'; return `<div><span class="dot ${lvl}"></span><span>${esc(t)}: ${esc(x.target)}${x.error ? '. ' + esc(x.error) : ''}</span></div>`; }).join('');
  const kv = [['On air', `${s.test}, ${clock(s.testSeconds)}`], ['Stream', `${num(s.mbps, 2)} Mb/s`], ['Encoder', `${s.encoder}, ${num(s.speed, 2)}× speed`]];
  if (s.faults) kv.push(['Faults put in', s.faults]); if (s.nulls) kv.push(['Null packets', s.nulls.toLocaleString()]);
  if (q?.connected) kv.push(['Round trip', `${num(q.rttMs)} ms`], ['Latency agreed', `${q.latencyMs} ms`], ['Resent', `${q.retransmitted.toLocaleString()} of ${q.packets.toLocaleString()}`], ['Reported lost', q.reportedLost.toLocaleString()], ['Encrypted', q.encrypted ? 'Yes' : 'No']);
  if (q?.simLost) kv.push(['Lost on purpose', q.simLost.toLocaleString()]); if (s.net) kv.push(['Simulated link', s.net]);
  el.innerHTML = `${s.error ? `<div class="err">${esc(s.error)}</div>` : ''}${s.note ? `<div class="warnbox">${esc(s.note)}</div>` : ''}<div class="outs">${outs}</div>${s.fileProgress >= 0 && s.running ? `<div class="bar"><i style="width:${Math.min(100, s.fileProgress * 100)}%"></i></div>` : ''}${s.running ? sparkSvg(spark) : ''}<dl class="kv">${kv.map(([a, b]) => `<dt>${esc(a)}</dt><dd>${esc(b)}</dd>`).join('')}</dl><p class="tip" style="margin-top:9px">${esc(s.format)}</p>`;
}

/* ---------- check ---------- */
function checkForm() { const v = $('cfrom').value; for (const e of $$('[data-c]', $('p-check'))) e.hidden = !e.dataset.c.split(' ').includes(v); $('listenTip').textContent = `Point the sender, as caller, at ${(I.ips[0] || 'this computer')} port ${$('cport').value}. Over the internet, forward that UDP port to this computer.`; }
async function checkGo() {
  $('cerr').hidden = true; if (st.check) { await api('check/stop', {}); return; }
  const v = $('cfrom').value, p = $('cport').value, h = $('chost').value.trim(); const q = { seconds: +$('csec').value || 12, latency: +$('clat').value || 200, passphrase: $('cpass').value, streamId: v === 'call' ? $('csid').value : '' };
  q.url = v === 'listen' ? `srt://0.0.0.0:${p}?mode=listener` : v === 'call' ? (h ? `srt://${h}:${p}` : '') : v === 'url' ? $('curl').value.trim() : $('cfile').value.trim();
  if ((v === 'listen' || v === 'call') && q.passphrase && q.passphrase.length < 10) { err('cerr', 'The passphrase needs at least 10 characters.'); return; }
  try { histOpen = null; await flush(); await api('check', q); await poll(); } catch (x) { err('cerr', x.message); }
}
function err(id, m) { $(id).textContent = m; $(id).hidden = !m; }
const MARK = { ok: '✓', warn: '!', error: '✕', info: 'i' };
function syncPlot(r) {
  const p = r.syncPoints || []; if (p.length < 3) return ''; const x1 = Math.max(...p.map(a => a[0])), x0 = Math.min(...p.map(a => a[0])), m = Math.max(60, ...p.map(a => Math.abs(a[1]) * 1.2)), X = t => 40 + (t - x0) / (x1 - x0 || 1) * 640, Y = v => 60 - v / m * 50;
  return `<svg viewBox="0 0 700 124" role="img" aria-label="Lip sync over time" style="width:100%;max-width:820px;display:block;margin-top:14px"><rect x="40" width="640" y="${Y(Math.min(25, m))}" height="${Y(-25) - Y(25)}" fill="rgba(94,224,138,.12)"/><line x1="40" x2="680" y1="60" y2="60" stroke="#4a4672"/><g fill="#a9a5c4" font-size="11"><text x="34" y="15" text-anchor="end">+${m.toFixed(0)}</text><text x="34" y="64" text-anchor="end">0 ms</text><text x="34" y="113" text-anchor="end">−${m.toFixed(0)}</text><text x="680" y="122" text-anchor="end">${(x1 - x0).toFixed(0)} s. Above zero, sound is late.</text></g>${p.map(a => `<circle cx="${X(a[0]).toFixed(1)}" cy="${Y(a[1]).toFixed(1)}" r="3.4" fill="var(--a1)"/>`).join('')}</svg>`;
}
function resultHtml(r, btn = true) {
  let g = '', rows = ''; for (const i of r.items || []) { if (i.group !== g) { g = i.group; rows += `<tr class="g"><td colspan="3">${esc(g)}</td></tr>`; } rows += `<tr><td>${esc(i.name)}</td><td class="v lvl-${i.level === 'info' ? 'x' : i.level}">${esc(i.value)}</td><td class="n">${esc(i.note)}</td></tr>`; }
  const big = []; if (r.syncMs != null) big.push([`${r.syncMs > 0 ? '+' : ''}${num(r.syncMs, 0)} ms`, 'Lip sync, sound late is +']); if (r.delayMs != null) big.push([r.delayMs > 9999 ? num(r.delayMs / 1000) + ' s' : num(r.delayMs, 0) + ' ms', 'Delay, start to finish']); if (r.lost != null) big.push([r.lost, 'Lost frames']); if (r.repeated != null) big.push([r.repeated, 'Repeated frames']);
  return `<div class="glass"><div class="verdict"><div class="mark ${r.level}">${MARK[r.level] || 'i'}</div><div><h2>${esc(r.verdict)}</h2><div class="sub">${r.test ? `Test ${r.test}, ${esc(r.testName)}. ` : ''}${esc(r.source)}</div></div>${btn ? '<button class="btn small" id="crep">Save report</button>' : ''}</div>${big.length ? `<div class="big">${big.map(([a, b]) => `<div><b>${a}</b>${b}</div>`).join('')}</div>` : ''}${syncPlot(r)}</div>${rows ? `<div class="glass"><table>${rows}</table></div>` : ''}`;
}
function drawCheck() {
  const c = st.check, r = histOpen ?? st.result; $('cgo').textContent = c ? 'Stop' : 'Start check'; $('cgo').classList.toggle('stop', false);
  const key = c ? 'c' + JSON.stringify(c) : 'r' + (r ? r.when + r.source : '') + history_.length; if (key === seenResult) return; seenResult = key; let h = '';
  if (c) { h = `<div class="glass"><div class="verdict"><h2>${esc(c.stage || 'Starting')}</h2></div><div class="bar"><i style="width:${Math.round(c.progress * 100)}%"></i></div>${c.srt?.connected ? `<p class="tip">SRT connected. ${num(c.srt.mbps, 2)} Mb/s, round trip ${num(c.srt.rttMs)} ms, ${c.srt.retransmitted} packets resent.</p>` : ''}</div>`; }
  else if (r) h = resultHtml(r, !histOpen);
  else h = `<div class="glass"><h2 style="text-transform:none;letter-spacing:0;font-size:17px">What you get</h2><p>Lip sync to the millisecond, delay from sender to here, lost and repeated frames, picture levels and shift, which sound channel is which and how loud it is, stream errors, and SRT loss and resends.</p><p>To see it work without a second computer, pick any test on the Send page and press "Try it here".</p></div>`;
  if (history_.length > 1 && !c) h += `<div class="glass"><h2>Earlier checks</h2><table>${history_.map((x, i) => `<tr class="pick" data-h="${i}"><td>${esc(new Date(x.when).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }))}</td><td>${x.test ? x.test + ' ' + esc(x.testName) : esc(x.source)}</td><td class="lvl-${x.level}">${esc(x.verdict)}</td></tr>`).join('')}</table></div>`;
  $('cres').innerHTML = h; $('crep')?.addEventListener('click', e => report('check', e.target)); for (const t of $$('[data-h]', $('cres'))) t.addEventListener('click', () => { histOpen = history_[+t.dataset.h]; seenResult = ''; drawCheck(); $('cres').scrollTop = 0; });
}
async function report(what, b) { try { const r = await api('report', { what }); b.textContent = 'Saved'; b.title = r.path; } catch (x) { b.textContent = x.message; } }

/* ---------- auto run ---------- */
function parseList(s) { const o = []; for (const p of s.split(/[,\s]+/)) { const m = p.match(/^(\d+)(?:-(\d+))?$/); if (!m) continue; for (let i = +m[1]; i <= Math.min(+(m[2] || m[1]), 999); i++) if (tests.has(i)) o.push(i); } return o; }
function drawRuns() { $('runs').innerHTML = I.runs.map(r => `<button data-r="${r.id}" class="${runSel === r.id ? 'on' : ''}"><b>${esc(r.name)}<i>${r.tests.length} tests</i></b><span>${esc(r.blurb)}</span></button>`).join(''); }
function runInfo() { const s = Math.max(8, +$('rsec').value || 15), c = $('rcheck').value, n = runNums.length; $('rurlF').hidden = c !== 'url'; $('rinfo').textContent = n ? `${n} tests, about ${clock(n * (c === 'loop' ? s + 4 : s))}.` + (c === 'none' ? ` Sends to ${S.proto.toUpperCase()} ${S.proto === 'rtmp' ? '' : S.mode === 'listener' && S.proto === 'srt' ? 'port ' + S.port : S.host + ':' + S.port}, as set on the Send page.` : '') : 'Pick a list above or type numbers.'; }
async function runGo() {
  err('rerr', ''); if (st.run?.running) { await api('run/stop', {}); return; }
  try { await flush(); await api('run', { tests: runNums, seconds: Math.max(8, +$('rsec').value || 15), name: I.runs.find(r => r.id === runSel)?.name || 'My list', check: $('rcheck').value, checkUrl: $('rurl').value.trim(), passphrase: S.passphrase }); await poll(); } catch (x) { err('rerr', x.message); }
}
function drawRun() {
  const r = st.run; $('rgo').textContent = r?.running ? 'Stop run' : 'Start run'; const key = JSON.stringify(r) + runNums.join() + (r?.running && r.check !== 'loop' ? '' : ''); if (key === lastRun) return; lastRun = key;
  const list = r?.running || r?.results?.length ? r.tests : runNums; if (!list.length) { $('rres').innerHTML = `<div class="glass"><h2 style="text-transform:none;letter-spacing:0;font-size:17px">Hands-free testing</h2><p>A run steps through many tests in a row. With measuring on, each one gets a pass or a fail and you can save one report for the whole run.</p></div>`; return; }
  const live = r && list === r.tests, done = live ? r.results.filter(Boolean) : [], bad = done.filter(x => x.level === 'error').length;
  $('rres').innerHTML = `${live ? `<div class="glass"><div class="verdict"><div><h2>${r.running ? `Test ${r.index + 1} of ${list.length}` : done.length ? (bad ? `${bad} of ${done.length} tests found a problem` : `All ${done.length} tests passed`) : 'Run finished'}</h2><div class="sub">${esc(r.name)}${r.error ? '. ' + esc(r.error) : ''}</div></div>${!r.running && done.length ? '<button class="btn small" id="rrep">Save report</button>' : ''}</div>${r.running ? `<div class="bar"><i style="width:${(r.index + .5) / list.length * 100}%"></i></div>` : ''}</div>` : ''}
  <div class="glass"><table><tr><th>Test</th><th>Result</th><th>Lip sync</th><th>Lost</th><th>Delay</th></tr>${list.map((n, i) => { const x = live ? r.results[i] : null, now = live && r.running && i === r.index; return `<tr><td>${n} ${esc(tests.get(n)?.name)}</td><td class="lvl-${x?.level}">${x ? esc(x.verdict) : now ? '<b style="color:#fff">Running</b>' : live && i < r.results.length ? 'Sent' : ''}</td><td>${x?.syncMs != null ? num(x.syncMs, 0) + ' ms' : ''}</td><td>${x?.lost ?? ''}</td><td>${x?.delayMs != null ? num(x.delayMs, 0) + ' ms' : ''}</td></tr>`; }).join('')}</table></div>`;
  $('rrep')?.addEventListener('click', e => report('run', e.target));
}

/* ---------- shell ---------- */
function tab(n) { for (const b of $$('.tabs button')) { const on = b.dataset.tab === n; b.classList.toggle('on', on); b.setAttribute('aria-selected', on); } for (const p of $$('.page')) p.hidden = p.id !== 'p-' + n; if (n === 'run') runInfo(); location.hash = n; }
let polling = false, encSeen = false;
async function poll() {
  if (polling) return; polling = true;
  try {
    const was = st; st = await api('status'); const s = st.send;
    if (s?.running) { spark.push(s.mbps); if (spark.length > 120) spark.shift(); }
    if (was.send?.running !== s?.running || was.send?.test !== s?.test) mark();
    const a = $('air'), t = s?.running && tests.get(s.test); a.classList.toggle('live', !!t); a.innerHTML = t ? `<span class="dot air"></span><span>On air: ${t.num} ${esc(t.name)}, ${clock(s.seconds)}</span>` : '<span class="dot idle"></span><span>Not sending</span>';
    if (st.encoders && !encSeen) { encSeen = true; const N = { nvenc: 'NVIDIA', qsv: 'Intel', amf: 'AMD', videotoolbox: 'Apple' }; for (const e of st.encoders) $('encoder').add(new Option(N[e] + ' graphics', e)); if (S.encoder !== 'cpu' && !st.encoders.includes(S.encoder)) { S.encoder = 'cpu'; save(); } showSettings(); }
    if (was.check && !st.check || !was.result && st.result) { history_ = await api('history'); seenResult = ''; }
    drawSide(); drawCheck(); drawRun();
  } catch (x) { $('air').innerHTML = '<span class="dot error"></span><span>The app stopped answering</span>'; } finally { polling = false; }
}
async function init() {
  I = await api('info'); S = I.settings; for (const t of I.tests) tests.set(t.num, t); sel = I.tests[0].num; $('ver').textContent = 'v' + I.version;
  if (I.picker) for (const [b, i, k] of [['pickSave', 'file', 'save'], ['pickOpen', 'cfile', 'open']]) { $(b).hidden = false; $(b).addEventListener('click', async () => { const t = tests.get(sel), r = await api('pick', { kind: k, name: `${t.num}-${t.id}.ts` }); if (r.path) { $(i).value = r.path; $(i).dispatchEvent(new Event('input')); } }); }
  bindSettings(); showSettings(); drawCats(); drawGrid(); drawRuns(); $('help').innerHTML = HELP; checkForm();
  $('cats').addEventListener('click', e => { const b = e.target.closest('button'); if (!b) return; cat = b.dataset.c; $('q').value = ''; drawCats(); drawGrid(); });
  $('grid').addEventListener('click', e => { const c = e.target.closest('.card'); if (c) pick(+c.dataset.t); }); $('grid').addEventListener('dblclick', e => { if (e.target.closest('.card') && !(st.send?.running && st.send.test === sel)) $('sgo')?.click(); });
  $('q').addEventListener('input', () => { drawCats(); drawGrid(); });
  for (const b of $$('.tabs button')) b.addEventListener('click', () => tab(b.dataset.tab)); $('more').addEventListener('click', () => $('sheet').showModal()); $('sheetOk').addEventListener('click', () => $('sheet').close());
  $('cfrom').addEventListener('change', checkForm); $('cport').addEventListener('input', checkForm); $('cgo').addEventListener('click', checkGo);
  $('runs').addEventListener('click', e => { const b = e.target.closest('button'); if (!b) return; runSel = b.dataset.r; const r = I.runs.find(x => x.id === runSel); runNums = r.tests; $('rsec').value = Math.max(8, r.sec); $('rlist').value = ''; drawRuns(); runInfo(); lastRun = ''; drawRun(); });
  $('rlist').addEventListener('input', () => { runSel = null; runNums = parseList($('rlist').value); drawRuns(); runInfo(); drawRun(); }); for (const i of ['rsec', 'rcheck']) $(i).addEventListener('input', runInfo); $('rgo').addEventListener('click', runGo);
  addEventListener('keydown', e => { if (e.key === 'F1') { e.preventDefault(); tab('help'); } if (e.key === '/' && !/INPUT|SELECT/.test(document.activeElement.tagName)) { e.preventDefault(); tab('send'); $('q').focus(); } });
  const h = location.hash.slice(1); tab(['send', 'check', 'run', 'help'].includes(h) ? h : 'send'); await poll(); setInterval(poll, 1000);
}
init().catch(x => { document.body.insertAdjacentHTML('beforeend', `<p class="err" style="padding:20px">${esc(x.message)}</p>`); });
