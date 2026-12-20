(() => {
'use strict';

/* ================================================================ 모드 판별 */
const QS = new URLSearchParams(location.search);
const POPUP = QS.get('popup');            // 'new' | 노트 id | null
const IN_PIP = QS.get('pip') === '1';     // 항상 위(PiP) 창 안의 iframe
const bc = 'BroadcastChannel' in window ? new BroadcastChannel('keep-sync') : null;

/* ================================================================ icons */
const P = {
  menu: 'M3 18h18v-2H3v2zm0-5h18v-2H3v2zm0-7v2h18V6H3z',
  search: 'M15.5 14h-.79l-.28-.27A6.471 6.471 0 0 0 16 9.5 6.5 6.5 0 1 0 9.5 16c1.61 0 3.09-.59 4.23-1.57l.27.28v.79l5 4.99L20.49 19l-4.99-5zm-6 0C7.01 14 5 11.99 5 9.5S7.01 5 9.5 5 14 7.01 14 9.5 11.99 14 9.5 14z',
  close: 'M19 6.41L17.59 5 12 10.59 6.41 5 5 6.41 10.59 12 5 17.59 6.41 19 12 13.41 17.59 19 19 17.59 13.41 12z',
  pin: 'M16 9V4h1c.55 0 1-.45 1-1s-.45-1-1-1H7c-.55 0-1 .45-1 1s.45 1 1 1h1v5c0 1.66-1.34 3-3 3v2h5.97v7l1 1 1-1v-7H19v-2c-1.66 0-3-1.34-3-3z',
  archive: 'M20.54 5.23l-1.39-1.68C18.88 3.21 18.47 3 18 3H6c-.47 0-.88.21-1.16.55L3.46 5.23C3.17 5.57 3 6.02 3 6.5V19c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2V6.5c0-.48-.17-.93-.46-1.27zM12 17.5L6.5 12H10v-2h4v2h3.5L12 17.5zM5.12 5l.81-1h12l.94 1H5.12z',
  unarchive: 'M20.55 5.22l-1.39-1.68A1.51 1.51 0 0 0 18 3H6c-.47 0-.88.21-1.15.55L3.46 5.22C3.17 5.57 3 6.01 3 6.5V19a2 2 0 0 0 2 2h14c1.1 0 2-.9 2-2V6.5c0-.49-.17-.93-.45-1.28zM12 9.5l5.5 5.5H14v2h-4v-2H6.5L12 9.5zM5.12 5l.82-1h12l.93 1H5.12z',
  trash: 'M6 19c0 1.1.9 2 2 2h8c1.1 0 2-.9 2-2V7H6v12zM19 4h-3.5l-1-1h-5l-1 1H5v2h14V4z',
  trashForever: 'M6 19c0 1.1.9 2 2 2h8c1.1 0 2-.9 2-2V7H6v12zm2.46-7.12l1.41-1.41L12 12.59l2.12-2.12 1.41 1.41L13.41 14l2.12 2.12-1.41 1.41L12 15.41l-2.12 2.12-1.41-1.41L10.59 14l-2.13-2.12zM15.5 4l-1-1h-5l-1 1H5v2h14V4z',
  restore: 'M13 3a9 9 0 0 0-9 9H1l3.89 3.89.07.14L9 12H6c0-3.87 3.13-7 7-7s7 3.13 7 7-3.13 7-7 7c-1.93 0-3.68-.79-4.94-2.06l-1.42 1.42A8.954 8.954 0 0 0 13 21a9 9 0 0 0 0-18zm-1 5v5l4.28 2.54.72-1.21-3.5-2.08V8H12z',
  palette: 'M12 3a9 9 0 0 0 0 18c.83 0 1.5-.67 1.5-1.5 0-.39-.15-.74-.39-1.01-.23-.26-.38-.61-.38-.99 0-.83.67-1.5 1.5-1.5H16c2.76 0 5-2.24 5-5 0-4.42-4.03-8-9-8zm-5.5 9c-.83 0-1.5-.67-1.5-1.5S5.67 9 6.5 9 8 9.67 8 10.5 7.33 12 6.5 12zm3-4C8.67 8 8 7.33 8 6.5S8.67 5 9.5 5s1.5.67 1.5 1.5S10.33 8 9.5 8zm5 0c-.83 0-1.5-.67-1.5-1.5S13.67 5 14.5 5s1.5.67 1.5 1.5S15.33 8 14.5 8zm3 4c-.83 0-1.5-.67-1.5-1.5S16.67 9 17.5 9s1.5.67 1.5 1.5-.67 1.5-1.5 1.5z',
  label: 'M17.63 5.84C17.27 5.33 16.67 5 16 5L5 5.01C3.9 5.01 3 5.9 3 7v10c0 1.1.9 1.99 2 1.99L16 19c.67 0 1.27-.33 1.63-.84L22 12l-4.37-6.16z',
  image: 'M21 19V5c0-1.1-.9-2-2-2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2zM8.5 13.5l2.5 3.01L14.5 12l4.5 6H5l3.5-4.5z',
  checklist: 'M19 3H5c-1.11 0-2 .9-2 2v14c0 1.1.89 2 2 2h14c1.11 0 2-.9 2-2V5c0-1.1-.89-2-2-2zm-9 14l-5-5 1.41-1.41L10 14.17l7.59-7.59L19 8l-9 9z',
  check: 'M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z',
  bulb: 'M9 21c0 .55.45 1 1 1h4c.55 0 1-.45 1-1v-1H9v1zm3-19C8.14 2 5 5.14 5 9c0 2.38 1.19 4.47 3 5.74V17c0 .55.45 1 1 1h6c.55 0 1-.45 1-1v-2.26c1.81-1.27 3-3.36 3-5.74 0-3.86-3.14-7-7-7z',
  edit: 'M3 17.25V21h3.75L17.81 9.94l-3.75-3.75L3 17.25zM20.71 7.04a.996.996 0 0 0 0-1.41l-2.34-2.34a.996.996 0 0 0-1.41 0l-1.83 1.83 3.75 3.75 1.83-1.83z',
  list: 'M20 13H3c-.55 0-1 .45-1 1v6c0 .55.45 1 1 1h17c.55 0 1-.45 1-1v-6c0-.55-.45-1-1-1zm0-10H3c-.55 0-1 .45-1 1v6c0 .55.45 1 1 1h17c.55 0 1-.45 1-1V4c0-.55-.45-1-1-1z',
  grid: 'M3 3v8h8V3H3zm6 6H5V5h4v4zm-6 4v8h8v-8H3zm6 6H5v-4h4v4zm4-16v8h8V3h-8zm6 6h-4V5h4v4zm-6 4v8h8v-8h-8zm6 6h-4v-4h4v4z',
  dark: 'M12 3a9 9 0 1 0 9 9c0-.46-.04-.92-.1-1.36a5.389 5.389 0 0 1-4.4 2.26 5.403 5.403 0 0 1-3.14-9.8c-.44-.06-.9-.1-1.36-.1z',
  sun: 'M6.76 4.84l-1.8-1.79-1.41 1.41 1.79 1.79 1.42-1.41zM4 10.5H1v2h3v-2zm9-9.95h-2V3.5h2V.55zm7.45 3.91l-1.41-1.41-1.79 1.79 1.41 1.41 1.79-1.79zm-3.21 13.7l1.79 1.8 1.41-1.41-1.8-1.79-1.4 1.4zM20 10.5v2h3v-2h-3zm-8-5c-3.31 0-6 2.69-6 6s2.69 6 6 6 6-2.69 6-6-2.69-6-6-6zm-1 16.95h2V19.5h-2v2.95zm-7.45-3.91l1.79 1.8 1.4-1.41-1.79-1.79-1.4 1.4z',
  logout: 'M17 7l-1.41 1.41L18.17 11H8v2h10.17l-2.58 2.58L17 17l5-5zM4 5h8V3H4c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h8v-2H4V5z',
  add: 'M19 13h-6v6h-2v-6H5v-2h6V5h2v6h6v2z',
  settings: 'M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.07-.94l2.03-1.58a.49.49 0 0 0 .12-.61l-1.92-3.32a.488.488 0 0 0-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54a.484.484 0 0 0-.48-.41h-3.84c-.24 0-.43.17-.47.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.74 8.87c-.12.21-.08.47.12.61l2.03 1.58c-.05.3-.09.63-.09.94s.02.64.07.94l-2.03 1.58a.49.49 0 0 0-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.47-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z',
  bell: 'M12 22c1.1 0 2-.9 2-2h-4c0 1.1.89 2 2 2zm6-6v-5c0-3.07-1.64-5.64-4.5-6.32V4c0-.83-.67-1.5-1.5-1.5s-1.5.67-1.5 1.5v.68C7.63 5.36 6 7.92 6 11v5l-2 2v1h16v-1l-2-2z',
  lock: 'M18 8h-1V6c0-2.76-2.24-5-5-5S7 3.24 7 6v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2zm-6 9c-1.1 0-2-.9-2-2s.9-2 2-2 2 .9 2 2-.9 2-2 2zm3.1-9H8.9V6c0-1.71 1.39-3.1 3.1-3.1 1.71 0 3.1 1.39 3.1 3.1v2z',
  lockOpen: 'M12 17c1.1 0 2-.9 2-2s-.9-2-2-2-2 .9-2 2 .9 2 2 2zm6-9h-1V6c0-2.76-2.24-5-5-5S7 3.24 7 6h1.9c0-1.71 1.39-3.1 3.1-3.1 1.71 0 3.1 1.39 3.1 3.1v2H6c-1.1 0-2 .9-2 2v10c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V10c0-1.1-.9-2-2-2zm0 12H6V10h12v10z',
  openNew: 'M19 19H5V5h7V3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14c1.1 0 2-.9 2-2v-7h-2v7zM14 3v2h3.59l-9.83 9.83 1.41 1.41L19 6.41V10h2V3h-7z',
  back: 'M20 11H7.83l5.59-5.59L12 4l-8 8 8 8 1.41-1.41L7.83 13H20v-2z',
  visibility: 'M12 4.5C7 4.5 2.73 7.61 1 12c1.73 4.39 6 7.5 11 7.5s9.27-3.11 11-7.5c-1.73-4.39-6-7.5-11-7.5zM12 17c-2.76 0-5-2.24-5-5s2.24-5 5-5 5 2.24 5 5-2.24 5-5 5zm0-8c-1.66 0-3 1.34-3 3s1.34 3 3 3 3-1.34 3-3-1.34-3-3-3z',
  more: 'M12 8c1.1 0 2-.9 2-2s-.9-2-2-2-2 .9-2 2 .9 2 2 2zm0 2c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2zm0 6c-1.1 0-2 .9-2 2s.9 2 2 2 2-.9 2-2-.9-2-2-2z',
  noteAdd: 'M14 2H6c-1.1 0-1.99.9-1.99 2L4 20c0 1.1.89 2 1.99 2H18c1.1 0 2-.9 2-2V8l-6-6zm2 14h-3v3h-2v-3H8v-2h3v-3h2v3h3v2zm-3-7V3.5L18.5 9H13z',
  link: 'M3.9 12c0-1.71 1.39-3.1 3.1-3.1h4V7H7c-2.76 0-5 2.24-5 5s2.24 5 5 5h4v-1.9H7c-1.71 0-3.1-1.39-3.1-3.1zM8 13h8v-2H8v2zm9-6h-4v1.9h4c1.71 0 3.1 1.39 3.1 3.1s-1.39 3.1-3.1 3.1h-4V17h4c2.76 0 5-2.24 5-5s-2.24-5-5-5z',
  copy: 'M16 1H4c-1.1 0-2 .9-2 2v14h2V3h12V1zm3 4H8c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h11c1.1 0 2-.9 2-2V7c0-1.1-.9-2-2-2zm0 16H8V7h11v14z',
  top: 'M16 9V4h1c.55 0 1-.45 1-1s-.45-1-1-1H7c-.55 0-1 .45-1 1s.45 1 1 1h1v5c0 1.66-1.34 3-3 3v2h5.97v7l1 1 1-1v-7H19v-2c-1.66 0-3-1.34-3-3z',
  width: 'M2 6h10v12H2V6zm12 2h8v8h-8V8z',
};
const svgStr = (n) => `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${P[n]}"/></svg>`;
function ic(n) { const t = document.createElement('template'); t.innerHTML = svgStr(n); return t.content.firstChild; }

/* ================================================================ helpers */
const $ = (s, r = document) => r.querySelector(s);
function h(tag, attrs = {}, ...kids) {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs)) {
    if (v === false || v == null) continue;
    if (k === 'class') e.className = v;
    else if (k === 'text') e.textContent = v;
    else if (k === 'value') e.value = v;
    else if (k.startsWith('on')) e.addEventListener(k.slice(2).toLowerCase(), v);
    else if (v === true) e.setAttribute(k, '');
    else e.setAttribute(k, v);
  }
  kids.flat().forEach((c) => { if (c != null) e.append(c.nodeType ? c : document.createTextNode(c)); });
  return e;
}
function iconBtn(name, title, onClick, cls = '') {
  const b = h('button', { class: 'icon-btn ' + cls, title, type: 'button', 'aria-label': title });
  b.append(ic(name));
  if (onClick) b.addEventListener('click', onClick);
  return b;
}
const clone = (o) => JSON.parse(JSON.stringify(o));
const rid = () => Math.random().toString(36).slice(2) + Date.now().toString(36);
const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const fmt = (t) => new Date(t * 1000).toLocaleString('ko-KR', { dateStyle: 'medium', timeStyle: 'short' });
const REPEAT_LABEL = { none: '반복 안 함', daily: '매일', weekly: '매주', monthly: '매월', yearly: '매년' };
function fmtRemind(ts, rep) {
  const d = new Date(ts * 1000);
  const s = d.toLocaleString('ko-KR', { month: 'long', day: 'numeric', hour: 'numeric', minute: '2-digit' });
  return rep && rep !== 'none' ? `${s} · ${REPEAT_LABEL[rep]}` : s;
}
function toLocalInput(ts) {
  const d = new Date(ts * 1000), p = (n) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
}
const COLORS = [
  ['default', '기본'], ['red', '빨강'], ['orange', '주황'], ['yellow', '노랑'],
  ['green', '초록'], ['teal', '청록'], ['blue', '파랑'], ['darkblue', '진한 파랑'],
  ['purple', '보라'], ['pink', '분홍'], ['brown', '갈색'], ['gray', '회색'],
];

