// rharness · Remote control — страница телефона: JSON-RPC 2.0 по WebSocket (строка на кадр), токен из location.hash (#token),
// переподключение с задержкой, список сессий → транскрипт + апрувы + отправка. Без фреймворков; текст — только через textContent.
(() => {
  'use strict';
  const $ = (id) => document.getElementById(id);
  const el = (tag, cls, text) => { const n = document.createElement(tag); if (cls) n.className = cls; if (text != null) n.textContent = text; return n; };
  const token = decodeURIComponent(location.hash.slice(1));
  const S = { ws: null, open: false, retry: 0, allowStart: false, sessions: [], current: null, events: new Map(), approvals: new Map(), waiting: new Map(), pending: [], nextId: 1 };

  // ---------- JSON-RPC ----------
  function call(method, params = {}) {
    return new Promise((resolve, reject) => {
      const id = S.nextId++;
      S.waiting.set(id, { resolve, reject });
      S.ws.send(JSON.stringify({ jsonrpc: '2.0', id, method, params }));
    });
  }
  const TEXT = { '-32010': 'сессия не найдена', '-32011': 'ход уже идёт', '-32012': 'апрув уже закрыт', '-32013': 'апрув просрочен — отказано', '-32016': 'процесс умер' };
  const fail = (e) => TEXT[e?.code] || e?.message || 'ошибка';

  function onMessage(msg) {
    if (msg.method && msg.id !== undefined) return onRequest(msg); // запрос супервизора: approval/request
    if (msg.id !== undefined) { // ответ на наш вызов
      const w = S.waiting.get(msg.id);
      if (!w) return;
      S.waiting.delete(msg.id);
      return msg.error ? w.reject(msg.error) : w.resolve(msg.result);
    }
    if (msg.method === 'session/event') onEvent(msg.params);
    // R0.4: реплика из очереди вернулась в инпут оболочки (Esc) — харнес её не получил, с телефона её тоже снять
    if (msg.method === 'session/userMessageReturned') forgetPending(msg.params.sessionId, msg.params.text);
  }
  // Реплика человека приходит событием userMessage только перед первым событием хода (R0.4), поэтому после sendMessage показываем её сами (pending) и снимаем при эхе
  function forgetPending(sessionId, text) { const i = S.pending.findIndex((p) => p.sessionId === sessionId && p.text === text); if (i >= 0) { S.pending.splice(i, 1); scheduleRender(); } }
  function onRequest(msg) {
    S.ws.send(JSON.stringify({ jsonrpc: '2.0', id: msg.id, result: null })); // карточку видели; решение — отдельным вызовом
    if (msg.method === 'approval/request') { S.approvals.set(msg.params.approvalId, msg.params); renderApprovals(); scheduleList(); }
  }
  function onEvent(e) {
    if (e.kind === 'userMessage') forgetPending(e.sessionId, e.text);
    if (e.kind === 'approval') e.status === 'pending' ? S.approvals.set(e.approvalId, e) : S.approvals.delete(e.approvalId);
    if (S.approvals.size || e.kind === 'approval') renderApprovals();
    if (e.sessionId === S.current) { S.events.set(e.seq, e); scheduleRender(); }
    const s = S.sessions.find((x) => x.sessionId === e.sessionId);
    if (s) s.lastEventAt = e.at;
    scheduleList();
  }

  // ---------- связь ----------
  function connect() {
    const ws = S.ws = new WebSocket(`${location.protocol === 'https:' ? 'wss:' : 'ws:'}//${location.host}/ws`);
    ws.onopen = async () => {
      try {
        const hello = await call('remote/handshake', { token, clientInfo: { name: 'phone', version: '1' } });
        S.open = true; S.retry = 0; S.allowStart = hello.allowStart;
        setConn(true); await refresh();
      } catch (e) { S.retry = -1; ws.close(); banner('Нет доступа: ' + fail(e)); }
    };
    ws.onmessage = (m) => onMessage(JSON.parse(m.data));
    ws.onclose = () => {
      S.open = false; setConn(false);
      S.waiting.forEach((w) => w.reject({ message: 'нет связи' })); S.waiting.clear();
      if (S.retry >= 0) setTimeout(connect, Math.min(15000, 1000 * 2 ** S.retry++));
    };
    ws.onerror = () => {};
  }
  function setConn(on) { $('conn').classList.toggle('online', on); $('conn').lastElementChild.textContent = on ? 'связь есть' : 'нет связи'; banner(on ? null : 'нет связи — переподключение…', !on); }
  function banner(text, offline) { const b = $('banner'); b.className = text ? `banner ${offline ? 'offline' : ''}` : 'banner hidden'; b.textContent = text || ''; }
  let toastTimer = 0;
  function toast(text) { if (!S.open) return; banner(text); clearTimeout(toastTimer); toastTimer = setTimeout(() => { if (S.open) banner(null); }, 4000); }
  setInterval(() => { if (S.open) call('ping').catch(() => {}); }, 25000);

  // ---------- данные ----------
  async function refresh() {
    const r = await call('session/list');
    S.sessions = r.sessions;
    renderList();
    const s = S.sessions.find((x) => x.sessionId === S.current);
    if (s) $('subtitle').textContent = s.projectPath || '';
  }
  async function open(id) {
    S.current = id; S.events.clear(); show('session');
    const s = S.sessions.find((x) => x.sessionId === id);
    $('title').textContent = s?.title || s?.projectPath || id; $('subtitle').textContent = s?.projectPath || '';
    try { const r = await call('session/history', { sessionId: id }); for (const e of r.events) S.events.set(e.seq, e); } catch (e) { toast(fail(e)); }
    render(); renderApprovals();
  }
  function show(view) {
    $('list').classList.toggle('hidden', view !== 'list'); $('session').classList.toggle('hidden', view !== 'session');
    $('start').classList.toggle('hidden', view !== 'start'); $('composer').classList.toggle('hidden', view !== 'session');
    $('back').classList.toggle('hidden', view === 'list'); $('new').classList.toggle('hidden', !(view === 'list' && S.allowStart));
    if (view === 'list') { $('title').textContent = 'rharness'; $('subtitle').textContent = 'сессии'; }
  }

  // ---------- рендер: список ----------
  const STATE = { idle: 'ожидает', running: 'работает', waiting: 'нужен ответ', exited: 'закрыта' };
  function ago(iso) { if (!iso) return ''; const m = Math.round((Date.now() - new Date(iso)) / 60000); return m < 1 ? 'сейчас' : m < 60 ? `${m} мин` : m < 1440 ? `${Math.round(m / 60)} ч` : `${Math.round(m / 1440)} дн`; }
  let listFrame = 0;
  const scheduleList = () => { if (!listFrame) listFrame = requestAnimationFrame(() => { listFrame = 0; renderList(); }); };
  function renderList() {
    const root = $('list'); root.replaceChildren();
    if (!S.sessions.length) root.append(el('div', 'empty', 'Сессий нет'));
    for (const s of S.sessions) {
      const card = el('button', `session-card ${s.state}`); card.type = 'button';
      card.append(el('div', 'name', s.title || s.projectPath || s.sessionId));
      const meta = el('div', 'meta muted'); const state = el('span'); state.append(el('i', `dot ${s.state}`), STATE[s.state] || s.state);
      meta.append(state, el('span', null, ago(s.lastEventAt)), el('span', null, s.harness || ''));
      if (s.waitingForApproval) meta.append(el('span', 'badge', 'апрув'));
      card.append(meta); card.onclick = () => open(s.sessionId).catch((e) => toast(fail(e)));
      root.append(card);
    }
    const cur = S.sessions.find((x) => x.sessionId === S.current);
    $('stop').classList.toggle('hidden', !(cur && cur.state === 'running'));
  }

  // ---------- рендер: транскрипт (события → блоки) ----------
  function fold() {
    const blocks = []; let ai = null, think = null;
    const byTool = (id) => blocks.find((b) => b.toolCallId === id);
    for (const e of [...S.events.values()].sort((a, b) => a.seq - b.seq)) {
      switch (e.kind) {
        case 'userMessage': blocks.push({ t: 'me', text: e.text }); ai = null; break;
        case 'textDelta': (ai ||= blocks[blocks.push({ t: 'ai', text: '' }) - 1]).text += e.text; break;
        case 'thinkingDelta': (think ||= blocks[blocks.push({ t: 'think', text: '' }) - 1]).text += e.text; break;
        case 'thinkingEnd': if (think) think.ms = e.durationMs; break;
        case 'toolStart': blocks.push({ t: 'step', toolCallId: e.toolCallId, name: e.name, input: JSON.stringify(e.input ?? {}, null, 2), live: true }); break;
        case 'toolEnd': { const s = byTool(e.toolCallId); if (s) Object.assign(s, { live: false, output: e.output, ms: e.durationMs, isError: e.isError, exit: e.exitCode }); break; }
        case 'fileEdit': { const s = byTool(e.toolCallId); if (s) s.name = `${s.name} · ${e.path} +${e.addLines} −${e.delLines}`, s.diff = e.diff; break; }
        case 'command': { const s = byTool(e.toolCallId); if (s) s.cmd = e.command; break; }
        case 'error': blocks.push({ t: 'err', text: e.message }); break;
        case 'turnEnd': ai = null; break;
        case 'processState': if (e.state === 'exited') blocks.push({ t: 'sys', text: `процесс вышел${e.exitCode != null ? `, код ${e.exitCode}` : ''}` }); break;
        case 'sessionEnd': blocks.push({ t: 'sys', text: 'сессия закончилась' }); break;
        case 'compactBoundary': blocks.push({ t: 'sys', text: 'контекст сжат' }); break;
      }
    }
    return blocks;
  }
  const sec = (ms) => (ms != null ? ` · ${ms < 1000 ? `${ms} мс` : `${Math.round(ms / 1000)} с`}` : '');
  function details(summary, body, cls) { const d = el('details', `step ${cls}`); d.append(el('summary', null, summary), el('div', 'body', body)); return d; }
  let frame = 0;
  const scheduleRender = () => { if (!frame) frame = requestAnimationFrame(() => { frame = 0; render(); }); };
  function render() {
    const root = $('transcript'); root.replaceChildren();
    for (const b of fold()) {
      if (b.t === 'me' || b.t === 'ai' || b.t === 'err') root.append(el('div', `bubble ${b.t === 'me' ? 'me' : b.t}`, b.text));
      else if (b.t === 'sys') root.append(el('div', 'system', b.text));
      else if (b.t === 'think') root.append(details(`Размышление${sec(b.ms)}`, b.text, `thinking${b.ms == null ? ' live' : ''}`));
      else root.append(details(`${b.name}${sec(b.ms)}${b.isError ? ' · ошибка' : ''}${b.exit != null ? ` · код ${b.exit}` : ''}`, [b.cmd, b.input, b.diff, b.output].filter(Boolean).join('\n\n'), b.live ? 'live' : ''));
    }
    for (const p of S.pending) if (p.sessionId === S.current) root.append(el('div', 'bubble me pending', p.text));
    $('session').scrollTop = $('session').scrollHeight;
  }

  // ---------- апрувы ----------
  const DECISIONS = [['allow', 'Разрешить', 'primary'], ['allowForSession', 'На сессию', ''], ['deny', 'Отклонить', 'danger']];
  function renderApprovals() {
    const root = $('approvals'); root.replaceChildren();
    for (const a of S.approvals.values()) {
      if (S.current && a.sessionId && a.sessionId !== S.current) continue;
      const card = el('div', 'approval'); card.append(el('div', 'desc', a.description || a.tool || 'Запрос прав'));
      if (a.input && Object.keys(a.input).length) card.append(el('pre', 'input', JSON.stringify(a.input, null, 2)));
      if (a.status === 'resolved') { card.classList.add('resolved'); card.append(el('div', 'muted', a.decision ? `решено: ${a.decision}` : 'закрыто')); }
      else {
        const acts = el('div', 'acts');
        for (const [decision, label, cls] of DECISIONS) {
          const b = el('button', `btn ${cls}`, label); b.type = 'button';
          b.onclick = () => call('approval/respond', { approvalId: a.approvalId, decision }).catch((e) => toast(fail(e))).finally(() => { S.approvals.delete(a.approvalId); renderApprovals(); });
          acts.append(b);
        }
        card.append(acts);
      }
      root.append(card);
    }
    $('session').scrollTop = $('session').scrollHeight;
  }

  // ---------- ввод ----------
  $('composer').onsubmit = (e) => {
    e.preventDefault();
    const text = $('input').value.trim();
    if (text && S.current) call('session/sendMessage', { sessionId: S.current, text }).then(() => { S.pending.push({ sessionId: S.current, text }); $('input').value = ''; $('input').style.height = ''; scheduleRender(); }).catch((x) => toast(fail(x)));
  };
  $('input').onkeydown = (e) => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); $('composer').requestSubmit(); } };
  $('input').oninput = function () { this.style.height = 'auto'; this.style.height = `${Math.min(120, this.scrollHeight)}px`; };
  $('stop').onclick = () => call('session/interrupt', { sessionId: S.current }).catch((x) => toast(fail(x)));
  $('back').onclick = () => { S.current = null; show('list'); renderList(); renderApprovals(); };
  $('new').onclick = () => show('start');
  $('start').onsubmit = async (e) => {
    e.preventDefault();
    banner('Запускаю сессию…');
    try { const r = await call('session/start', { harness: 'claude', projectPath: $('project').value.trim(), prompt: $('first').value.trim() }); $('project').value = $('first').value = ''; await refresh(); await open(r.sessionId); } catch (x) { toast(fail(x)); }
  };

  if (!token) banner('В адресе нет токена — откройте ссылку из rharness целиком', true);
  else { renderList(); connect(); }
})();