async function api(path, method = 'GET', body) {
  const opt = { method, headers: {} };
  if (body instanceof FormData) opt.body = body;
  else if (body !== undefined) { opt.headers['Content-Type'] = 'application/json'; opt.body = JSON.stringify(body); }
  const r = await fetch(path, opt);
  const data = await r.json().catch(() => ({}));
  if (r.status === 401) { showLogin(); const e = new Error('unauthorized'); e.status = 401; throw e; }
  if (!r.ok) {
    const msg = typeof data.error === 'object' ? data.error.message : data.error;
    const e = new Error(msg || '요청에 실패했습니다'); e.status = r.status; throw e;
  }
  return data;
}

async function copyText(s) {
  try { await navigator.clipboard.writeText(s); return true; } catch (_) { /* fallthrough */ }
  const t = h('textarea', { style: 'position:fixed;opacity:0' }); t.value = s; document.body.append(t); t.select();
  let ok = false; try { ok = document.execCommand('copy'); } catch (_) { /* ignore */ }
  t.remove(); return ok;
}

/* ================================================================ state */
let notes = [];
let labels = [];
let counts = { total: 0, notes: 0, reminders: 0, archive: 0, trash: 0, labels: {} };
let view = 'notes';
let q = '';
let gridMode = localStorage.getItem('keep.grid') || 'grid';
let me = null;
let authInfo = {};
let suppressClickUntil = 0;
const navStack = [];                       // memo:// 링크로 이동한 이전 문서 id

const gridEl = $('#grid'), pinnedGrid = $('#pinnedGrid');
const composerEl = $('#composer');

/* ================================================================ toast */
let toastTimer;
function toast(msg, actionLabel, action) {
  const t = $('#toast');
  t.innerHTML = '';
  t.append(h('span', { text: msg }));
  if (actionLabel) t.append(h('button', { text: actionLabel, onclick: () => { t.hidden = true; action && action(); } }));
  t.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { t.hidden = true; }, 6000);
}

/* ================================================================ dialogs */
function dialog({ title, body, fields = [], ok = '확인', cancel = '취소', wide = false, submit }) {
  return new Promise((resolve) => {
    const overlay = h('div', { class: 'dlg-overlay' });
    const form = h('form', { class: 'dialog dlg' + (wide ? ' wide' : ''), novalidate: true });
    form.append(h('h3', { text: title }));
    let closeFn;
    const close = (v) => { document.removeEventListener('keydown', onKey, true); overlay.remove(); resolve(v); };
    closeFn = close;
    if (body) form.append(typeof body === 'function' ? body(close) : typeof body === 'string' ? h('p', { class: 'dlg-text', text: body }) : body);
    const inputs = {};
    fields.forEach((f) => {
      const inp = h('input', { type: f.type || 'text', placeholder: f.placeholder || '', autocomplete: f.autocomplete || 'off', value: f.value || '' });
      inputs[f.name] = inp;
      form.append(inp);
    });
    const err = h('div', { class: 'dlg-err' });
    const okBtn = ok ? h('button', { class: 'primary-btn', type: 'submit', text: ok }) : null;
    form.append(err, h('div', { class: 'dlg-actions' }, h('button', { class: 'text-btn', type: 'button', text: cancel, onclick: () => close(null) }), okBtn));
    form.addEventListener('submit', async (e) => {
      e.preventDefault();
      const vals = {}; Object.keys(inputs).forEach((k) => { vals[k] = inputs[k].value; });
      if (!submit) return close(vals);
      okBtn && (okBtn.disabled = true); err.textContent = '';
      try { close(await submit(vals)); }
      catch (ex) { err.textContent = ex.message; okBtn && (okBtn.disabled = false); }
    });
    function onKey(e) { if (e.key === 'Escape') { e.stopPropagation(); e.preventDefault(); closeFn(null); } }
    document.addEventListener('keydown', onKey, true);
    overlay.addEventListener('mousedown', (e) => { if (e.target === overlay) close(null); });
    overlay.append(form);
    document.body.append(overlay);
    const first = form.querySelector('input'); if (first) first.focus();
  });
}

function pickDocument() {
  return new Promise((resolve) => {
    let all = [];
    const search = h('input', { class: 'pick-search', placeholder: '제목 또는 번호로 검색' });
    const list = h('div', { class: 'pick-list' });
    const draw = () => {
      const t = search.value.trim().toLowerCase();
      list.innerHTML = '';
      all.filter((n) => !t || String(n.num) === t || (n.title || '').toLowerCase().includes(t)).slice(0, 100).forEach((n) => {
        list.append(h('div', { class: 'pick-row', onclick: () => { ov.remove(); resolve(n); } },
          h('span', { class: 'pick-num', text: '#' + n.num }), h('span', { class: 'pick-title', text: n.title || '(제목 없음)' }),
          n.locked ? ic('lock') : null));
      });
      if (!list.children.length) list.append(h('div', { class: 'rev-empty', text: '문서가 없습니다' }));
    };
    const form = h('div', { class: 'dialog dlg' }, h('h3', { text: '문서 링크 삽입' }), search, list,
      h('div', { class: 'dlg-actions' }, h('button', { class: 'text-btn', type: 'button', text: '취소', onclick: () => { ov.remove(); resolve(null); } })));
    const ov = h('div', { class: 'dlg-overlay' }, form);
    ov.addEventListener('mousedown', (e) => { if (e.target === ov) { ov.remove(); resolve(null); } });
    ov.addEventListener('keydown', (e) => { if (e.key === 'Escape') { e.stopPropagation(); ov.remove(); resolve(null); } });
    document.body.append(ov);
    search.addEventListener('input', draw);
    api('/api/notes?view=notes&q=').then((a) => api('/api/notes?view=archive').then((b) => { all = [...a, ...b].sort((x, y) => x.num - y.num); draw(); }));
    search.focus();
  });
}

/* ================================================================ popup (floating) */
let popupEl = null, popupAnchor = null, popupOnClose = null;
function closePopup() {
  if (popupEl) {
    popupEl.remove();
    const cb = popupOnClose;
    popupEl = popupAnchor = popupOnClose = null;
    cb && cb();
  }
}
function openPopup(anchor, node, onClose) {
  if (popupAnchor === anchor) { closePopup(); return; }
  closePopup();
  node.classList.add('popup');
  document.body.append(node);
  const r = anchor.getBoundingClientRect();
  const pr = node.getBoundingClientRect();
  let top = r.bottom + 6;
  if (top + pr.height > window.innerHeight - 8) top = Math.max(8, r.top - pr.height - 6);
  node.style.top = top + 'px';
  node.style.left = Math.max(8, Math.min(r.left, window.innerWidth - pr.width - 8)) + 'px';
  popupEl = node; popupAnchor = anchor; popupOnClose = onClose;
}
const INSIDE_UI = '.popup, .dlg-overlay, .ck-body-wrapper, .ck-balloon-panel, .ck-dropdown__panel, #toast';
document.addEventListener('mousedown', (e) => {
  if (popupEl && !popupEl.contains(e.target) && !(popupAnchor && popupAnchor.contains(e.target))) closePopup();
  if (composerOpen && !composerEl.contains(e.target) && !e.target.closest(INSIDE_UI)) closeComposer();
});

function palettePopup(current, onPick) {
  const box = h('div', { class: 'palette' });
  COLORS.forEach(([c, name]) => {
    const s = h('button', { class: 'swatch' + (c === current ? ' sel' : ''), title: name, type: 'button' });
    s.style.setProperty('--sw', `var(--c-${c})`);
    if (c === current) s.append(ic('check'));
    s.addEventListener('click', () => {
      box.querySelectorAll('.swatch').forEach((x) => { x.classList.remove('sel'); x.innerHTML = ''; });
      s.classList.add('sel'); s.append(ic('check'));
      onPick(c);
    });
    box.append(s);
  });
  return box;
}

function labelPopup(current, onToggle) {
  const box = h('div', { class: 'label-pop' });
  const search = h('input', { class: 'lp-search', placeholder: '라벨 입력 또는 검색', maxlength: 50 });
  const list = h('div', { class: 'lp-list' });
  const cur = new Set(current);
  box.append(h('div', { class: 'lp-title', text: '라벨 지정' }), search, list);
  function draw() {
    list.innerHTML = '';
    const term = search.value.trim();
    labels.filter((l) => l.name.toLowerCase().includes(term.toLowerCase())).forEach((l) => {
      const cb = h('input', { type: 'checkbox', class: 'cb' });
      cb.checked = cur.has(l.id);
      const row = h('div', { class: 'lp-row' }, cb, h('span', { class: 'name', text: l.name }));
      row.addEventListener('click', (e) => {
        if (e.target !== cb) cb.checked = !cb.checked;
        cb.checked ? cur.add(l.id) : cur.delete(l.id);
        onToggle([...cur]);
      });
      list.append(row);
    });
    if (term && !labels.some((l) => l.name.toLowerCase() === term.toLowerCase())) {
      const row = h('div', { class: 'lp-create' }, ic('add'), h('span', { text: `"${term}" 만들기` }));
      row.querySelector('svg').style.cssText = 'width:18px;height:18px';
      row.addEventListener('click', async () => {
        try {
          const l = await api('/api/labels', 'POST', { name: term });
          if (!labels.some((x) => x.id === l.id)) labels.push(l);
          labels.sort((a, b) => a.name.localeCompare(b.name, 'ko'));
          cur.add(l.id); onToggle([...cur]); renderLabelNav();
          search.value = ''; draw();
        } catch (err) { toast(err.message); }
      });
      list.append(row);
    }
  }
  search.addEventListener('input', draw);
  draw();
  setTimeout(() => search.focus(), 0);
  return box;
}

function reminderPopup(draft, onSet) {
  const box = h('div', { class: 'remind-pop' });
  const now = new Date();
  const at = (days, hour) => { const d = new Date(now); d.setDate(d.getDate() + days); d.setHours(hour, 0, 0, 0); return d; };
  const nextMon = () => { const d = at(0, 9); d.setDate(d.getDate() + ((8 - d.getDay()) % 7 || 7)); return d; };
  const quick = [['1시간 뒤', new Date(Date.now() + 3600e3)], ['오늘 저녁 6:00', at(0, 18)], ['내일 아침 9:00', at(1, 9)], ['다음 주 월요일 9:00', nextMon()]]
    .filter(([, d]) => d.getTime() > Date.now() + 60e3);
  const dt = h('input', { type: 'datetime-local' });
  dt.value = toLocalInput(draft.remind_at || (Date.now() / 1000 + 3600));
  const rep = h('select', {}, Object.entries(REPEAT_LABEL).map(([k, v]) => h('option', { value: k, text: v })));
  rep.value = draft.remind_repeat || 'none';
  box.append(h('div', { class: 'lp-title', text: '알림 설정' }));
  quick.forEach(([label, d]) => box.append(h('button', { type: 'button', class: 'rp-quick', text: label, onclick: () => { dt.value = toLocalInput(d.getTime() / 1000); } })));
  box.append(dt, rep,
    h('div', { class: 'rp-actions' },
      draft.remind_at ? h('button', { type: 'button', class: 'text-btn', text: '삭제', onclick: () => { onSet(null, 'none'); closePopup(); } }) : null,
      h('button', { type: 'button', class: 'primary-btn small', text: '저장', onclick: () => {
        const t = new Date(dt.value).getTime();
        if (!dt.value || isNaN(t)) { toast('날짜와 시간을 선택하세요'); return; }
        if ('Notification' in window && Notification.permission === 'default') Notification.requestPermission();
        onSet(t / 1000, rep.value); closePopup();
      } })));
  return box;
}

/* ================================================================ 문서 변환/표시 유틸 */
function htmlToLines(html) {
  const doc = new DOMParser().parseFromString(html || '', 'text/html');
  const out = [];
  const sel = 'p,li,h1,h2,h3,h4,h5,h6,blockquote,pre,td,th';
  const blocks = doc.body.querySelectorAll(sel);
  if (!blocks.length) {
    (doc.body.textContent || '').split('\n').forEach((l) => { const t = l.trim(); if (t) out.push({ text: t, checked: false }); });
    return out;
  }
  blocks.forEach((b) => {
    if (b.querySelector(sel)) return;
    const checked = !!b.querySelector('input[type=checkbox][checked]');
    (b.textContent || '').split('\n').forEach((l) => { const t = l.replace(/ /g, ' ').trim(); if (t) out.push({ text: t, checked }); });
  });
  return out;
}
function itemsToHtml(items) {
  if (!items.length) return '';
  return '<ul class="todo-list">' + items.map((i) =>
    `<li><label class="todo-list__label"><input type="checkbox"${i.checked ? ' checked="checked"' : ''} disabled="disabled"><span class="todo-list__label__description">${esc(i.text)}</span></label></li>`).join('') + '</ul>';
}
const htmlIsEmpty = (s) => !s || !(s.replace(/<(?!img|table|hr|input)[^>]*>/gi, '').replace(/&nbsp;|\s/g, '')) ;

const MEMO_RE = /memo:\/\/[^\s<>"'`]*[^\s<>"'`.,;:!?)\]}]/g;
function linkifyMemo(root) {
  const nodes = [];
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
    acceptNode: (n) => (!n.nodeValue.includes('memo://') || (n.parentElement && n.parentElement.closest('a,pre,code'))) ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT,
  });
  while (walker.nextNode()) nodes.push(walker.currentNode);
  nodes.forEach((n) => {
    const s = n.nodeValue, frag = document.createDocumentFragment();
    let last = 0;
    s.replace(MEMO_RE, (m, i) => {
      frag.append(s.slice(last, i));
      const a = document.createElement('a'); a.setAttribute('href', m); a.textContent = m; frag.append(a);
      last = i + m.length; return m;
    });
    frag.append(s.slice(last));
    n.replaceWith(frag);
  });
}
function decorate(root) {
  linkifyMemo(root);
  root.querySelectorAll('a[href]').forEach((a) => {
    const href = a.getAttribute('href') || '';
    if (/^memo:/i.test(href)) { a.classList.add('memo-link'); a.removeAttribute('target'); a.title = '문서 링크'; }
    else { a.target = '_blank'; a.rel = 'noopener noreferrer'; }
  });
  root.querySelectorAll('input[type=checkbox]').forEach((i) => { i.disabled = true; });
  return root;
}
function richEl(html, cls) {
  const d = h('div', { class: cls + ' ck-content' });
  d.innerHTML = html || '';
  return decorate(d);
}

/* memo:// 링크 클릭 → 해당 문서 열기 (에디터 안에서는 Ctrl/⌘ + 클릭) */
document.addEventListener('click', (e) => {
  const a = e.target.closest && e.target.closest('a[href^="memo:"]');
  if (!a) return;
  if (a.closest('.ck-editor__editable') && !(e.ctrlKey || e.metaKey)) return;
  e.preventDefault(); e.stopPropagation();
  openByRef(a.getAttribute('href'));
}, true);

async function openByRef(href) {
  let ref = href.replace(/^memo:\/\//i, '').replace(/\/+$/, '');
  try { ref = decodeURIComponent(ref); } catch (_) { /* 그대로 사용 */ }
  try {
    const r = await api('/api/resolve?ref=' + encodeURIComponent(ref));
    let n = await api('/api/notes/' + r.id);
    const from = currentNoteId();
    if (from && from !== n.id) navStack.push(from);
    if (n.locked && !n.unlocked) { n = await promptUnlock(n); if (!n) { navStack.pop(); return; } }
    await navigateTo(n);
  } catch (err) { if (err.status !== 401) toast(err.message); }
}

/* ================================================================ CKEditor (지연 로딩) */
let ckPromise = null;
function loadScript(src) {
  return new Promise((res, rej) => { const s = h('script', { src }); s.onload = res; s.onerror = () => rej(new Error(src + ' 로드 실패')); document.head.append(s); });
}
function loadCK() {
  if (!ckPromise) {
    ckPromise = loadScript('/static/vendor/ckeditor5.umd.js').then(() => loadScript('/static/vendor/ko.umd.js')).then(() => window.CKEDITOR);
    ckPromise.catch(() => { ckPromise = null; });
  }
  return ckPromise;
}
const PLUGIN_NAMES = ['Essentials', 'Paragraph', 'Heading', 'Bold', 'Italic', 'Underline', 'Strikethrough', 'Code', 'Subscript', 'Superscript',
  'Link', 'AutoLink', 'List', 'TodoList', 'BlockQuote', 'CodeBlock', 'Table', 'TableToolbar', 'TableProperties', 'TableCellProperties',
  'TableColumnResize', 'Image', 'ImageCaption', 'ImageStyle', 'ImageToolbar', 'ImageResize', 'ImageUpload', 'ImageInsert', 'LinkImage',
  'SimpleUploadAdapter', 'HorizontalLine', 'FontColor', 'FontBackgroundColor', 'FontSize', 'Highlight', 'Alignment', 'Indent', 'IndentBlock',
  'RemoveFormat', 'SourceEditing', 'GeneralHtmlSupport', 'PasteFromOffice', 'Autoformat', 'TextTransformation', 'FindAndReplace',
  'SpecialCharacters', 'SpecialCharactersEssentials', 'SelectAll'];

function makeMemoLinkPlugin(CK) {
  return class MemoLink extends CK.Plugin {
    init() {
      const editor = this.editor;
      editor.ui.componentFactory.add('memoLink', (locale) => {
        const b = new CK.ButtonView(locale);
        b.set({ label: '문서 링크 (memo://)', tooltip: true, withText: false, icon: `<svg viewBox="0 0 24 24"><path d="${P.link}"/></svg>` });
        b.on('execute', async () => {
          const doc = await pickDocument();
          if (!doc) return;
          const href = 'memo://' + doc.num;
          editor.model.change((writer) => {
            const sel = editor.model.document.selection;
            if (sel.isCollapsed) {
              editor.model.insertContent(writer.createText(doc.title || ('문서 ' + doc.num), { linkHref: href }));
            } else editor.execute('link', href);
          });
          editor.editing.view.focus();
        });
        return b;
      });
    }
  };
}

function ckConfig(CK, initial) {
  const plugins = PLUGIN_NAMES.map((n) => CK[n]).filter(Boolean);
  plugins.push(makeMemoLinkPlugin(CK));
  return {
    licenseKey: 'GPL', language: 'ko', ui: { poweredBy: { position: 'inside', side: 'left', verticalOffset: 4, horizontalOffset: 8 } }, initialData: initial || '', placeholder: '메모 작성...', plugins,
    toolbar: {
      items: ['undo', 'redo', '|', 'heading', '|', 'bold', 'italic', 'underline', 'strikethrough', 'code', '|',
        'fontSize', 'fontColor', 'fontBackgroundColor', 'highlight', '|', 'link', 'memoLink', 'insertImage', 'insertTable', 'blockQuote', 'codeBlock', 'horizontalLine', '|',
        'alignment', 'bulletedList', 'numberedList', 'todoList', 'outdent', 'indent', '|', 'removeFormat', 'findAndReplace', 'specialCharacters', '|', 'sourceEditing'],
      shouldNotGroupWhenFull: false,
    },
    heading: { options: [
      { model: 'paragraph', title: '본문', class: 'ck-heading_paragraph' },
      { model: 'heading1', view: 'h1', title: '제목 1', class: 'ck-heading_heading1' },
      { model: 'heading2', view: 'h2', title: '제목 2', class: 'ck-heading_heading2' },
      { model: 'heading3', view: 'h3', title: '제목 3', class: 'ck-heading_heading3' }] },
    fontSize: { options: [11, 13, 'default', 18, 22, 28, 36], supportAllValues: true },
    link: { addTargetToExternalLinks: true, defaultProtocol: 'https://' },
    image: { toolbar: ['imageTextAlternative', 'toggleImageCaption', '|', 'imageStyle:inline', 'imageStyle:block', 'imageStyle:side', '|', 'resizeImage'] },
    table: { contentToolbar: ['tableColumn', 'tableRow', 'mergeTableCells', 'tableProperties', 'tableCellProperties'] },
    codeBlock: { languages: [
      { language: 'plaintext', label: '일반 텍스트' }, { language: 'html', label: 'HTML' }, { language: 'css', label: 'CSS' },
      { language: 'javascript', label: 'JavaScript' }, { language: 'python', label: 'Python' }, { language: 'bash', label: 'Bash' }, { language: 'json', label: 'JSON' }] },
    simpleUpload: { uploadUrl: '/api/upload', withCredentials: true },
    htmlSupport: {
      allow: [{ name: /^.*$/, styles: true, attributes: true, classes: true }],
      disallow: [{ name: 'script' }, { name: 'style' }, { name: 'iframe' }, { name: 'object' }, { name: 'embed' }],
    },
  };
}

/* ================================================================ 편집 세션 (자동 저장 · 버전 · 알림 동기화) */
const isEmpty = (d) => !d.title.trim() && htmlIsEmpty(d.content) && d.items.every((i) => !i.text.trim()) && d.images.length === 0;

function payload(d) {
  const p = {
    title: d.title, content: d.type === 'text' ? d.content : '', type: d.type,
    items: d.type === 'list' ? d.items.filter((i) => i.text.trim()) : [],
    color: d.color, pinned: d.pinned, archived: d.archived, size: !!d.size, labels: d.labels, images: d.images, _session: d._session,
  };
  if (d._remindDirty) { p.remind_at = d.remind_at ?? null; p.remind_repeat = d.remind_repeat || 'none'; }
  return p;
}
const newDraft = (type = 'text') => ({
  title: '', content: '', type, items: [], color: 'default', pinned: false, archived: false, size: false,
  labels: view.startsWith('label:') ? [view.slice(6)] : [], images: [], remind_at: null, remind_repeat: 'none',
});

function makeSession(draft) {
  const s = {
    draft, dirty: false, timer: null, chain: Promise.resolve(), ed: null,
    touch() { s.dirty = true; clearTimeout(s.timer); s.timer = setTimeout(() => s.save(), 700); },
    save() { clearTimeout(s.timer); s.chain = s.chain.then(() => s._save()).catch(() => {}); return s.chain; },
    async _save(retry = true) {
      if (!s.dirty) return;
      s.ed && s.ed.flush();
      const d = s.draft;
      if (!d.id && isEmpty(d)) { s.dirty = false; return; }
      const body = payload(d);
      const hadRemind = d._remindDirty;
      s.dirty = false;
      try {
        let n;
        if (!d.id) {
          n = await api('/api/notes', 'POST', body);
          d.id = n.id;
          if (POPUP) history.replaceState(null, '', `/?popup=${n.id}` + (IN_PIP ? '&pip=1' : ''));
        } else n = await api('/api/notes/' + d.id, 'PUT', body);
        d.num = n.num; d.updated_at = n.updated_at;
        if (hadRemind) d._remindDirty = false;
        bc && bc.postMessage({ t: 'changed', id: d.id });
      } catch (err) {
        s.dirty = true;
        if (err.status === 423 && retry) { if (await promptUnlock(d)) { s.dirty = true; return s._save(false); } }
        if (err.status !== 401) toast(err.message);
      }
    },
    cancel() { clearTimeout(s.timer); s.dirty = false; },
  };
  return s;
}

/* ---- 잠금 흐름 ---- */
async function promptUnlock(n) {
  const r = await dialog({
    title: '잠긴 문서', body: `"${n.title || '제목 없음'}" 문서의 비밀번호를 입력하세요.`,
    fields: [{ name: 'password', type: 'password', placeholder: '잠금 비밀번호', autocomplete: 'off' }], ok: '열기',
    submit: (v) => api(`/api/notes/${n.id}/unlock`, 'POST', { password: v.password }),
  });
  return r || null;
}
async function ensureUnlocked(n) {
  if (!n.locked || n.unlocked) return n;
  return promptUnlock(n);
}
async function setLockFlow(draft) {
  const fields = [];
  if (draft.locked) fields.push({ name: 'current', type: 'password', placeholder: '현재 잠금 비밀번호' });
  fields.push({ name: 'password', type: 'password', placeholder: draft.locked ? '새 비밀번호 (4자 이상)' : '잠금 비밀번호 (4자 이상)' });
  fields.push({ name: 'again', type: 'password', placeholder: '비밀번호 확인' });
  return dialog({
    title: draft.locked ? '잠금 비밀번호 변경' : '문서 잠금', fields, ok: '저장',
    body: '잠근 문서는 제목만 보이고, 내용·이미지·검색·버전 기록은 비밀번호를 입력해야 열립니다. 비밀번호를 잊으면 복구할 수 없습니다.',
    submit: async (v) => {
      if (v.password !== v.again) throw new Error('비밀번호 확인이 일치하지 않습니다');
      return api(`/api/notes/${draft.id}/lock`, 'POST', { password: v.password, current: v.current });
    },
  });
}
async function removeLockFlow(draft) {
  return dialog({
    title: '잠금 해제', body: '비밀번호를 입력하면 이 문서의 잠금이 영구적으로 해제됩니다.',
    fields: [{ name: 'password', type: 'password', placeholder: '잠금 비밀번호' }], ok: '잠금 해제',
    submit: (v) => api(`/api/notes/${draft.id}/lock`, 'DELETE', { password: v.password }),
  });
}

async function showHistory(draft, onRestored) {
  let revs;
  try { revs = await api(`/api/notes/${draft.id}/revisions`); } catch (err) { toast(err.message); return; }
  dialog({
    title: '버전 기록', wide: true, ok: null, cancel: '닫기',
    body: (close) => {
      const list = h('div', { class: 'rev-list' });
      if (!revs.length) list.append(h('div', { class: 'rev-empty', text: '이전 버전이 없습니다. 문서를 편집할 때마다 최대 10개까지 보관됩니다.' }));
      revs.forEach((r) => {
        list.append(h('div', { class: 'rev-row' },
          h('div', { class: 'rev-main' },
            h('div', { class: 'rev-time', text: fmt(r.saved_at) }),
            h('div', { class: 'rev-title', text: r.title || '(제목 없음)' }),
            h('div', { class: 'rev-prev', text: r.preview || '(내용 없음)' })),
          h('button', { type: 'button', class: 'text-btn', text: '복원', onclick: async () => {
            if (!confirm('이 버전으로 되돌릴까요? (현재 내용도 버전 기록에 남습니다)')) return;
            try { const n = await api(`/api/notes/${draft.id}/revisions/${r.id}/restore`, 'POST'); close(null); onRestored(n); toast('이전 버전으로 복원했습니다'); }
            catch (err) { toast(err.message); }
          } })));
      });
      return list;
    },
  });
}

/* ================================================================ 편집기 (작성창 · 모달 · 팝업 공용) */
function buildEditor(draft, opt = {}) {
  const ed = h('div', { class: 'editor', 'data-color': draft.color });
  draft._session = rid();
  let mode = draft.type === 'list' ? 'list' : (opt.mode || 'edit');
  let ck = null, ckToken = 0, gone = false, ckReady = Promise.resolve();
  const changed = () => opt.onChange && opt.onChange();

  const pinBtn = h('button', { class: 'icon-btn e-pin', type: 'button' });
  const imgBox = h('div', { class: 'e-images' });
  const title = h('input', { class: 'e-title', placeholder: '제목', maxlength: 500 });
  const body = h('div', { class: 'e-body' });
  const chipBox = h('div', { class: 'chips' });
  const fileIn = h('input', { type: 'file', accept: 'image/*', hidden: true, multiple: true });
  const bar = h('div', { class: 'e-bar' });
  const inputs = new Map();

  /* ---- pin ---- */
  function drawPin() {
    pinBtn.innerHTML = '';
    const s = ic('pin');
    if (!draft.pinned) { s.style.fill = 'none'; s.style.stroke = 'currentColor'; s.style.strokeWidth = '1.6'; }
    pinBtn.append(s);
    pinBtn.title = draft.pinned ? '메모 고정 해제' : '메모 고정';
    pinBtn.style.opacity = draft.pinned ? 1 : .6;
  }
  pinBtn.addEventListener('click', () => { draft.pinned = !draft.pinned; if (draft.pinned) draft.archived = false; drawPin(); changed(); });
  drawPin();

  /* ---- attachments ---- */
  function drawImages() {
    imgBox.innerHTML = '';
    imgBox.hidden = draft.images.length === 0;
    draft.images.forEach((name) => {
      const rm = h('button', { type: 'button', title: '이미지 삭제' }); rm.append(ic('close'));
      rm.addEventListener('click', () => { draft.images = draft.images.filter((x) => x !== name); drawImages(); changed(); });
      imgBox.append(h('div', { class: 'thumb' }, h('img', { src: '/uploads/' + name, alt: '' }), rm));
    });
  }
  async function pickedFiles(files) {
    files = [...files].filter((f) => f.type.startsWith('image/'));
    if (!files.length) return;
    if (draft.type === 'text') {
      if (mode !== 'edit') await setMode('edit');
      await ckReady;
      if (ck) ck.execute('uploadImage', { file: files });
      return;
    }
    for (const f of files) {
      const fd = new FormData(); fd.append('file', f, f.name || 'pasted.png');
      try { const r = await api('/api/upload', 'POST', fd); draft.images.push(r.name); } catch (err) { toast(err.message); }
    }
    drawImages(); changed();
  }
  fileIn.addEventListener('change', () => { pickedFiles(fileIn.files); fileIn.value = ''; });
  ed.addEventListener('paste', (e) => {
    if (draft.type === 'text') return;            // 문서는 CKEditor 가 직접 처리
    const files = [...(e.clipboardData?.files || [])].filter((f) => f.type.startsWith('image/'));
    if (files.length) { e.preventDefault(); pickedFiles(files); }
  });

  /* ---- chips: 라벨 · 알림 · 잠금 ---- */
  function drawChips() {
    chipBox.innerHTML = '';
    const mine = labels.filter((l) => draft.labels.includes(l.id));
    if (draft.locked) chipBox.append(h('span', { class: 'chip' }, ic(draft.unlocked ? 'lockOpen' : 'lock'), draft.unlocked ? '잠금(열림)' : '잠금'));
    if (draft.remind_at) {
      const x = h('button', { type: 'button', title: '알림 삭제' }); x.append(ic('close'));
      x.addEventListener('click', () => setRemind(null, 'none'));
      chipBox.append(h('span', { class: 'chip remind' + (draft.remind_ack ? ' done' : draft.remind_at < Date.now() / 1000 ? ' overdue' : '') }, ic('bell'), fmtRemind(draft.remind_at, draft.remind_repeat), x));
    }
    mine.forEach((l) => {
      const x = h('button', { type: 'button', title: '라벨 삭제' }); x.append(ic('close'));
      x.addEventListener('click', () => { draft.labels = draft.labels.filter((i) => i !== l.id); drawChips(); changed(); });
      chipBox.append(h('span', { class: 'chip' }, l.name, x));
    });
    chipBox.hidden = chipBox.children.length === 0;
  }
  function setRemind(at, rep) {
    draft.remind_at = at; draft.remind_repeat = at ? rep : 'none'; draft.remind_ack = false; draft._remindDirty = true;
    drawChips(); changed();
  }

  /* ---- 본문 ---- */
  function syncFromCK() {
    if (!ck) return;
    try {
      const se = ck.plugins.has('SourceEditing') && ck.plugins.get('SourceEditing');
      if (se && se.isSourceEditingMode) se.updateEditorData();
      draft.content = ck.getData();
    } catch (_) { /* 이미 파괴됨 */ }
  }
  async function destroyCK() {
    ckToken++;
    if (ck) { syncFromCK(); const c = ck; ck = null; try { await c.destroy(); } catch (_) { /* ignore */ } }
  }
  function mountCK(host, focus) {
    const token = ++ckToken;
    ckReady = loadCK().then((CK) => CK.ClassicEditor.create(host, ckConfig(CK, draft.content))).then((editor) => {
      if (gone || token !== ckToken) { editor.destroy(); return; }
      ck = editor;
      let t;
      editor.model.document.on('change:data', () => { clearTimeout(t); t = setTimeout(() => { if (ck === editor) { draft.content = editor.getData(); changed(); } }, 150); });
      editor.editing.view.document.on('keydown', (evt, data) => { if (data.keyCode === 27 && opt.escClose) opt.onClose(); });
      if (focus) editor.editing.view.focus();
    }).catch((err) => { console.error(err); toast('편집기를 불러오지 못했습니다: ' + err.message); });
    return ckReady;
  }
  async function renderBody(focus) {
    await destroyCK();
    body.innerHTML = ''; inputs.clear();
    if (draft.type === 'text') {
      if (mode === 'view') {
        const v = richEl(draft.content, 'e-view');
        v.addEventListener('dblclick', (e) => { if (!e.target.closest('a')) setMode('edit'); });
        if (htmlIsEmpty(draft.content)) v.append(h('p', { class: 'empty-placeholder', text: '내용이 없습니다. 편집 버튼을 눌러 작성하세요.' }));
        body.append(v);
      } else {
        const host = h('div', { class: 'e-ck' });
        body.append(host);
        await mountCK(host, focus !== false);
      }
      return;
    }
    const box = h('div', { class: 'e-items' });
    const open = draft.items.filter((i) => !i.checked), done = draft.items.filter((i) => i.checked);
    open.forEach((it) => box.append(itemRow(it)));
    const addIn = h('input', { type: 'text', placeholder: '목록 항목' });
    addIn.addEventListener('input', () => {
      const v = addIn.value; if (!v) return;
      addIn.value = '';
      const it = { text: v, checked: false };
      draft.items.push(it); renderBody(it); changed();
    });
    box.append(h('div', { class: 'e-item add' }, ic('add'), addIn));
    if (done.length) {
      box.append(h('div', { class: 'note-items' }, h('div', { class: 'divider', text: `완료된 항목 ${done.length}개` })));
      done.forEach((it) => box.append(itemRow(it)));
    }
    body.append(box);
    inputs.set('__add', addIn);
    if (focus === 'add') addIn.focus();
    else if (focus && inputs.get(focus)) { const el = inputs.get(focus); el.focus(); el.setSelectionRange(el.value.length, el.value.length); }
  }
  function itemRow(it) {
    const cb = h('input', { type: 'checkbox', class: 'cb' }); cb.checked = it.checked;
    const inp = h('input', { type: 'text', placeholder: '목록 항목', value: it.text });
    const x = h('button', { class: 'x', type: 'button', title: '항목 삭제' }); x.append(ic('close'));
    inputs.set(it, inp);
    cb.addEventListener('change', () => { it.checked = cb.checked; renderBody(it); changed(); });
    inp.addEventListener('input', () => { it.text = inp.value; changed(); });
    inp.addEventListener('keydown', (e) => {
      const idx = draft.items.indexOf(it);
      if (e.key === 'Enter') { e.preventDefault(); const ni = { text: '', checked: false }; draft.items.splice(idx + 1, 0, ni); renderBody(ni); changed(); }
      else if (e.key === 'Backspace' && inp.value === '') {
        e.preventDefault(); draft.items.splice(idx, 1);
        const prev = draft.items.slice(0, idx).reverse().find((i) => !i.checked && !it.checked);
        renderBody(prev || 'add'); changed();
      }
    });
    x.addEventListener('click', () => { draft.items.splice(draft.items.indexOf(it), 1); renderBody(); changed(); });
    return h('div', { class: 'e-item' + (it.checked ? ' done' : '') }, cb, inp, x);
  }
  async function setMode(m) {
    if (draft.type !== 'text') return;
    await destroyCK();
    mode = m; await renderBody(); drawToolbar();
  }
  async function toggleType() {
    await destroyCK();
    if (draft.type === 'text') { draft.items = htmlToLines(draft.content); draft.content = ''; draft.type = 'list'; mode = 'list'; }
    else { draft.content = itemsToHtml(draft.items); draft.items = []; draft.type = 'text'; mode = 'edit'; }
    await renderBody(draft.type === 'list' ? 'add' : true);
    drawToolbar(); changed();
  }

  /* ---- 툴바 ---- */
  function moreMenu(anchor) {
    const m = h('div', { class: 'menu' });
    const item = (icon, label, fn) => m.append(h('button', { type: 'button', class: 'menu-item', onclick: () => { closePopup(); fn(); } }, ic(icon), h('span', { text: label })));
    if (!draft.locked) item('lock', '문서 잠금', async () => { await flushNow(); const n = await setLockFlow(draft); if (n) { Object.assign(draft, { locked: n.locked, unlocked: n.unlocked }); drawChips(); drawToolbar(); opt.onMeta && opt.onMeta(); } });
    else {
      item('lock', '잠금 비밀번호 변경', async () => { const n = await setLockFlow(draft); if (n) toast('잠금 비밀번호를 변경했습니다'); });
      item('lockOpen', '잠금 해제 (영구)', async () => { const n = await removeLockFlow(draft); if (n) { Object.assign(draft, { locked: n.locked, unlocked: n.unlocked }); drawChips(); drawToolbar(); opt.onMeta && opt.onMeta(); toast('잠금을 해제했습니다'); } });
      item('lock', '지금 바로 잠그기', async () => { await flushNow(); await api(`/api/notes/${draft.id}/relock`, 'POST'); opt.onRelock ? opt.onRelock() : opt.onClose(); });
    }
    item('restore', '버전 기록 (최근 10개)', async () => { await flushNow(); showHistory(draft, (n) => opt.onReplace && opt.onReplace(n)); });
    item('copy', `링크 복사 (memo://${draft.num})`, async () => { toast((await copyText('memo://' + draft.num)) ? `memo://${draft.num} 복사됨` : '복사하지 못했습니다'); });
    if (!opt.popup) {
      item('openNew', '팝업 창으로 열기', () => opt.onPopout && opt.onPopout('window'));
    }
    item('top', '항상 위 창으로 열기', () => opt.onPopout && opt.onPopout('pip'));
    return m;
  }
  async function flushNow() { syncFromCK(); opt.flush && await opt.flush(); }

  function drawToolbar() {
    bar.innerHTML = '';
    if (opt.onBack) bar.append(iconBtn('back', '이전 문서', opt.onBack));
    const colorBtn = iconBtn('palette', '배경 옵션', null);
    colorBtn.addEventListener('click', () => openPopup(colorBtn, palettePopup(draft.color, (c) => { draft.color = c; ed.dataset.color = c; changed(); })));
    const labelBtn = iconBtn('label', '라벨 변경', null);
    labelBtn.addEventListener('click', () => openPopup(labelBtn, labelPopup(draft.labels, (ids) => { draft.labels = ids; drawChips(); changed(); })));
    const remindBtn = iconBtn('bell', '알림 추가', null);
    remindBtn.addEventListener('click', () => openPopup(remindBtn, reminderPopup(draft, setRemind)));
    bar.append(colorBtn, labelBtn, remindBtn, iconBtn('image', '이미지 추가', () => fileIn.click()),
      iconBtn('checklist', draft.type === 'text' ? '체크박스 목록으로 전환' : '일반 문서로 전환', toggleType));
    if (draft.type === 'text') bar.append(iconBtn(mode === 'view' ? 'edit' : 'visibility', mode === 'view' ? '편집' : '읽기 모드', () => setMode(mode === 'view' ? 'edit' : 'view'), 'mode-btn'));
    bar.append(iconBtn(draft.archived ? 'unarchive' : 'archive', draft.archived ? '보관 취소' : '보관처리', () => {
      draft.archived = !draft.archived; if (draft.archived) draft.pinned = false;
      if (opt.onArchive) opt.onArchive(); else { drawToolbar(); drawPin(); changed(); }
    }));
    bar.append(iconBtn('width', draft.size ? '메모 좁게' : '메모 넓게', () => {
      draft.size = !draft.size; drawToolbar(); changed();
    }, draft.size ? 'on' : ''));
    if (opt.onTrash) bar.append(iconBtn('trash', '삭제', opt.onTrash));
    if (!opt.isNew && draft.id) { const mb = iconBtn('more', '더보기', null); mb.addEventListener('click', () => openPopup(mb, moreMenu(mb))); bar.append(mb); }
    bar.append(h('button', { class: 'text-btn close-btn', type: 'button', text: '닫기', onclick: () => opt.onClose() }));
  }

  title.value = draft.title;
  title.addEventListener('input', () => { draft.title = title.value; changed(); });
  title.addEventListener('keydown', (e) => { if (e.key === 'Enter') { e.preventDefault(); ed.focusBody(); } });

  ed.append(pinBtn, imgBox, title, body, chipBox);
  if (!opt.isNew && draft.num) ed.append(h('div', { class: 'e-meta', text: `문서 #${draft.num}` + (draft.updated_at ? ` · 수정됨: ${fmt(draft.updated_at)}` : '') }));
  ed.append(bar, fileIn);
  drawToolbar(); drawImages(); drawChips();
  renderBody(opt.autofocus === false ? false : (draft.type === 'list' ? false : true));

  ed.flush = syncFromCK;
  ed.ready = () => ckReady;
  ed.destroy = async () => { gone = true; await destroyCK(); };
  ed.focusTitle = () => title.focus();
  ed.focusBody = () => {
    if (draft.type === 'text' && ck) ck.editing.view.focus();
    else if (draft.type === 'list') (inputs.get('__add') || title).focus();
    else title.focus();
  };
  ed.pickImage = () => fileIn.click();
  return ed;
}

/* ================================================================ 작성창 */
let composerOpen = false, composerDraft = null, composerEd = null, composerSess = null;
function renderComposer() {
  closePopup();
  composerOpen = false; composerEd = null;
  composerEl.innerHTML = '';
  if (['archive', 'trash', 'reminders'].includes(view) || q) { composerEl.hidden = true; return; }
  composerEl.hidden = false;
  const bar = h('div', { class: 'take-note' },
    h('span', { class: 'grow', text: '메모 작성...' }),
    iconBtn('checklist', '체크리스트가 있는 새 메모', (e) => { e.stopPropagation(); openComposer('list'); }),
    iconBtn('image', '이미지가 있는 새 메모', (e) => { e.stopPropagation(); openComposer('text', true); }));
  bar.addEventListener('click', () => openComposer('text'));
  composerEl.append(bar);
}
function openComposer(type, pickImage) {
  composerOpen = true;
  composerDraft = newDraft(type);
  composerEd = buildEditor(composerDraft, { isNew: true, mode: 'edit', onClose: closeComposer, escClose: true });
  composerEl.replaceChildren(composerEd);
  if (pickImage) composerEd.pickImage(); else composerEd.focusTitle();
}
async function closeComposer() {
  if (!composerOpen) return;
  const d = composerDraft, ed = composerEd;
  composerOpen = false; composerDraft = null; composerEd = null;
  closePopup();
  if (ed) { await ed.ready().catch(() => {}); ed.flush(); await ed.destroy(); }
  try { if (!isEmpty(d)) { const body = payload(d); await api('/api/notes', 'POST', body); } }
  catch (err) { toast(err.message); }
  renderComposer();
  loadNotes();
}

/* ================================================================ 카드 */
async function patch(id, body, msg, undoBody) {
  try {
    await api('/api/notes/' + id, 'PUT', body);
    if (msg) toast(msg, undoBody ? '실행취소' : null, undoBody && (async () => { await api('/api/notes/' + id, 'PUT', undoBody); loadNotes(); }));
  } catch (err) {
    if (err.status === 423) {
      const n = notes.find((x) => x.id === id);
      if (n && await promptUnlock(n)) return patch(id, body, msg, undoBody);
    } else toast(err.message);
  }
  loadNotes();
}
async function doRemindFromCard(n, at, rep) {
  try { await api('/api/notes/' + n.id, 'PUT', { remind_at: at, remind_repeat: rep }); } catch (err) { toast(err.message); }
  loadNotes();
}

function buildCard(n) {
  const card = h('div', { class: 'note' + (n.size ? ' wide' : '') + (n.locked && !n.unlocked ? ' is-locked' : ''), 'data-color': n.color, 'data-id': n.id });
  const hidden = n.locked && !n.unlocked;

  if (!hidden) n.images.slice(0, 1).forEach((name) => card.append(h('img', { class: 'note-img', src: '/uploads/' + name, alt: '', loading: 'lazy' })));

  if (view !== 'trash') {
    const pin = h('button', { class: 'icon-btn note-pin' + (n.pinned ? ' on' : ''), type: 'button', title: n.pinned ? '메모 고정 해제' : '메모 고정' });
    const s = ic('pin');
    if (!n.pinned) { s.style.fill = 'none'; s.style.stroke = 'currentColor'; s.style.strokeWidth = '1.6'; }
    pin.append(s);
    pin.addEventListener('click', (e) => { e.stopPropagation(); patch(n.id, { pinned: !n.pinned }); });
    card.append(pin);
  }

  const bodyEl = h('div', { class: 'note-body' });
  if (n.title || n.locked) {
    const t = h('div', { class: 'note-title' });
    if (n.locked) t.append(ic(hidden ? 'lock' : 'lockOpen'));
    t.append(h('span', { text: n.title }));
    bodyEl.append(t);
  }
  if (hidden) bodyEl.append(h('div', { class: 'locked-body' }, h('span', { text: '잠긴 문서입니다' }), h('i'), h('i'), h('i')));
  else if (n.type === 'text' && n.content) bodyEl.append(richEl(n.content, 'note-text'));
  else if (n.type === 'list') {
    const box = h('div', { class: 'note-items' });
    const open = n.items.filter((i) => !i.checked), done = n.items.filter((i) => i.checked);
    const mk = (it) => {
      const cb = h('input', { type: 'checkbox', class: 'cb' }); cb.checked = it.checked;
      if (view === 'trash') cb.disabled = true;
      cb.addEventListener('click', (e) => e.stopPropagation());
      cb.addEventListener('change', () => { it.checked = cb.checked; patch(n.id, { items: n.items }); });
      return h('div', { class: 'item' + (it.checked ? ' done' : '') }, cb, h('span', { class: 't', text: it.text }));
    };
    open.slice(0, 20).forEach((it) => box.append(mk(it)));
    if (done.length) { box.append(h('div', { class: 'divider', text: `완료된 항목 ${done.length}개` })); done.slice(0, 5).forEach((it) => box.append(mk(it))); }
    bodyEl.append(box);
  }
  if (!hidden && !(n.title || n.content || n.items.length || n.images.length)) bodyEl.append(h('div', { class: 'empty-placeholder', text: '빈 메모' }));
  card.append(bodyEl);

  const mine = labels.filter((l) => n.labels.includes(l.id));
  const chips = h('div', { class: 'chips' });
  if (n.remind_at) chips.append(h('span', { class: 'chip remind' + (n.remind_at < Date.now() / 1000 && !n.remind_ack ? ' overdue' : '') + (n.remind_ack ? ' done' : ''), title: '알림' }, ic('bell'), fmtRemind(n.remind_at, n.remind_repeat)));
  mine.forEach((l) => chips.append(h('span', { class: 'chip', text: l.name })));
  if (chips.children.length) card.append(chips);

  const tools = h('div', { class: 'note-tools' });
  if (view === 'trash') {
    tools.append(
      iconBtn('trashForever', '완전히 삭제', async (e) => {
        e.stopPropagation();
        if (!confirm('이 메모를 영구 삭제할까요?')) return;
        try { await api('/api/notes/' + n.id, 'DELETE'); } catch (err) {
          if (err.status === 423 && await promptUnlock(n)) { await api('/api/notes/' + n.id, 'DELETE'); } else toast(err.message);
        }
        loadNotes();
      }),
      iconBtn('restore', '복원', (e) => { e.stopPropagation(); patch(n.id, { trashed: false }, '메모를 복원했습니다'); }));
  } else {
    const colorBtn = iconBtn('palette', '배경 옵션', null);
    colorBtn.addEventListener('click', (e) => { e.stopPropagation(); openPopup(colorBtn, palettePopup(n.color, (c) => { n.color = c; card.dataset.color = c; api('/api/notes/' + n.id, 'PUT', { color: c }); }), loadNotes); });
    const labelBtn = iconBtn('label', '라벨 변경', null);
    labelBtn.addEventListener('click', (e) => { e.stopPropagation(); openPopup(labelBtn, labelPopup(n.labels, (ids) => { n.labels = ids; api('/api/notes/' + n.id, 'PUT', { labels: ids }); }), loadNotes); });
    const remindBtn = iconBtn('bell', '알림 설정', null);
    remindBtn.addEventListener('click', (e) => { e.stopPropagation(); openPopup(remindBtn, reminderPopup(n, (at, rep) => doRemindFromCard(n, at, rep))); });
    const sizeBtn = iconBtn('width', n.size ? '메모 좁게' : '메모 넓게', (e) => {
      e.stopPropagation();
      n.size = !n.size; card.classList.toggle('wide', n.size); layoutGrid();
      patch(n.id, { size: n.size });
    }, n.size ? 'on' : '');
    tools.append(colorBtn, labelBtn, remindBtn, sizeBtn);
    if (hidden) tools.append(iconBtn('lock', '잠금 해제', async (e) => { e.stopPropagation(); if (await promptUnlock(n)) loadNotes(); }));
    else if (n.locked) tools.append(iconBtn('lockOpen', '지금 잠그기', async (e) => { e.stopPropagation(); await api(`/api/notes/${n.id}/relock`, 'POST'); loadNotes(); }));
    tools.append(
      iconBtn(n.archived ? 'unarchive' : 'archive', n.archived ? '보관 취소' : '보관처리', (e) => {
        e.stopPropagation();
        patch(n.id, { archived: !n.archived }, n.archived ? '메모 보관이 취소되었습니다' : '메모가 보관처리되었습니다', { archived: n.archived, pinned: n.pinned });
      }),
      iconBtn('trash', '삭제', async (e) => {
        e.stopPropagation();
        if (hidden && !(await promptUnlock(n))) return;
        patch(n.id, { trashed: true }, '메모가 휴지통으로 이동되었습니다', { trashed: false });
      }));
  }
  card.append(tools);

  if (view !== 'trash') card.addEventListener('click', () => { if (Date.now() < suppressClickUntil) return; openNote(n); });
  return card;
}

/* ================================================================ 목록 렌더링 + 드래그 정렬 */
const EMPTY = {
  notes: '추가하는 메모가 여기에 표시됩니다.', archive: '보관처리된 메모가 여기에 표시됩니다.', trash: '휴지통에 메모 없음',
  label: '이 라벨과 일치하는 메모가 아직 없습니다.', search: '검색결과와 일치하는 메모가 없습니다.', reminders: '알림이 설정된 메모가 여기에 표시됩니다.',
};
let sortables = [];
function setupSort() {
  sortables.forEach((s) => s.destroy()); sortables = [];
  const ok = window.Sortable && !q && (view === 'notes' || view === 'archive' || view.startsWith('label:'));
  if (!ok) return;
  [pinnedGrid, gridEl].forEach((el) => {
    if (!el.children.length) return;
    sortables.push(window.Sortable.create(el, {
      animation: 150, forceFallback: true, fallbackOnBody: true, fallbackTolerance: 5,
      delay: 250, delayOnTouchOnly: true, touchStartThreshold: 6,
      filter: '.icon-btn, input, a, .note-tools, .chip', preventOnFilter: false,
      ghostClass: 'drag-ghost', chosenClass: 'drag-chosen', dragClass: 'drag-active',
      onStart: () => closePopup(),
      onEnd: onSortEnd,
    }));
  });
}
async function onSortEnd(evt) {
  suppressClickUntil = Date.now() + 300;
  layoutGrid();
  if (evt.oldIndex === evt.newIndex && evt.from === evt.to) return;
  const idsOf = (el) => [...el.children].map((c) => c.dataset.id).filter(Boolean);
  const ids = idsOf(evt.to);
  const byId = Object.fromEntries(notes.map((n) => [n.id, n]));
  notes = [...idsOf(pinnedGrid), ...idsOf(gridEl)].map((id) => byId[id]).filter(Boolean);
  try { await api('/api/notes/reorder', 'POST', { ids }); bc && bc.postMessage({ t: 'changed' }); }
  catch (err) { toast(err.message); loadNotes(); }
}

function render() {
  gridEl.innerHTML = ''; pinnedGrid.innerHTML = '';
  const list = gridMode === 'list';
  gridEl.classList.toggle('list-mode', list); pinnedGrid.classList.toggle('list-mode', list);
  const pinned = ['trash', 'archive', 'reminders'].includes(view) ? [] : notes.filter((n) => n.pinned);
  const others = notes.filter((n) => !pinned.includes(n));
  pinned.forEach((n) => pinnedGrid.append(buildCard(n)));
  others.forEach((n) => gridEl.append(buildCard(n)));
  $('#pinnedHeader').hidden = !pinned.length;
  $('#otherHeader').hidden = !(pinned.length && others.length);
  const empty = notes.length === 0;
  $('#emptyState').hidden = !empty;
  if (empty) $('#emptyText').textContent = q ? EMPTY.search : view.startsWith('label:') ? EMPTY.label : EMPTY[view] || EMPTY.notes;
  $('#trashBanner').hidden = !(view === 'trash' && !empty);
  setupSort();
  layoutGrid();
}

/* CSS 그리드 매서리: 카드 높이만큼 행 span 을 계산한다 (넓은 메모는 2열 span). */
function layoutGrid() {
  const rowH = 8, gap = 16;
  [gridEl, pinnedGrid].forEach((el) => {
    el.querySelectorAll('.note').forEach((card) => {
      const hgt = card.getBoundingClientRect().height;
      card.style.gridRowEnd = 'span ' + Math.max(1, Math.ceil((hgt + gap) / rowH));
    });
  });
}
document.addEventListener('load', (e) => { if (e.target && e.target.tagName === 'IMG') layoutGrid(); }, true);
let gridLayoutTimer = null;
window.addEventListener('resize', () => { clearTimeout(gridLayoutTimer); gridLayoutTimer = setTimeout(layoutGrid, 150); });

let loadSeq = 0;
async function loadNotes() {
  const seq = ++loadSeq;
  try {
    const data = await api(`/api/notes?view=${encodeURIComponent(view)}&q=${encodeURIComponent(q)}`);
    if (seq !== loadSeq) return;
    notes = data;
    render();
    loadCounts();
  } catch (err) { if (err.status !== 401) toast(err.message); }
}
async function loadLabels() { labels = await api('/api/labels'); renderLabelNav(); }

/* 사이드바 카운트: 전체/뷰/라벨별 갯수를 작게 보여준다. */
async function loadCounts() {
  try { counts = await api('/api/counts'); } catch (_) { return; }
  updateNavCounts();
}
function updateNavCounts() {
  document.querySelectorAll('#sidebar .nav-item[data-view]').forEach((a) => {
    const v = a.dataset.view;
    const n = v.startsWith('label:') ? (counts.labels[v.slice(6)] || 0) : (counts[v] || 0);
    const s = a.querySelector('.nav-count');
    if (s) s.textContent = n ? String(n) : '';
  });
  $('#navTotal').textContent = counts.total ? `전체 메모 ${counts.total}개` : '';
}

/* ================================================================ 모달 (문서 열기) */
const modal = $('#modal'), modalCard = $('#modalCard');
let modalSess = null;
const currentNoteId = () => (modalSess && modalSess.draft.id) || (popupSess && popupSess.draft.id) || null;

async function openNote(n) {
  const full = await ensureUnlocked(n);
  if (!full) return;
  navStack.length = 0;
  openModalNote(full);
}
let navigateTo = (n) => openModalNote(n);

async function openModalNote(n) {
  if (modalSess) await closeModal(true);
  closePopup();
  const draft = clone(n);
  const sess = makeSession(draft);
  modalSess = sess;
  const hasBody = n.type === 'text' && !htmlIsEmpty(n.content);
  const ed = buildEditor(draft, {
    isNew: false, mode: hasBody ? 'view' : 'edit', autofocus: !hasBody,
    onChange: () => sess.touch(),
    onClose: () => closeModal(),
    escClose: true,
    flush: () => sess.save(),
    onBack: navStack.length ? async () => { const id = navStack.pop(); try { const p = await api('/api/notes/' + id); const u = await ensureUnlocked(p); if (u) await openModalNote(u); } catch (e) { toast(e.message); } } : null,
    onReplace: (nn) => { sess.cancel(); modalSess = null; hideModal(); ed.destroy(); openModalNote(nn); loadNotes(); },
    onRelock: async () => { await closeModal(); },
    onMeta: () => loadNotes(),
    onPopout: async (kind) => { const id = draft.id; await closeModal(); popout(id, kind); },
    onArchive: async () => {
      const arch = draft.archived, id = draft.id;
      await closeModal();
      toast(arch ? '메모가 보관처리되었습니다' : '메모 보관이 취소되었습니다', '실행취소', async () => { await api('/api/notes/' + id, 'PUT', { archived: !arch }); loadNotes(); });
    },
    onTrash: async () => {
      const id = draft.id;
      await closeModal(true);
      try { await api('/api/notes/' + id, 'PUT', { trashed: true }); } catch (err) { toast(err.message); }
      loadNotes();
      toast('메모가 휴지통으로 이동되었습니다', '실행취소', async () => { await api('/api/notes/' + id, 'PUT', { trashed: false }); loadNotes(); });
    },
  });
  sess.ed = ed;
  modalCard.replaceChildren(ed);
  modal.hidden = false;
  document.body.style.overflow = 'hidden';
}
async function closeModal(silent) {
  const sess = modalSess;
  if (!sess) return;
  modalSess = null;
  if (sess.ed) { await sess.ed.ready().catch(() => {}); sess.ed.flush(); }
  sess.dirty = sess.dirty || false;
  await sess.save();
  if (sess.ed) await sess.ed.destroy();
  closePopup();
  modal.hidden = true; document.body.style.overflow = '';
  modalCard.innerHTML = '';
  if (!silent) { navStack.length = 0; loadNotes(); }
}
function hideModal() { closePopup(); modal.hidden = true; document.body.style.overflow = ''; }
modal.addEventListener('mousedown', (e) => { if (e.target === modal) closeModal(); });

/* ================================================================ 팝업 창 / 항상 위 */
function popout(id, kind) {
  if (kind === 'pip') { openPip(id, () => loadNotes()); return; }
  const w = window.open(`/?popup=${encodeURIComponent(id)}`, 'keep-' + id, 'popup=yes,width=480,height=640');
  if (!w) toast('팝업이 차단되었습니다. 브라우저의 팝업 허용을 켜 주세요.');
}
async function openPip(id, onClosed) {
  if (!('documentPictureInPicture' in window)) {
    dialog({ title: '항상 위 창을 사용할 수 없습니다', ok: '확인', cancel: '닫기',
      body: '이 기능은 Chrome/Edge 116 이상에서 HTTPS 또는 localhost 로 접속했을 때만 지원됩니다. 내부망 http 주소로 쓰는 경우, 주소창에 chrome://flags/#unsafely-treat-insecure-origin-as-secure 를 열어 현재 주소(예: http://192.168.0.10:8080)를 추가하고 브라우저를 다시 시작하세요. 그 전에는 "팝업 창" 모드를 쓰고, Windows PowerToys 의 "항상 위에 고정"(Win+Ctrl+T) 같은 OS 기능을 함께 쓸 수 있습니다.' });
    return false;
  }
  try {
    const pip = await window.documentPictureInPicture.requestWindow({ width: 440, height: 620 });
    pip.document.title = 'Keep 메모';
    const st = pip.document.createElement('style');
    st.textContent = 'html,body{margin:0;height:100%;overflow:hidden;background:#fff}iframe{border:0;width:100%;height:100%;display:block}';
    pip.document.head.append(st);
    const f = pip.document.createElement('iframe');
    f.src = `/?popup=${encodeURIComponent(id)}&pip=1`;
    pip.document.body.append(f);
    pip.addEventListener('pagehide', () => onClosed && onClosed());
    return true;
  } catch (err) { toast('항상 위 창을 열 수 없습니다: ' + err.message); return false; }
}

/* ---- 팝업 페이지(?popup=ID) ---- */
let popupSess = null;
async function openPopupNote(n) {
  const root = $('#popupRoot');
  if (popupSess && popupSess.ed) { popupSess.ed.flush(); await popupSess.save(); await popupSess.ed.destroy(); }
  const draft = n ? clone(n) : newDraft('text');
  const sess = makeSession(draft);
  popupSess = sess;
  document.title = (draft.title || '새 메모') + ' - Keep';
  const hasBody = n && n.type === 'text' && !htmlIsEmpty(n.content);
  const closeWin = async () => { sess.ed && sess.ed.flush(); await sess.save(); IN_PIP ? window.parent.close() : window.close(); };
  const ed = buildEditor(draft, {
    isNew: !n, popup: true, mode: hasBody ? 'view' : 'edit', autofocus: !hasBody,
    onChange: () => { sess.touch(); document.title = (draft.title || '새 메모') + ' - Keep'; },
    onClose: closeWin, flush: () => sess.save(),
    onBack: navStack.length ? async () => { const id = navStack.pop(); const p = await api('/api/notes/' + id); const u = await ensureUnlocked(p); if (u) openPopupNote(u); } : null,
    onReplace: (nn) => { sess.cancel(); openPopupNote(nn); },
    onRelock: closeWin,
    onPopout: async (kind) => {
      if (kind !== 'pip' || IN_PIP) return;
      sess.ed.flush(); await sess.save();
      const ok = await openPip(draft.id, () => location.reload());
      if (ok) { await sess.ed.destroy(); popupSess = null; root.innerHTML = ''; root.append(h('div', { class: 'popup-msg' }, h('p', { text: '항상 위 창에서 편집 중입니다.' }), h('button', { class: 'text-btn', type: 'button', text: '이 창 닫기', onclick: () => window.close() }))); }
    },
    onArchive: async () => { await sess.save(); await api('/api/notes/' + draft.id, 'PUT', { archived: draft.archived, pinned: draft.pinned }); bc && bc.postMessage({ t: 'changed' }); closeWin(); },
    onTrash: draft.id ? async () => { sess.cancel(); await api('/api/notes/' + draft.id, 'PUT', { trashed: true }); bc && bc.postMessage({ t: 'changed' }); closeWin(); } : null,
  });
  sess.ed = ed;
  root.replaceChildren(ed);
  if (!n) ed.focusTitle();
}
async function bootPopup() {
  document.body.classList.add('popup-mode');
  if (IN_PIP) document.body.classList.add('in-pip');
  navigateTo = (n) => openPopupNote(n);
  const root = $('#popupRoot');
  if (POPUP === 'new') { await openPopupNote(null); return; }
  try {
    let n = await api('/api/notes/' + encodeURIComponent(POPUP));
    if (n.locked && !n.unlocked) { n = await promptUnlock(n); if (!n) { root.append(h('div', { class: 'popup-msg' }, h('p', { text: '잠긴 문서입니다.' }), h('button', { class: 'text-btn', onclick: () => location.reload(), text: '다시 시도' }))); return; } }
    await openPopupNote(n);
  } catch (err) { if (err.status !== 401) root.append(h('div', { class: 'popup-msg' }, h('p', { text: err.message }))); }
}

/* ================================================================ 사이드바 / 라벨 */
const sidebar = $('#sidebar');
function setSidebar(open) { sidebar.classList.toggle('open', open); document.body.classList.toggle('sidebar-open', open); }
$('#menuBtn').addEventListener('click', () => setSidebar(!sidebar.classList.contains('open')));
$('#scrim').addEventListener('click', () => setSidebar(false));

function renderLabelNav() {
  const box = $('#labelNav'); box.innerHTML = '';
  labels.forEach((l) => box.append(h('a', { class: 'nav-item' + (view === 'label:' + l.id ? ' active' : ''), 'data-view': 'label:' + l.id }, ic('label'), h('span', { class: 'nav-label', text: l.name }), h('span', { class: 'nav-count' }))));
  highlightNav();
  updateNavCounts();
}
const TITLES = { archive: '보관처리됨', trash: '휴지통', reminders: '알림' };
function highlightNav() {
  document.querySelectorAll('#sidebar .nav-item[data-view]').forEach((a) => a.classList.toggle('active', a.dataset.view === view));
  const lab = view.startsWith('label:') ? labels.find((l) => l.id === view.slice(6)) : null;
  const name = TITLES[view] || (lab && lab.name) || 'Keep';
  $('#brandText').textContent = name;
  document.title = (name === 'Keep' ? '' : name + ' - ') + 'Keep 메모';
}
function setView(v) {
  view = v; q = ''; $('#searchInput').value = ''; $('#searchClear').hidden = true;
  closePopup(); highlightNav(); renderComposer(); loadNotes();
}
$('#sidebar').addEventListener('click', (e) => {
  const a = e.target.closest('.nav-item[data-view]');
  if (!a) return;
  setView(a.dataset.view);
  if (window.innerWidth <= 900) setSidebar(false);
});

const labelDialog = $('#labelDialog');
function drawLabelList() {
  const box = $('#labelList'); box.innerHTML = '';
  labels.forEach((l) => {
    const inp = h('input', { value: l.name, maxlength: 50 });
    const commit = async () => {
      const v = inp.value.trim();
      if (!v || v === l.name) { inp.value = l.name; return; }
      try { await api('/api/labels/' + l.id, 'PUT', { name: v }); l.name = v; labels.sort((a, b) => a.name.localeCompare(b.name, 'ko')); renderLabelNav(); }
      catch (err) { toast(err.message); inp.value = l.name; }
    };
    inp.addEventListener('blur', commit);
    inp.addEventListener('keydown', (e) => { if (e.key === 'Enter') inp.blur(); });
    box.append(h('div', { class: 'll-row' }, iconBtn('label', '라벨', null), inp,
      iconBtn('trash', '라벨 삭제', async () => {
        if (!confirm(`"${l.name}" 라벨을 삭제할까요? 메모는 삭제되지 않습니다.`)) return;
        await api('/api/labels/' + l.id, 'DELETE');
        labels = labels.filter((x) => x.id !== l.id);
        if (view === 'label:' + l.id) setView('notes'); else loadNotes();
        renderLabelNav(); drawLabelList();
      })));
  });
}
$('#editLabelsBtn').addEventListener('click', () => { drawLabelList(); labelDialog.hidden = false; $('#newLabelInput').focus(); });
async function addLabel() {
  const v = $('#newLabelInput').value.trim();
  if (!v) return;
  try {
    const l = await api('/api/labels', 'POST', { name: v });
    if (!labels.some((x) => x.id === l.id)) labels.push(l);
    labels.sort((a, b) => a.name.localeCompare(b.name, 'ko'));
    $('#newLabelInput').value = ''; renderLabelNav(); drawLabelList();
  } catch (err) { toast(err.message); }
}
$('#newLabelBtn').addEventListener('click', addLabel);
$('#newLabelInput').addEventListener('keydown', (e) => { if (e.key === 'Enter') addLabel(); });
const closeLabelDialog = () => { labelDialog.hidden = true; loadNotes(); };
$('#labelDialogClose').addEventListener('click', closeLabelDialog);
labelDialog.addEventListener('mousedown', (e) => { if (e.target === labelDialog) closeLabelDialog(); });

/* ================================================================ 상단 바 */
let searchTimer;
$('#searchInput').addEventListener('input', (e) => {
  clearTimeout(searchTimer);
  $('#searchClear').hidden = !e.target.value;
  searchTimer = setTimeout(() => { q = e.target.value.trim(); renderComposer(); loadNotes(); }, 250);
});
$('#searchClear').addEventListener('click', () => { $('#searchInput').value = ''; $('#searchClear').hidden = true; q = ''; renderComposer(); loadNotes(); });
$('#searchBtn').addEventListener('click', () => $('#searchInput').focus());
$('#popupNewBtn').addEventListener('click', () => popout('new', 'window'));

function drawViewBtn() {
  const b = $('#viewBtn'); b.innerHTML = svgStr(gridMode === 'grid' ? 'list' : 'grid');
  b.title = gridMode === 'grid' ? '목록 보기' : '그리드 보기';
}
$('#viewBtn').addEventListener('click', () => { gridMode = gridMode === 'grid' ? 'list' : 'grid'; localStorage.setItem('keep.grid', gridMode); drawViewBtn(); render(); });

function applyTheme(t) {
  document.documentElement.dataset.theme = t;
  $('#themeBtn').innerHTML = svgStr(t === 'dark' ? 'sun' : 'dark');
  $('#themeBtn').title = t === 'dark' ? '밝은 모드' : '어두운 모드';
}
$('#themeBtn').addEventListener('click', () => { const t = document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark'; localStorage.setItem('keep.theme', t); applyTheme(t); });
$('#emptyTrashBtn').addEventListener('click', async () => {
  if (!confirm('휴지통의 모든 메모를 영구 삭제할까요? (잠긴 문서는 제외됩니다)')) return;
  const r = await api('/api/trash', 'DELETE');
  if (r.skipped_locked) toast(`잠긴 문서 ${r.skipped_locked}개는 남겨 두었습니다. 열어서 삭제하세요.`);
  loadNotes();
});

document.addEventListener('keydown', (e) => {
  if (e.key !== 'Escape') return;
  if (document.querySelector('.dlg-overlay')) return;
  if (document.querySelector('.ck-dropdown__panel-visible, .ck-balloon-panel_visible, .ck-find-and-replace-form')) return;
  if (popupEl) closePopup();
  else if (!labelDialog.hidden) closeLabelDialog();
  else if (!modal.hidden) closeModal();
  else if (composerOpen) closeComposer();
});

/* ================================================================ 설정 */
function openSettings() {
  dialog({
    title: '설정', wide: true, ok: null, cancel: '닫기',
    body: (close) => {
      const root = h('div', { class: 'settings' });
      /* 계정 */
      const cur = h('input', { type: 'password', placeholder: '현재 비밀번호', autocomplete: 'current-password' });
      const np = h('input', { type: 'password', placeholder: '새 비밀번호 (4자 이상)', autocomplete: 'new-password' });
      const pwMsg = h('div', { class: 'dlg-err' });
      root.append(h('h4', { text: `내 계정 — ${me.username}${me.is_admin ? ' (관리자)' : ''}` }), cur, np, pwMsg,
        h('button', { type: 'button', class: 'text-btn', text: '비밀번호 변경', onclick: async () => {
          try { await api('/api/me', 'PUT', { current_password: cur.value, password: np.value }); pwMsg.style.color = 'inherit'; pwMsg.textContent = '변경되었습니다'; cur.value = np.value = ''; }
          catch (e) { pwMsg.style.color = ''; pwMsg.textContent = e.message; }
        } }));
      /* 알림 */
      root.append(h('h4', { text: '알림' }));
      const perm = 'Notification' in window ? Notification.permission : 'unsupported';
      root.append(h('div', { class: 'dlg-text', text: '알림 시간이 되면 이 화면에 알림 카드가 뜨고, 브라우저 알림 권한을 허용하면 데스크톱 알림도 표시됩니다. (브라우저를 닫아 둔 경우에는 아래 알림 주소로 푸시합니다)' }));
      root.append(h('button', { type: 'button', class: 'text-btn', text: perm === 'granted' ? '브라우저 알림: 허용됨' : perm === 'denied' ? '브라우저 알림: 차단됨 (브라우저 설정에서 허용)' : '브라우저 알림 허용', disabled: perm !== 'default' || null,
        onclick: () => Notification.requestPermission().then(() => { close(null); openSettings(); }) }));
      if (me.is_admin || authInfo.user_webhook) {
        const url = h('input', { type: 'text', placeholder: '푸시 알림 주소 (ntfy / Discord / Slack 웹훅)', value: me.notify_url || '' });
        const msg = h('div', { class: 'dlg-err' });
        root.append(url, msg, h('div', { class: 'row' },
          h('button', { type: 'button', class: 'text-btn', text: '저장', onclick: async () => { try { const u = await api('/api/me', 'PUT', { notify_url: url.value }); me = u; msg.style.color = 'inherit'; msg.textContent = '저장되었습니다'; } catch (e) { msg.style.color = ''; msg.textContent = e.message; } } }),
          h('button', { type: 'button', class: 'text-btn', text: '테스트 알림 보내기', onclick: async () => { try { await api('/api/webhook/test', 'POST'); msg.style.color = 'inherit'; msg.textContent = '전송했습니다'; } catch (e) { msg.style.color = ''; msg.textContent = e.message; } } })));
        root.append(h('div', { class: 'dlg-text small', text: '예) ntfy: https://ntfy.sh/내토픽 · Discord/Slack: 채널 웹훅 URL' }));
      } else root.append(h('div', { class: 'dlg-text small', text: authInfo.default_webhook ? '서버에 기본 푸시 알림 주소가 설정되어 있습니다.' : '푸시 알림 주소는 관리자가 설정합니다.' }));
      /* 사용자 관리 */
      if (me.is_admin) {
        root.append(h('h4', { text: '사용자 관리' }));
        const tbl = h('div', { class: 'users' });
        const drawUsers = async () => {
          const users = await api('/api/users');
          tbl.innerHTML = '';
          users.forEach((u) => {
            const adm = h('input', { type: 'checkbox', class: 'cb', title: '관리자' }); adm.checked = u.is_admin;
            adm.addEventListener('change', async () => { try { await api('/api/users/' + u.id, 'PUT', { is_admin: adm.checked }); } catch (e) { toast(e.message); adm.checked = !adm.checked; } });
            tbl.append(h('div', { class: 'urow' }, h('span', { class: 'uname', text: u.username }), h('span', { class: 'ucount', text: `메모 ${u.note_count}` }),
              h('label', { class: 'uadm' }, adm, '관리자'),
              h('button', { type: 'button', class: 'text-btn', text: '비밀번호 재설정', onclick: async () => {
                const r = await dialog({ title: `${u.username} 비밀번호 재설정`, fields: [{ name: 'password', type: 'password', placeholder: '새 비밀번호 (4자 이상)', autocomplete: 'new-password' }], ok: '변경',
                  submit: (v) => api('/api/users/' + u.id, 'PUT', { password: v.password }) });
                if (r) toast('비밀번호를 변경했습니다');
              } }),
              u.id === me.id ? null : h('button', { type: 'button', class: 'text-btn danger', text: '삭제', onclick: async () => {
                if (!confirm(`"${u.username}" 사용자와 모든 메모를 삭제할까요? 되돌릴 수 없습니다.`)) return;
                try { await api('/api/users/' + u.id, 'DELETE'); drawUsers(); } catch (e) { toast(e.message); }
              } })));
          });
        };
        drawUsers();
        const nu = h('input', { type: 'text', placeholder: '새 아이디' }), npw = h('input', { type: 'password', placeholder: '비밀번호', autocomplete: 'new-password' });
        const nadm = h('input', { type: 'checkbox', class: 'cb' });
        const umsg = h('div', { class: 'dlg-err' });
        root.append(tbl, h('div', { class: 'row' }, nu, npw, h('label', { class: 'uadm' }, nadm, '관리자'),
          h('button', { type: 'button', class: 'text-btn', text: '추가', onclick: async () => {
            try { await api('/api/users', 'POST', { username: nu.value, password: npw.value, is_admin: nadm.checked }); nu.value = npw.value = ''; umsg.textContent = ''; drawUsers(); }
            catch (e) { umsg.textContent = e.message; }
          } })), umsg);
        /* 백업 · 복원 */
        root.append(h('h4', { text: '백업 · 복원' }));
        root.append(h('div', { class: 'dlg-text small', text: '모든 사용자·메모(잠긴 문서 포함)·라벨·버전 기록·업로드 이미지를 함께 저장하는 전체 백업입니다. 복원하면 현재 데이터가 백업 시점으로 완전히 대체되며, 복원 직전 상태는 안전 백업으로 자동 보관됩니다. 자동 백업은 24시간마다 만들어지고 최근 7개가 보관됩니다.' }));
        const bkMsg = h('div', { class: 'dlg-err' });
        const bkList = h('div', { class: 'users' });
        const bkSay = (msg, bad) => { bkMsg.style.color = bad ? '' : 'inherit'; bkMsg.textContent = msg || ''; };
        const sizeTxt = (b) => (b >= 1048576 ? (b / 1048576).toFixed(1) + 'MB' : Math.max(1, Math.round(b / 1024)) + 'KB');
        const confirmRestore = (desc) => dialog({
          title: '복원할까요? 되돌릴 수 없습니다', wide: true,
          body: h('p', { class: 'dlg-text', text: `${desc} 현재 모든 데이터(사용자·메모·라벨·이미지)가 대체됩니다. 복원 직전 상태는 자동으로 안전 백업에 남지만, 신중하게 진행하세요.` }),
          fields: [{ name: 'confirm', placeholder: '계속하려면 "복원"이라고 입력' }],
          ok: '복원',
          submit: (v) => { if (v.confirm.trim() !== '복원') throw new Error('확인 문구가 일치하지 않습니다'); return true; },
        });
        const afterRestore = () => { toast('복원 완료. 화면을 새로 고칩니다'); setTimeout(() => location.reload(), 900); };
        const drawBackups = async () => {
          try {
            const list = await api('/api/admin/backups');
            bkList.innerHTML = '';
            if (!list.length) bkList.append(h('div', { class: 'dlg-text small', text: '서버에 보관된 백업이 아직 없습니다.' }));
            list.forEach((b) => {
              bkList.append(h('div', { class: 'urow' },
                h('span', { class: 'uname', text: b.kind === 'auto' ? '자동 백업' : b.kind === 'safety' ? '복원 전 안전 백업' : '백업' }),
                h('span', { class: 'ucount', text: `${fmt(b.mtime)} · ${sizeTxt(b.size)}` }),
                h('button', { type: 'button', class: 'text-btn danger', text: '복원', onclick: async () => {
                  if (!(await confirmRestore(`${fmt(b.mtime)} 서버 백업으로 복원하면`))) return;
                  try { await api('/api/admin/restore/local', 'POST', { name: b.name }); afterRestore(); }
                  catch (e) { bkSay(e.message, true); drawBackups(); }
                } })));
            });
          } catch (e) { bkSay(e.message, true); }
        };
        const bkFile = h('input', { type: 'file', accept: '.zip', style: 'display:none' });
        bkFile.addEventListener('change', async () => {
          const f = bkFile.files && bkFile.files[0];
          bkFile.value = '';
          if (!f) return;
          if (!(await confirmRestore(`업로드한 파일 "${f.name}" (${sizeTxt(f.size)})으로 복원하면`))) return;
          const fd = new FormData();
          fd.append('file', f);
          try { await api('/api/admin/restore', 'POST', fd); afterRestore(); }
          catch (e) { bkSay(e.message, true); }
        });
        root.append(h('div', { class: 'row' },
          h('button', { type: 'button', class: 'text-btn', text: '전체 백업 내려받기', onclick: () => { location.href = '/api/admin/backup'; } }),
          h('button', { type: 'button', class: 'text-btn', text: '백업 파일로 복원', onclick: () => bkFile.click() }),
          h('button', { type: 'button', class: 'text-btn', text: '목록 새로 고침', onclick: drawBackups }), bkFile),
          bkMsg, bkList);
        drawBackups();
        /* 구글 테이크아웃 가져오기 */
        root.append(h('h4', { text: '구글 테이크아웃 가져오기' }));
        root.append(h('div', { class: 'dlg-text small', text: 'takeout.google.com 에서 Keep만 골라 내려받은 zip 을 업로드하면 메모·체크리스트·라벨·이미지가 이 계정에 추가됩니다. 기존 데이터는 그대로 유지되고, 같은 내용이 이미 있으면 중복은 자동으로 건너뜁니다. 분할 파일(-001.zip 등)은 여러 개를 한 번에 선택하세요.' }));
        const tkMsg = h('div', { class: 'dlg-err' });
        const tkSay = (msg, bad) => { tkMsg.style.color = bad ? '' : 'inherit'; tkMsg.textContent = msg || ''; };
        const tkFile = h('input', { type: 'file', accept: '.zip', multiple: true, style: 'display:none' });
        const tkBtn = h('button', { type: 'button', class: 'text-btn', text: '테이크아웃 zip 가져오기' });
        const tkReset = () => { tkFile.value = ''; tkBtn.textContent = '테이크아웃 zip 가져오기'; tkBtn.disabled = false; };
        tkFile.addEventListener('change', () => {
          const n = tkFile.files ? tkFile.files.length : 0;
          tkBtn.textContent = n ? `가져오기 (zip ${n}개 선택됨)` : '테이크아웃 zip 가져오기';
          tkSay(n ? Array.from(tkFile.files).map((f) => f.name).join(', ') : '');
        });
        tkBtn.addEventListener('click', async () => {
          const files = Array.from(tkFile.files || []);
          if (!files.length) { tkFile.click(); return; }
          tkBtn.disabled = true;
          tkSay('가져오는 중...');
          const fd = new FormData();
          files.forEach((f) => fd.append('files', f));
          try {
            const r = await api('/api/admin/import/takeout', 'POST', fd);
            const i = r.imported || {}, s = r.skipped || {};
            tkSay(`가져오기 완료 — 메모 ${i.notes || 0}개 · 라벨 ${i.labels || 0}개 · 이미지 ${i.images || 0}개` +
              ((s.notes || s.duplicates || s.attachments) ? ` (건너뜀: 메모 ${s.notes || 0} · 중복 ${s.duplicates || 0} · 첨부 ${s.attachments || 0})` : ''), false);
            toast('테이크아웃 가져오기 완료');
            tkReset();
            loadLabels && loadLabels(); loadNotes();
          } catch (e) { tkSay(e.message, true); tkBtn.disabled = false; }
        });
        root.append(h('div', { class: 'row' }, tkBtn, tkFile), tkMsg);
      }
      return root;
    },
  });
}
$('#settingsBtn').addEventListener('click', openSettings);

/* ================================================================ 알림(리마인더) */
const shownAlerts = new Set();
function beep() {
  try {
    const c = new (window.AudioContext || window.webkitAudioContext)(); const o = c.createOscillator(); const g = c.createGain();
    o.connect(g); g.connect(c.destination); o.frequency.value = 880; g.gain.value = .06; o.start(); o.stop(c.currentTime + .25);
  } catch (_) { /* 오디오 불가 */ }
}
function showAlert(n) {
  if (shownAlerts.has(n.id)) return;
  shownAlerts.add(n.id);
  const card = h('div', { class: 'alert-card', 'data-id': n.id },
    h('div', { class: 'alert-head' }, ic('bell'), h('strong', { text: n.title || '메모 알림' })),
    h('div', { class: 'alert-body', text: n.locked ? '잠긴 문서입니다' : (n.preview || '') }),
    h('div', { class: 'alert-actions' },
      h('button', { type: 'button', class: 'text-btn', text: '열기', onclick: async () => { dismiss(true); const full = await api('/api/notes/' + n.id); openNote(full); } }),
      h('button', { type: 'button', class: 'text-btn', text: '10분 뒤', onclick: async () => { await api(`/api/notes/${n.id}/reminder/snooze`, 'POST', { minutes: 10 }); dismiss(); loadNotes(); } }),
      h('button', { type: 'button', class: 'primary-btn small', text: '확인', onclick: () => dismiss(true) })));
  async function dismiss(ack) {
    if (ack) { try { await api(`/api/notes/${n.id}/reminder/ack`, 'POST'); } catch (_) { /* ignore */ } }
    card.remove(); shownAlerts.delete(n.id); loadNotes();
  }
  $('#alerts').append(card);
  beep();
  if ('Notification' in window && Notification.permission === 'granted') {
    try { const nt = new Notification('🔔 ' + (n.title || '메모 알림'), { body: n.locked ? '잠긴 문서입니다' : (n.preview || ''), tag: n.id }); nt.onclick = () => { window.focus(); nt.close(); }; } catch (_) { /* ignore */ }
  }
}
async function pollReminders() {
  if (!me || POPUP) return;
  try { (await api('/api/reminders/due')).forEach(showAlert); } catch (_) { /* 로그아웃 상태 등 */ }
}
setInterval(pollReminders, 30000);
document.addEventListener('visibilitychange', () => { if (!document.hidden) pollReminders(); });

/* ================================================================ 로그인 / 초기 설정 / 회원가입 */
let loginMode = 'login';
function drawLogin() {
  const setup = authInfo.setup_needed;
  if (setup) loginMode = 'setup';
  $('#loginTitle').textContent = setup ? '관리자 계정 만들기' : loginMode === 'signup' ? '회원가입' : 'Keep 메모';
  $('#loginHint').textContent = setup ? '처음 실행입니다. 사용할 관리자 계정을 만들어 주세요.' : '';
  $('#loginHint').hidden = !setup;
  $('#loginPw2').hidden = loginMode === 'login';
  $('#loginPw2').required = loginMode !== 'login';
  $('#loginPw').autocomplete = loginMode === 'login' ? 'current-password' : 'new-password';
  $('#loginSubmit').textContent = setup ? '계정 만들기' : loginMode === 'signup' ? '가입하기' : '로그인';
  const sw = $('#loginSwitch');
  sw.hidden = setup || !authInfo.signup;
  sw.textContent = loginMode === 'login' ? '계정이 없으신가요? 회원가입' : '로그인으로 돌아가기';
}
function showLogin() { $('#loginOverlay').hidden = false; drawLogin(); setTimeout(() => $('#loginUser').focus(), 0); }
$('#loginSwitch').addEventListener('click', () => { loginMode = loginMode === 'login' ? 'signup' : 'login'; $('#loginErr').textContent = ''; drawLogin(); });
$('#loginForm').addEventListener('submit', async (e) => {
  e.preventDefault();
  $('#loginErr').textContent = '';
  const username = $('#loginUser').value.trim(), password = $('#loginPw').value;
  if (loginMode !== 'login' && password !== $('#loginPw2').value) { $('#loginErr').textContent = '비밀번호 확인이 일치하지 않습니다'; return; }
  try {
    const path = loginMode === 'setup' ? '/api/setup' : loginMode === 'signup' ? '/api/signup' : '/api/login';
    const r = await fetch(path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ username, password }) });
    const data = await r.json().catch(() => ({}));
    if (!r.ok) throw new Error(data.error || '요청에 실패했습니다');
    location.reload();
  } catch (err) { $('#loginErr').textContent = err.message; }
});
$('#logoutBtn').addEventListener('click', async () => { await fetch('/api/logout', { method: 'POST' }); location.reload(); });

/* ================================================================ boot */
async function start() {
  renderComposer();
  await Promise.all([loadLabels().catch(() => {}), loadNotes(), loadCounts()]);
  highlightNav();
  pollReminders();
  (window.requestIdleCallback || ((f) => setTimeout(f, 1500)))(() => loadCK().catch(() => {}));
}
async function boot() {
  document.querySelectorAll('[data-icon]').forEach((el) => { el.innerHTML = svgStr(el.dataset.icon); });
  applyTheme(localStorage.getItem('keep.theme') || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'));
  drawViewBtn();
  authInfo = await fetch('/api/auth').then((r) => r.json());
  me = authInfo.user;
  if (!authInfo.authed) { showLogin(); return; }
  $('#logoutBtn').title = `로그아웃 (${me.username})`;
  if (POPUP) { loadLabels().catch(() => {}); await bootPopup(); loadCK().catch(() => {}); return; }
  start();
  if (bc) {
    let t;
    bc.onmessage = () => { clearTimeout(t); t = setTimeout(() => { if (!modalSess && !composerOpen) loadNotes(); }, 300); };
  }
}
window.addEventListener('pagehide', () => {
  [modalSess, popupSess].forEach((s) => {
    if (s && s.dirty && s.draft.id) {
      s.ed && s.ed.flush();
      try { fetch('/api/notes/' + s.draft.id, { method: 'PUT', keepalive: true, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload(s.draft)) }); } catch (_) { /* ignore */ }
    }
  });
});
boot();
})();
