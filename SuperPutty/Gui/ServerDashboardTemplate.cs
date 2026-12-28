/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

#nullable enable

namespace SuperPutty.Gui
{
    /// <summary>
    /// Performance-first, 100% offline HTML5 + SVG + HiDPI Canvas observability dashboard.
    /// Zero DOM teardown on refresh (eliminates CLS layout shifts & scroll-to-top jumps),
    /// signature-cached Canvas redraws, ResizeObserver sizing, CSS containment, and full
    /// Soft Light / Modern Dark / Slate Blue / System theme compliance.
    /// </summary>
    internal static class ServerDashboardTemplate
    {
        public const string Html = @"<!doctype html>
<html lang='en'>
<head>
<meta charset='utf-8'>
<meta name='viewport' content='width=device-width,initial-scale=1'>
<style>
  :root {
    --bg: #0f131a;
    --surface: #161b25;
    --surface-2: #1c2330;
    --surface-hover: #212a3a;
    --header-bg: #161b25;
    --header-text: #f1f5f9;
    --header-muted: #94a3b8;
    --border: rgba(148,163,184,0.16);
    --border-strong: rgba(56,189,248,0.5);
    --text: #f1f5f9;
    --text-2: #cbd5e1;
    --muted: #8b9ab0;
    --accent: #3b82f6;
    --cpu: #38bdf8;
    --ram: #a78bfa;
    --disk: #34d399;
    --rx: #10b981;
    --tx: #60a5fa;
    --ok: #10b981;
    --warn: #f59e0b;
    --crit: #ef4444;
    --off: #64748b;
    --tt-bg: rgba(15,23,42,0.96);
    --tt-text: #f8fafc;
    --tt-muted: #94a3b8;
    --grid-line: rgba(148,163,184,0.14);
    --axis-text: #7c8ca3;
    --track: rgba(148,163,184,0.18);
    --shadow: 0 2px 10px rgba(0,0,0,0.22);
    --badge-bg-alpha: 24;
  }
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body {
    height: 100%;
    background: var(--bg);
    color: var(--text);
    font-family: 'Segoe UI Variable Text', 'Segoe UI', system-ui, -apple-system, sans-serif;
    font-size: 13px;
    overflow-x: hidden;
    overflow-anchor: none;
    -webkit-font-smoothing: antialiased;
    user-select: none;
  }
  .mono { font-family: 'Cascadia Mono', Consolas, ui-monospace, monospace; font-variant-numeric: tabular-nums; }
  .shell { padding: 14px 18px 24px; max-width: 1920px; margin: 0 auto; }

  /* Header strip — adapts cleanly to SlateBlue dark chrome header */
  .topbar {
    display: flex; align-items: center; justify-content: space-between;
    gap: 12px; margin-bottom: 12px;
    background: var(--header-bg);
    color: var(--header-text);
    border: 1px solid var(--border);
    border-radius: 10px;
    padding: 10px 14px;
    height: 54px;
    contain: layout style paint;
  }
  .brand { display: flex; align-items: center; gap: 10px; min-width: 0; }
  .brand-icon {
    width: 32px; height: 32px; border-radius: 8px; flex-shrink: 0;
    background: rgba(59,130,246,0.16);
    border: 1px solid rgba(59,130,246,0.35);
    display: grid; place-items: center; color: var(--accent);
  }
  .brand h1 { font-size: 15px; font-weight: 700; letter-spacing: -0.01em; color: var(--header-text); white-space: nowrap; }
  .brand-sub { font-size: 11px; color: var(--header-muted); display: flex; align-items: center; gap: 6px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .pulse-dot { width: 7px; height: 7px; border-radius: 50%; background: var(--ok); flex-shrink: 0; }
  .pulse-dot.paused { background: var(--warn); }

  /* KPI Strip — fixed heights eliminate layout shift */
  .kpi-grid {
    display: grid;
    grid-template-columns: repeat(5, minmax(160px, 1fr));
    gap: 10px;
    margin-bottom: 12px;
  }
  @media (max-width: 1080px) { .kpi-grid { grid-template-columns: repeat(3, 1fr); } }
  @media (max-width: 700px) { .kpi-grid { grid-template-columns: repeat(2, 1fr); } }
  .kpi {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: 10px;
    padding: 10px 13px;
    height: 82px;
    display: flex; align-items: center; justify-content: space-between; gap: 8px;
    box-shadow: var(--shadow);
    position: relative; overflow: hidden;
    contain: layout style paint;
  }
  .kpi-top-bar { position: absolute; left: 0; right: 0; top: 0; height: 2px; background: var(--accent); opacity: 0.75; }
  .kpi-body { min-width: 0; flex: 1; }
  .kpi-label { font-size: 9.5px; font-weight: 700; letter-spacing: 0.08em; text-transform: uppercase; color: var(--muted); white-space: nowrap; }
  .kpi-val { font-size: 21px; font-weight: 700; line-height: 1.2; margin-top: 2px; font-variant-numeric: tabular-nums; white-space: nowrap; }
  .kpi-sub { font-size: 10.5px; color: var(--muted); margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .kpi-bar { height: 7px; border-radius: 99px; background: var(--surface-2); overflow: hidden; display: flex; margin: 9px 0 6px; width: 100%; }
  .kpi-bar > span { height: 100%; transition: width 0.25s ease; }

  /* Toolbar */
  .toolbar {
    display: flex; align-items: center; justify-content: space-between;
    gap: 8px; flex-wrap: wrap;
    background: var(--surface); border: 1px solid var(--border);
    border-radius: 10px; padding: 7px 11px; margin-bottom: 12px;
    contain: layout style paint;
  }
  .tb-group { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
  .pill {
    appearance: none; border: 1px solid var(--border); background: var(--surface-2);
    color: var(--text-2); font-size: 11px; font-weight: 600;
    padding: 4px 10px; border-radius: 99px; cursor: pointer;
    display: inline-flex; align-items: center; gap: 5px;
    transition: background-color 0.14s ease, border-color 0.14s ease, color 0.14s ease;
  }
  .pill:hover { border-color: var(--border-strong); color: var(--text); }
  .pill.active { background: var(--pill-c, var(--accent)); border-color: var(--pill-c, var(--accent)); color: #fff; }
  .pill .cnt { font-size: 10px; opacity: 0.9; background: rgba(128,128,128,0.22); padding: 0 5px; border-radius: 99px; min-width: 18px; text-align: center; font-variant-numeric: tabular-nums; }
  .search {
    background: var(--surface-2); border: 1px solid var(--border); color: var(--text);
    border-radius: 7px; padding: 4px 10px; font-size: 11.5px; width: 185px; outline: none;
  }
  .search:focus { border-color: var(--accent); }
  .search::placeholder { color: var(--muted); }
  select.ctrl {
    background: var(--surface-2); border: 1px solid var(--border); color: var(--text);
    border-radius: 7px; padding: 4px 8px; font-size: 11.5px; outline: none; cursor: pointer;
  }
  .btn {
    appearance: none; background: var(--surface-2); border: 1px solid var(--border);
    color: var(--text); border-radius: 7px; padding: 4px 10px; font-size: 11.5px; font-weight: 600;
    cursor: pointer; transition: background-color 0.14s ease, border-color 0.14s ease;
  }
  .btn:hover { background: var(--surface-hover); border-color: var(--border-strong); }
  .btn.active-warn { border-color: var(--warn); color: var(--warn); }

  /* Card Grid — fixed card height + CSS containment stops layout shifts completely */
  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(470px, 1fr));
    gap: 12px;
  }
  @media (max-width: 540px) { .grid { grid-template-columns: 1fr; } }

  .card {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: 12px;
    padding: 13px 16px 11px;
    height: 292px;
    box-shadow: var(--shadow);
    position: relative; overflow: hidden;
    display: flex; flex-direction: column;
    transition: border-color 0.15s ease;
    cursor: pointer;
    contain: layout style paint;
  }
  .card:hover { border-color: var(--border-strong); }
  .card-stripe { position: absolute; left: 0; top: 0; bottom: 0; width: 4px; background: var(--off); }
  .card-head {
    display: flex; align-items: flex-start; justify-content: space-between; gap: 10px;
    padding-bottom: 9px; border-bottom: 1px solid var(--border);
    height: 49px; flex-shrink: 0;
  }
  .card-title { font-size: 14px; font-weight: 700; color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; line-height: 18px; }
  .card-sub { font-size: 11px; color: var(--muted); margin-top: 2px; height: 16px; line-height: 16px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .card-sub.err { color: var(--crit); }
  .badges { display: flex; align-items: center; gap: 6px; flex-shrink: 0; }
  .env-badge { font-size: 9.5px; font-weight: 800; letter-spacing: 0.05em; padding: 2px 7px; border-radius: 4px; color: #fff; text-transform: uppercase; }
  .status-pill {
    font-size: 9.5px; font-weight: 800; letter-spacing: 0.05em; padding: 2px 8px;
    border-radius: 99px; display: inline-flex; align-items: center; gap: 4px;
    border: 1px solid currentColor; text-transform: uppercase; white-space: nowrap;
  }
  .status-pill .sdot { width: 5px; height: 5px; border-radius: 50%; background: currentColor; }

  .metrics-top { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; margin-top: 10px; height: 92px; flex-shrink: 0; }
  .gauge-box {
    background: var(--surface-2); border: 1px solid var(--border); border-radius: 9px;
    padding: 6px 6px 5px; display: flex; flex-direction: column; align-items: center; justify-content: space-between;
  }
  .gauge-title { font-size: 9px; font-weight: 700; letter-spacing: 0.08em; color: var(--muted); text-transform: uppercase; }
  .gauge-wrap { position: relative; width: 58px; height: 50px; display: grid; place-items: center; }
  .gauge-wrap svg { width: 58px; height: 58px; display: block; }
  .gauge-val { position: absolute; inset: 0; display: flex; align-items: center; justify-content: center; padding-top: 2px; font-size: 13px; font-weight: 800; color: var(--text); font-variant-numeric: tabular-nums; }
  .gauge-sub { font-size: 9.5px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 100%; height: 13px; }

  .charts-row { display: grid; grid-template-columns: 1.3fr 1fr; gap: 8px; margin-top: 9px; height: 92px; flex-shrink: 0; }
  .chart-box { background: var(--surface-2); border: 1px solid var(--border); border-radius: 9px; padding: 5px 8px 4px; display: flex; flex-direction: column; overflow: hidden; }
  .chart-head { display: flex; align-items: center; justify-content: space-between; gap: 6px; height: 15px; flex-shrink: 0; }
  .chart-title { font-size: 9px; font-weight: 700; letter-spacing: 0.06em; color: var(--muted); text-transform: uppercase; white-space: nowrap; }
  .legend { display: flex; align-items: center; gap: 8px; font-size: 9.5px; font-weight: 700; font-variant-numeric: tabular-nums; white-space: nowrap; }
  canvas.spark { width: 100%; height: 66px; display: block; cursor: crosshair; flex-shrink: 0; }

  .card-foot {
    display: flex; align-items: center; justify-content: space-between; gap: 8px;
    margin-top: auto; padding-top: 8px; border-top: 1px solid var(--border);
    height: 31px; flex-shrink: 0;
  }
  .foot-meta { font-size: 10px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; min-width: 0; }
  .actions { display: flex; gap: 4px; flex-shrink: 0; }
  .act {
    appearance: none; background: var(--surface-2); border: 1px solid var(--border);
    color: var(--text-2); border-radius: 5px; padding: 2px 8px; font-size: 10px; font-weight: 600;
    cursor: pointer; transition: background-color 0.12s ease, color 0.12s ease;
  }
  .act:hover { background: var(--accent); border-color: var(--accent); color: #fff; }

  #tooltip {
    position: fixed; pointer-events: none; z-index: 9999; display: none;
    background: var(--tt-bg); color: var(--tt-text);
    border: 1px solid var(--border); border-radius: 7px;
    padding: 6px 9px; font-size: 10.5px; line-height: 1.4;
    box-shadow: 0 6px 18px rgba(0,0,0,0.32);
    min-width: 132px;
  }
  #tooltip .tt-time { font-size: 9.5px; color: var(--tt-muted); margin-bottom: 2px; border-bottom: 1px solid var(--border); padding-bottom: 2px; }
  #tooltip .tt-row { display: flex; justify-content: space-between; gap: 10px; font-variant-numeric: tabular-nums; }

  .empty {
    background: var(--surface); border: 1px dashed var(--border); border-radius: 12px;
    padding: 48px 24px; text-align: center; color: var(--muted); margin-top: 8px;
  }
  .empty h2 { color: var(--text); font-size: 15px; margin-bottom: 6px; }
  .empty p { max-width: 500px; margin: 0 auto; line-height: 1.5; font-size: 12px; }
</style>
</head>
<body>
<div class='shell'>
  <div class='topbar'>
    <div class='brand'>
      <div class='brand-icon'>
        <svg width='16' height='16' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='2.2' stroke-linecap='round' stroke-linejoin='round'>
          <polyline points='22 12 18 12 15 21 9 3 6 12 2 12'></polyline>
        </svg>
      </div>
      <div style='min-width:0'>
        <h1>Infrastructure Dashboard</h1>
        <div class='brand-sub'><span id='pulseDot' class='pulse-dot'></span><span id='liveSub'>Real-time SSH telemetry • Waiting for hosts</span></div>
      </div>
    </div>
    <span id='lastUpdated' class='mono' style='font-size:10.5px;color:var(--header-muted);white-space:nowrap'>Updated --</span>
  </div>

  <div class='kpi-grid' id='kpiGrid'></div>

  <div class='toolbar'>
    <div class='tb-group' id='filterGroup'>
      <button class='pill active' data-filter='all'>All <span class='cnt' id='cntAll'>0</span></button>
      <button class='pill' data-filter='healthy' style='--pill-c:#10b981'>Healthy <span class='cnt' id='cntOk'>0</span></button>
      <button class='pill' data-filter='warning' style='--pill-c:#f59e0b'>Warning <span class='cnt' id='cntWarn'>0</span></button>
      <button class='pill' data-filter='critical' style='--pill-c:#ef4444'>Critical <span class='cnt' id='cntCrit'>0</span></button>
      <button class='pill' data-filter='offline' style='--pill-c:#64748b'>Offline <span class='cnt' id='cntOff'>0</span></button>
      <input class='search' id='searchInput' type='text' placeholder='Filter host, endpoint, env...' />
    </div>
    <div class='tb-group'>
      <select class='ctrl' id='sortSelect'>
        <option value='health'>Sort: Health</option>
        <option value='name'>Sort: Name</option>
        <option value='cpu'>Sort: CPU %</option>
        <option value='ram'>Sort: RAM %</option>
        <option value='disk'>Sort: Disk %</option>
      </select>
      <button class='btn' id='btnPause'>Pause</button>
      <button class='btn' id='btnRefresh'>Refresh</button>
      <select class='ctrl' id='intervalSelect'>
        <option value='5'>5s</option>
        <option value='10'>10s</option>
        <option value='15' selected>15s</option>
        <option value='30'>30s</option>
        <option value='60'>60s</option>
      </select>
    </div>
  </div>

  <div id='gridRoot'></div>
</div>
<div id='tooltip'></div>

<script>
(function() {
  const DEFAULT_COLORS = { cpu: '#38bdf8', ram: '#a78bfa', disk: '#34d399', rx: '#10b981', tx: '#60a5fa', ok: '#10b981', warn: '#f59e0b', crit: '#ef4444', off: '#64748b' };
  let state = { servers: [], paused: false, intervalSeconds: 15, isDark: true, themeSig: '', colors: Object.assign({}, DEFAULT_COLORS) };
  let activeFilter = 'all';
  let searchTerm = '';
  let sortBy = 'health';
  let rafPending = false;
  let kpiRefs = null;
  let gridEl = null;
  let emptyEl = null;
  const cardRegistry = new Map();
  const hoverState = new Map();
  const tt = document.getElementById('tooltip');

  const post = msg => { try { window.chrome.webview.postMessage(msg); } catch (e) {} };
  const el = (tag, cls, text) => {
    const n = document.createElement(tag);
    if (cls) n.className = cls;
    if (text !== undefined && text !== null) n.textContent = String(text);
    return n;
  };

  const resizeObserver = typeof ResizeObserver !== 'undefined' ? new ResizeObserver(entries => {
    for (const ent of entries) {
      const cv = ent.target;
      cv._w = Math.max(100, Math.round(ent.contentRect.width));
      cv._h = Math.max(54, Math.round(ent.contentRect.height));
      if (cv._redraw) cv._redraw();
    }
  }) : null;

  function applyTheme(t) {
    if (!t) return;
    const sig = t.sig || (t.bg + '|' + t.surface + '|' + t.accent + '|' + t.cpu);
    if (sig === state.themeSig) return false;
    state.themeSig = sig;
    state.isDark = !!t.isDark;
    const r = document.documentElement.style;
    r.setProperty('--bg', t.bg);
    r.setProperty('--surface', t.surface);
    r.setProperty('--surface-2', t.surfaceAlt);
    r.setProperty('--surface-hover', t.hover);
    r.setProperty('--header-bg', t.headerBg || t.surface);
    r.setProperty('--header-text', t.headerText || t.text);
    r.setProperty('--header-muted', t.headerMuted || t.muted);
    r.setProperty('--border', t.border);
    r.setProperty('--border-strong', t.borderStrong || t.accent);
    r.setProperty('--text', t.text);
    r.setProperty('--text-2', t.textSecondary);
    r.setProperty('--muted', t.muted);
    r.setProperty('--accent', t.accent);
    r.setProperty('--cpu', t.cpu || DEFAULT_COLORS.cpu);
    r.setProperty('--ram', t.ram || DEFAULT_COLORS.ram);
    r.setProperty('--disk', t.disk || DEFAULT_COLORS.disk);
    r.setProperty('--rx', t.rx || DEFAULT_COLORS.rx);
    r.setProperty('--tx', t.tx || DEFAULT_COLORS.tx);
    r.setProperty('--ok', t.ok || '#10b981');
    r.setProperty('--warn', t.warn || '#f59e0b');
    r.setProperty('--crit', t.crit || '#ef4444');
    r.setProperty('--off', t.off || '#64748b');
    r.setProperty('--tt-bg', t.isDark ? 'rgba(15,23,42,0.96)' : 'rgba(255,255,255,0.98)');
    r.setProperty('--tt-text', t.isDark ? '#f8fafc' : '#0f172a');
    r.setProperty('--tt-muted', t.isDark ? '#94a3b8' : '#64748b');
    r.setProperty('--grid-line', t.isDark ? 'rgba(148,163,184,0.14)' : 'rgba(15,23,42,0.09)');
    r.setProperty('--axis-text', t.isDark ? '#7c8ca3' : '#64748b');
    r.setProperty('--track', t.isDark ? 'rgba(148,163,184,0.18)' : 'rgba(15,23,42,0.11)');
    r.setProperty('--shadow', t.isDark ? '0 2px 10px rgba(0,0,0,0.28)' : '0 2px 8px rgba(15,23,42,0.06)');
    state.colors = {
      cpu: t.cpu || DEFAULT_COLORS.cpu,
      ram: t.ram || DEFAULT_COLORS.ram,
      disk: t.disk || DEFAULT_COLORS.disk,
      rx: t.rx || DEFAULT_COLORS.rx,
      tx: t.tx || DEFAULT_COLORS.tx,
      ok: t.ok || '#10b981',
      warn: t.warn || '#f59e0b',
      crit: t.crit || '#ef4444',
      off: t.off || '#64748b'
    };
    return true;
  }

  function healthColor(h) {
    if (h === 'Healthy') return state.colors.ok;
    if (h === 'Warning') return state.colors.warn;
    if (h === 'Critical') return state.colors.crit;
    return state.colors.off;
  }

  function metricColor(v, warn, crit, base) {
    if (v === null || v === undefined) return state.colors.off;
    if (v > crit) return state.colors.crit;
    if (v >= warn) return state.colors.warn;
    return base;
  }

  function envBg(env) {
    const e = (env || '').toUpperCase();
    if (e === 'PROD') return '#dc2626';
    if (e === 'STAGING') return '#d97706';
    return '#059669';
  }

  function createArcSvg(size) {
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    svg.setAttribute('viewBox', '0 0 80 80');
    svg.style.width = size + 'px';
    svg.style.height = size + 'px';
    const r = 30, circ = 2 * Math.PI * r, arcLen = circ * 0.75;
    const track = document.createElementNS(ns, 'circle');
    track.setAttribute('cx', '40'); track.setAttribute('cy', '40'); track.setAttribute('r', String(r));
    track.setAttribute('fill', 'none'); track.setAttribute('stroke-width', '8'); track.setAttribute('stroke-linecap', 'round');
    track.setAttribute('stroke-dasharray', arcLen + ' ' + circ);
    track.setAttribute('transform', 'rotate(135 40 40)');
    const valArc = document.createElementNS(ns, 'circle');
    valArc.setAttribute('cx', '40'); valArc.setAttribute('cy', '40'); valArc.setAttribute('r', String(r));
    valArc.setAttribute('fill', 'none'); valArc.setAttribute('stroke-width', '8'); valArc.setAttribute('stroke-linecap', 'round');
    valArc.setAttribute('stroke-dasharray', '0 ' + circ);
    valArc.setAttribute('transform', 'rotate(135 40 40)');
    valArc.style.transition = 'stroke-dasharray 0.35s ease, stroke 0.2s ease';
    svg.appendChild(track); svg.appendChild(valArc);
    return { svg, track, valArc, circ, arcLen };
  }

  function updateArc(a, pct, color) {
    a.track.setAttribute('stroke', state.isDark ? 'rgba(148,163,184,0.18)' : 'rgba(15,23,42,0.11)');
    const norm = (pct !== null && pct !== undefined) ? Math.max(0, Math.min(100, pct)) / 100 : 0;
    a.valArc.setAttribute('stroke', color);
    a.valArc.setAttribute('stroke-dasharray', (a.arcLen * norm) + ' ' + a.circ);
  }

  function ensureKpis() {
    if (kpiRefs) return kpiRefs;
    const host = document.getElementById('kpiGrid');
    const makeTile = (label, withArc) => {
      const tile = el('div', 'kpi');
      const topBar = el('div', 'kpi-top-bar');
      const body = el('div', 'kpi-body');
      body.appendChild(el('div', 'kpi-label', label));
      const val = el('div', 'kpi-val', '--');
      const sub = el('div', 'kpi-sub', '--');
      body.appendChild(val); body.appendChild(sub);
      tile.appendChild(topBar); tile.appendChild(body);
      let arc = null;
      if (withArc) { arc = createArcSvg(46); tile.appendChild(arc.svg); }
      host.appendChild(tile);
      return { tile, topBar, body, val, sub, arc };
    };

    const kHosts = makeTile('Monitored Hosts', false);
    const kHealth = el('div', 'kpi');
    const khBar = el('div', 'kpi-top-bar');
    const khBody = el('div', 'kpi-body');
    khBody.appendChild(el('div', 'kpi-label', 'Fleet Health'));
    const segBar = el('div', 'kpi-bar');
    const sOk = el('span'), sWarn = el('span'), sCrit = el('span'), sOff = el('span');
    segBar.appendChild(sOk); segBar.appendChild(sWarn); segBar.appendChild(sCrit); segBar.appendChild(sOff);
    const khSub = el('div', 'kpi-sub', '0 ok • 0 warn • 0 crit • 0 off');
    khBody.appendChild(segBar); khBody.appendChild(khSub);
    kHealth.appendChild(khBar); kHealth.appendChild(khBody);
    host.appendChild(kHealth);

    const kCpu = makeTile('Average CPU', true);
    const kRam = makeTile('Average Memory', true);
    const kNet = makeTile('Network I/O', false);
    kNet.val.style.fontSize = '15px';
    kNet.val.style.display = 'flex';
    kNet.val.style.gap = '10px';
    kNet.val.style.marginTop = '6px';
    kNet.val.textContent = '';
    const netRx = el('span', 'mono', '↓ 0.0');
    const netTx = el('span', 'mono', '↑ 0.0');
    kNet.val.appendChild(netRx); kNet.val.appendChild(netTx);
    kNet.sub.textContent = 'KB/s aggregate throughput';

    kpiRefs = { kHosts, kHealth: { bar: khBar, sOk, sWarn, sCrit, sOff, sub: khSub }, kCpu, kRam, kNet: { bar: kNet.topBar, rx: netRx, tx: netTx } };
    return kpiRefs;
  }

  function renderKpis(servers) {
    const k = ensureKpis();
    const total = servers.length;
    const online = servers.filter(s => s.isConnected).length;
    const offline = total - online;
    const ok = servers.filter(s => s.health === 'Healthy').length;
    const warn = servers.filter(s => s.health === 'Warning').length;
    const crit = servers.filter(s => s.health === 'Critical').length;
    const off = servers.filter(s => s.health === 'Offline').length;

    document.getElementById('cntAll').textContent = String(total);
    document.getElementById('cntOk').textContent = String(ok);
    document.getElementById('cntWarn').textContent = String(warn);
    document.getElementById('cntCrit').textContent = String(crit);
    document.getElementById('cntOff').textContent = String(off);

    document.getElementById('pulseDot').className = state.paused ? 'pulse-dot paused' : 'pulse-dot';
    document.getElementById('liveSub').textContent = state.paused
      ? 'Polling paused • ' + online + ' online, ' + offline + ' offline'
      : 'Live telemetry • ' + online + ' online' + (offline > 0 ? ', ' + offline + ' offline' : '');
    document.getElementById('lastUpdated').textContent = 'Updated ' + new Date().toLocaleTimeString();

    k.kHosts.topBar.style.background = online > 0 ? state.colors.ok : state.colors.off;
    k.kHosts.val.textContent = String(total);
    k.kHosts.sub.textContent = online + ' online • ' + offline + ' offline';
    k.kHosts.sub.style.color = offline > 0 ? state.colors.warn : state.colors.ok;

    k.kHealth.bar.style.background = crit > 0 ? state.colors.crit : (warn > 0 ? state.colors.warn : state.colors.ok);
    const pct = n => total > 0 ? (n * 100 / total) + '%' : '0%';
    k.kHealth.sOk.style.width = pct(ok); k.kHealth.sOk.style.background = state.colors.ok;
    k.kHealth.sWarn.style.width = pct(warn); k.kHealth.sWarn.style.background = state.colors.warn;
    k.kHealth.sCrit.style.width = pct(crit); k.kHealth.sCrit.style.background = state.colors.crit;
    k.kHealth.sOff.style.width = pct(off); k.kHealth.sOff.style.background = state.colors.off;
    k.kHealth.sub.textContent = ok + ' ok • ' + warn + ' warn • ' + crit + ' crit • ' + off + ' off';

    const cpus = servers.filter(s => s.isConnected && s.latest && s.latest.cpu !== null).map(s => s.latest.cpu);
    const rams = servers.filter(s => s.isConnected && s.latest && s.latest.ram !== null).map(s => s.latest.ram);
    const avgCpu = cpus.length ? cpus.reduce((a,b)=>a+b,0) / cpus.length : null;
    const avgRam = rams.length ? rams.reduce((a,b)=>a+b,0) / rams.length : null;
    const cpuC = metricColor(avgCpu, 70, 90, state.colors.cpu);
    const ramC = metricColor(avgRam, 75, 90, state.colors.ram);

    k.kCpu.topBar.style.background = cpuC;
    k.kCpu.val.textContent = avgCpu !== null ? avgCpu.toFixed(1) + '%' : '--';
    k.kCpu.sub.textContent = cpus.length ? cpus.length + ' active host(s)' : 'warming up';
    updateArc(k.kCpu.arc, avgCpu, cpuC);

    const ramUsedGb = servers.filter(s => s.isConnected && s.latest).reduce((a,s)=>a+(s.latest.memUsed || 0), 0) / 1073741824;
    const ramTotGb = servers.filter(s => s.isConnected && s.latest).reduce((a,s)=>a+(s.latest.memTotal || 0), 0) / 1073741824;
    k.kRam.topBar.style.background = ramC;
    k.kRam.val.textContent = avgRam !== null ? avgRam.toFixed(1) + '%' : '--';
    k.kRam.sub.textContent = ramTotGb > 0 ? ramUsedGb.toFixed(1) + ' / ' + ramTotGb.toFixed(1) + ' GB' : 'no samples';
    updateArc(k.kRam.arc, avgRam, ramC);

    const totalRx = servers.filter(s => s.isConnected && s.latest).reduce((a,s)=>a+(s.latest.rx || 0), 0);
    const totalTx = servers.filter(s => s.isConnected && s.latest).reduce((a,s)=>a+(s.latest.tx || 0), 0);
    k.kNet.bar.style.background = state.colors.rx;
    k.kNet.rx.textContent = '↓ ' + totalRx.toFixed(1);
    k.kNet.rx.style.color = state.colors.rx;
    k.kNet.tx.textContent = '↑ ' + totalTx.toFixed(1);
    k.kNet.tx.style.color = state.colors.tx;
  }

  function makeGaugeRef(title) {
    const box = el('div', 'gauge-box');
    box.appendChild(el('div', 'gauge-title', title));
    const wrap = el('div', 'gauge-wrap');
    const arc = createArcSvg(56);
    wrap.appendChild(arc.svg);
    const valEl = el('div', 'gauge-val mono', '--');
    wrap.appendChild(valEl);
    box.appendChild(wrap);
    const subEl = el('div', 'gauge-sub mono', '--');
    box.appendChild(subEl);
    return { box, arc, valEl, subEl };
  }

  function drawChart(canvas, history, keyA, colA, keyB, colB, autoScale, hoverIdx) {
    const dpr = Math.min(2, window.devicePixelRatio || 1);
    const w = canvas._w || Math.max(120, canvas.clientWidth || 200);
    const h = canvas._h || 66;
    const tw = Math.round(w * dpr), th = Math.round(h * dpr);
    if (canvas.width !== tw || canvas.height !== th) { canvas.width = tw; canvas.height = th; }
    const ctx = canvas.getContext('2d');
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, w, h);

    const padL = 30, padR = 6, padT = 5, padB = 7;
    const pw = Math.max(10, w - padL - padR);
    const ph = Math.max(10, h - padT - padB);

    let maxY = 100;
    if (autoScale) {
      let peak = 0;
      for (let i = 0; i < history.length; i++) {
        const s = history[i];
        if (s[keyA] > peak) peak = s[keyA];
        if (s[keyB] > peak) peak = s[keyB];
      }
      maxY = peak <= 1 ? 10 : Math.ceil(peak * 1.25);
    }

    ctx.strokeStyle = state.isDark ? 'rgba(148,163,184,0.14)' : 'rgba(15,23,42,0.09)';
    ctx.fillStyle = state.isDark ? '#7c8ca3' : '#64748b';
    ctx.font = '9px Cascadia Mono, Consolas, monospace';
    ctx.lineWidth = 1;
    ctx.setLineDash([2, 3]);
    for (let i = 0; i <= 2; i++) {
      const y = padT + ph * (i / 2);
      ctx.beginPath(); ctx.moveTo(padL, y); ctx.lineTo(w - padR, y); ctx.stroke();
      const val = Math.round(maxY * (1 - i / 2));
      ctx.fillText(autoScale ? String(val) : val + '%', 2, y + 3);
    }
    ctx.setLineDash([]);

    const span = Math.max(1, history.length - 1);
    const plot = (key, col) => {
      const pts = [];
      for (let i = 0; i < history.length; i++) {
        const v = history[i][key];
        if (v === null || v === undefined) continue;
        pts.push({ x: padL + (i / span) * pw, y: padT + ph - Math.max(0, Math.min(1, v / maxY)) * ph });
      }
      if (!pts.length) return;
      if (pts.length === 1) {
        ctx.fillStyle = col; ctx.beginPath(); ctx.arc(pts[0].x, pts[0].y, 2.5, 0, Math.PI * 2); ctx.fill();
        return;
      }
      const last = pts[pts.length - 1];
      ctx.beginPath();
      ctx.moveTo(pts[0].x, pts[0].y);
      for (let i = 1; i < pts.length; i++) ctx.lineTo(pts[i].x, pts[i].y);
      ctx.lineTo(last.x, padT + ph);
      ctx.lineTo(pts[0].x, padT + ph);
      ctx.closePath();
      ctx.fillStyle = col + (state.isDark ? '24' : '1d');
      ctx.fill();

      ctx.beginPath();
      ctx.moveTo(pts[0].x, pts[0].y);
      for (let i = 1; i < pts.length; i++) ctx.lineTo(pts[i].x, pts[i].y);
      ctx.strokeStyle = col; ctx.lineWidth = 1.75; ctx.lineJoin = 'round'; ctx.stroke();

      ctx.fillStyle = col; ctx.beginPath(); ctx.arc(last.x, last.y, 2.4, 0, Math.PI * 2); ctx.fill();
    };

    plot(keyA, colA);
    plot(keyB, colB);

    if (hoverIdx !== null && hoverIdx !== undefined && hoverIdx >= 0 && hoverIdx < history.length) {
      const cx = padL + (hoverIdx / span) * pw;
      ctx.strokeStyle = state.isDark ? 'rgba(248,250,252,0.4)' : 'rgba(15,23,42,0.35)';
      ctx.lineWidth = 1;
      ctx.beginPath(); ctx.moveTo(cx, padT); ctx.lineTo(cx, padT + ph); ctx.stroke();
      const sample = history[hoverIdx];
      [[keyA, colA], [keyB, colB]].forEach(([k, c]) => {
        if (sample[k] !== null && sample[k] !== undefined) {
          const cy = padT + ph - Math.max(0, Math.min(1, sample[k] / maxY)) * ph;
          ctx.fillStyle = c; ctx.beginPath(); ctx.arc(cx, cy, 3, 0, Math.PI * 2); ctx.fill();
        }
      });
    }
  }

  function showTooltip(ev, sample, name, labelA, keyA, colA, labelB, keyB, colB, suffix) {
    tt.textContent = '';
    tt.appendChild(el('div', 'tt-time mono', name + ' • ' + (sample.t || '')));
    [[labelA, sample[keyA], colA], [labelB, sample[keyB], colB]].forEach(([lbl, val, col]) => {
      const row = el('div', 'tt-row');
      const l = el('span', '', lbl); l.style.color = col; l.style.fontWeight = '700';
      row.appendChild(l);
      row.appendChild(el('span', 'mono', val !== null && val !== undefined ? val.toFixed(1) + suffix : '--'));
      tt.appendChild(row);
    });
    tt.style.display = 'block';
    tt.style.left = Math.min(window.innerWidth - 170, ev.clientX + 12) + 'px';
    tt.style.top = Math.min(window.innerHeight - 80, ev.clientY - 12) + 'px';
  }

  function bindChartHover(canvas, key, chartId, sRef, labelA, keyA, getColA, labelB, keyB, getColB, autoScale, suffix) {
    canvas._redraw = () => {
      const s = sRef.current;
      if (s) drawChart(canvas, s.history || [], keyA, getColA(), keyB, getColB(), autoScale, hoverState.get(key + ':' + chartId));
    };
    if (resizeObserver) resizeObserver.observe(canvas);
    canvas.addEventListener('mousemove', ev => {
      const s = sRef.current;
      if (!s || !s.history || !s.history.length) return;
      const rect = canvas.getBoundingClientRect();
      const frac = Math.max(0, Math.min(1, (ev.clientX - rect.left - 30) / Math.max(1, rect.width - 36)));
      const idx = Math.round(frac * Math.max(0, s.history.length - 1));
      hoverState.set(key + ':' + chartId, idx);
      drawChart(canvas, s.history, keyA, getColA(), keyB, getColB(), autoScale, idx);
      showTooltip(ev, s.history[idx], s.name, labelA, keyA, getColA(), labelB, keyB, getColB(), suffix);
    });
    canvas.addEventListener('mouseleave', () => {
      hoverState.delete(key + ':' + chartId);
      tt.style.display = 'none';
      const s = sRef.current;
      if (s) drawChart(canvas, s.history || [], keyA, getColA(), keyB, getColB(), autoScale, null);
    });
  }

  function buildCard(s) {
    const ref = { current: s };
    const card = el('div', 'card');
    card.addEventListener('click', ev => {
      if (ev.target.closest('button') || ev.target.closest('canvas')) return;
      post({ type: 'action', action: 'focus', key: ref.current.key });
    });

    const stripe = el('div', 'card-stripe');
    card.appendChild(stripe);

    const head = el('div', 'card-head');
    const hl = el('div'); hl.style.minWidth = '0'; hl.style.flex = '1';
    const title = el('div', 'card-title');
    const sub = el('div', 'card-sub');
    hl.appendChild(title); hl.appendChild(sub);
    const badges = el('div', 'badges');
    const envBadge = el('span', 'env-badge');
    const statusPill = el('span', 'status-pill');
    const sdot = el('span', 'sdot');
    const stxt = el('span');
    statusPill.appendChild(sdot); statusPill.appendChild(stxt);
    badges.appendChild(envBadge); badges.appendChild(statusPill);
    head.appendChild(hl); head.appendChild(badges);
    card.appendChild(head);

    const gauges = el('div', 'metrics-top');
    const gCpu = makeGaugeRef('CPU Usage');
    const gRam = makeGaugeRef('Memory');
    const gDisk = makeGaugeRef('Disk (/)');
    gauges.appendChild(gCpu.box); gauges.appendChild(gRam.box); gauges.appendChild(gDisk.box);
    card.appendChild(gauges);

    const charts = el('div', 'charts-row');
    const c1Box = el('div', 'chart-box');
    const c1Head = el('div', 'chart-head');
    c1Head.appendChild(el('span', 'chart-title', 'CPU & Memory (%)'));
    const leg1 = el('div', 'legend');
    const lCpu = el('span');
    const lRam = el('span');
    leg1.appendChild(lCpu); leg1.appendChild(lRam);
    c1Head.appendChild(leg1);
    const cv1 = el('canvas', 'spark');
    c1Box.appendChild(c1Head); c1Box.appendChild(cv1);

    const c2Box = el('div', 'chart-box');
    const c2Head = el('div', 'chart-head');
    c2Head.appendChild(el('span', 'chart-title', 'Network (KB/s)'));
    const leg2 = el('div', 'legend');
    const lRx = el('span');
    const lTx = el('span');
    leg2.appendChild(lRx); leg2.appendChild(lTx);
    c2Head.appendChild(leg2);
    const cv2 = el('canvas', 'spark');
    c2Box.appendChild(c2Head); c2Box.appendChild(cv2);

    charts.appendChild(c1Box); charts.appendChild(c2Box);
    card.appendChild(charts);

    const foot = el('div', 'card-foot');
    const footMeta = el('div', 'foot-meta mono');
    const acts = el('div', 'actions');
    [['Focus','focus'],['SFTP','sftp'],['Tunnels','tunnel'],['Reconnect','reconnect']].forEach(([lbl, id]) => {
      const b = el('button', 'act', lbl);
      b.addEventListener('click', ev => { ev.stopPropagation(); post({ type: 'action', action: id, key: ref.current.key }); });
      acts.appendChild(b);
    });
    foot.appendChild(footMeta); foot.appendChild(acts);
    card.appendChild(foot);

    bindChartHover(cv1, s.key, 'cr', ref, 'CPU', 'cpu', () => state.colors.cpu, 'RAM', 'ram', () => state.colors.ram, false, '%');
    bindChartHover(cv2, s.key, 'nt', ref, 'RX', 'rx', () => state.colors.rx, 'TX', 'tx', () => state.colors.tx, true, ' KB/s');

    return { root: card, ref, lastSig: '', stripe, title, sub, envBadge, statusPill, stxt, gCpu, gRam, gDisk, lCpu, lRam, lRx, lTx, cv1, cv2, footMeta };
  }

  function updateCard(entry, s, forceDraw) {
    entry.ref.current = s;
    const hc = healthColor(s.health);
    entry.stripe.style.background = hc;
    entry.title.textContent = s.name;
    entry.title.title = s.name;

    if (s.lastError) {
      entry.sub.className = 'card-sub err';
      entry.sub.textContent = s.lastError;
      entry.sub.title = s.lastError;
    } else {
      const subText = s.endpoint + ' • ' + (s.latest && s.latest.uptime ? s.latest.uptime : (s.isConnected ? 'collecting samples...' : 'offline'));
      entry.sub.className = 'card-sub';
      entry.sub.textContent = subText;
      entry.sub.title = subText;
    }

    const env = (s.environment || '').toUpperCase();
    if (env && env !== 'AUTO') {
      entry.envBadge.style.display = 'inline-block';
      entry.envBadge.textContent = env;
      entry.envBadge.style.background = envBg(env);
    } else {
      entry.envBadge.style.display = 'none';
    }

    const pillLabel = s.isConnected ? (s.health === 'Healthy' ? 'ONLINE' : s.health.toUpperCase()) : 'OFFLINE';
    entry.statusPill.style.color = hc;
    entry.statusPill.style.background = hc + (state.isDark ? '24' : '18');
    entry.stxt.textContent = pillLabel;

    const L = s.latest || {};
    const cpuC = metricColor(L.cpu, 70, 90, state.colors.cpu);
    const ramC = metricColor(L.ram, 75, 90, state.colors.ram);
    const diskC = metricColor(L.disk, 80, 90, state.colors.disk);
    const ramSub = (L.memTotal > 0) ? (L.memUsed / 1073741824).toFixed(1) + '/' + (L.memTotal / 1073741824).toFixed(1) + 'G' : 'mem --';
    const cpuSub = (L.load1 !== null && L.load1 !== undefined) ? 'LD ' + L.load1.toFixed(2) : 'load --';

    updateArc(entry.gCpu.arc, L.cpu, cpuC);
    entry.gCpu.valEl.textContent = (L.cpu !== null && L.cpu !== undefined) ? Math.round(L.cpu) + '%' : '--';
    entry.gCpu.subEl.textContent = cpuSub;

    updateArc(entry.gRam.arc, L.ram, ramC);
    entry.gRam.valEl.textContent = (L.ram !== null && L.ram !== undefined) ? Math.round(L.ram) + '%' : '--';
    entry.gRam.subEl.textContent = ramSub;

    updateArc(entry.gDisk.arc, L.disk, diskC);
    entry.gDisk.valEl.textContent = (L.disk !== null && L.disk !== undefined) ? Math.round(L.disk) + '%' : '--';
    entry.gDisk.subEl.textContent = 'root vol';

    entry.lCpu.style.color = state.colors.cpu;
    entry.lRam.style.color = state.colors.ram;
    entry.lRx.style.color = state.colors.rx;
    entry.lTx.style.color = state.colors.tx;
    entry.lCpu.textContent = '● ' + (L.cpu !== null && L.cpu !== undefined ? L.cpu.toFixed(0) + '%' : '--');
    entry.lRam.textContent = '● ' + (L.ram !== null && L.ram !== undefined ? L.ram.toFixed(0) + '%' : '--');
    entry.lRx.textContent = '↓' + (L.rx !== null && L.rx !== undefined ? L.rx.toFixed(1) : '--');
    entry.lTx.textContent = '↑' + (L.tx !== null && L.tx !== undefined ? L.tx.toFixed(1) : '--');

    const loadTxt = (L.load1 !== null && L.load1 !== undefined)
      ? 'Load ' + L.load1.toFixed(2) + '/' + (L.load5 || 0).toFixed(2) + '/' + (L.load15 || 0).toFixed(2)
      : 'Load --';
    entry.footMeta.textContent = loadTxt + ' • ' + (s.source || '');

    const hist = s.history || [];
    const last = hist.length ? hist[hist.length - 1] : null;
    const sig = state.themeSig + '|' + hist.length + '|' + (last ? (last.t + ',' + last.cpu + ',' + last.ram + ',' + last.rx + ',' + last.tx) : '');
    if (forceDraw || sig !== entry.lastSig) {
      entry.lastSig = sig;
      drawChart(entry.cv1, hist, 'cpu', state.colors.cpu, 'ram', state.colors.ram, false, hoverState.get(s.key + ':cr'));
      drawChart(entry.cv2, hist, 'rx', state.colors.rx, 'tx', state.colors.tx, true, hoverState.get(s.key + ':nt'));
    }
  }

  function scheduleRender(forceDraw) {
    if (rafPending && !forceDraw) return;
    rafPending = true;
    requestAnimationFrame(() => {
      rafPending = false;
      renderAll(forceDraw);
    });
  }

  function renderAll(forceDraw) {
    const all = state.servers || [];
    renderKpis(all);

    const q = searchTerm.toLowerCase();
    const list = all.filter(s => {
      if (activeFilter !== 'all' && s.health.toLowerCase() !== activeFilter) return false;
      if (q && !(s.name + ' ' + s.endpoint + ' ' + s.environment).toLowerCase().includes(q)) return false;
      return true;
    });

    const rank = { Critical: 3, Warning: 2, Healthy: 1, Offline: 0 };
    list.sort((a, b) => {
      if (sortBy === 'name') return a.name.localeCompare(b.name);
      if (sortBy === 'cpu') return ((b.latest && b.latest.cpu) || -1) - ((a.latest && a.latest.cpu) || -1);
      if (sortBy === 'ram') return ((b.latest && b.latest.ram) || -1) - ((a.latest && a.latest.ram) || -1);
      if (sortBy === 'disk') return ((b.latest && b.latest.disk) || -1) - ((a.latest && a.latest.disk) || -1);
      if (a.isConnected !== b.isConnected) return a.isConnected ? -1 : 1;
      return (rank[b.health] || 0) - (rank[a.health] || 0) || a.name.localeCompare(b.name);
    });

    const root = document.getElementById('gridRoot');
    if (!list.length) {
      if (gridEl) { gridEl.style.display = 'none'; }
      if (!emptyEl) {
        emptyEl = el('div', 'empty');
        emptyEl.appendChild(el('h2'));
        emptyEl.appendChild(el('p'));
        root.appendChild(emptyEl);
      }
      emptyEl.style.display = 'block';
      emptyEl.firstChild.textContent = all.length ? 'No matching servers' : 'No SSH servers monitored yet';
      emptyEl.lastChild.textContent = all.length
        ? 'Adjust the search box or health filter pills above to display your hosts.'
        : 'Open one or more SSH tabs (with plink.exe beside putty.exe or a saved Vault Secret) to watch real-time radial gauges, CPU/RAM curves, and network throughput charts here.';
      return;
    }

    if (emptyEl) emptyEl.style.display = 'none';
    if (!gridEl) {
      gridEl = el('div', 'grid');
      root.appendChild(gridEl);
    }
    gridEl.style.display = 'grid';

    const keep = new Set(list.map(s => s.key));
    for (const [k, entry] of cardRegistry.entries()) {
      if (!keep.has(k)) {
        if (resizeObserver) { resizeObserver.unobserve(entry.cv1); resizeObserver.unobserve(entry.cv2); }
        entry.root.remove();
        cardRegistry.delete(k);
      }
    }

    // Preserve exact scroll position — ONLY reorder DOM nodes if sort order genuinely changed!
    for (let i = 0; i < list.length; i++) {
      const s = list[i];
      let entry = cardRegistry.get(s.key);
      if (!entry) {
        entry = buildCard(s);
        cardRegistry.set(s.key, entry);
      }
      const existingAtIndex = gridEl.children[i];
      if (existingAtIndex !== entry.root) {
        gridEl.insertBefore(entry.root, existingAtIndex || null);
      }
      updateCard(entry, s, forceDraw);
    }
  }

  document.getElementById('filterGroup').addEventListener('click', ev => {
    const btn = ev.target.closest('.pill');
    if (!btn) return;
    activeFilter = btn.dataset.filter;
    document.querySelectorAll('.pill').forEach(p => p.classList.toggle('active', p === btn));
    scheduleRender(false);
  });
  document.getElementById('searchInput').addEventListener('input', ev => {
    searchTerm = ev.target.value.trim();
    scheduleRender(false);
  });
  document.getElementById('sortSelect').addEventListener('change', ev => {
    sortBy = ev.target.value;
    scheduleRender(false);
  });
  document.getElementById('btnPause').addEventListener('click', () => {
    state.paused = !state.paused;
    const bp = document.getElementById('btnPause');
    bp.textContent = state.paused ? 'Resume' : 'Pause';
    bp.classList.toggle('active-warn', state.paused);
    post({ type: 'pause', value: state.paused });
    scheduleRender(false);
  });
  document.getElementById('btnRefresh').addEventListener('click', () => post({ type: 'refresh' }));
  document.getElementById('intervalSelect').addEventListener('change', ev => {
    state.intervalSeconds = parseInt(ev.target.value, 10) || 15;
    post({ type: 'interval', value: state.intervalSeconds });
  });

  window.chrome.webview.addEventListener('message', ev => {
    const msg = ev.data;
    if (!msg) return;
    const themeChanged = msg.theme ? applyTheme(msg.theme) : false;
    if (msg.type === 'update') {
      state.servers = msg.servers || [];
      if (typeof msg.paused === 'boolean') {
        state.paused = msg.paused;
        const bp = document.getElementById('btnPause');
        bp.textContent = state.paused ? 'Resume' : 'Pause';
        bp.classList.toggle('active-warn', state.paused);
      }
      if (msg.intervalSeconds) {
        state.intervalSeconds = msg.intervalSeconds;
        document.getElementById('intervalSelect').value = String(msg.intervalSeconds);
      }
      scheduleRender(themeChanged);
    } else if (themeChanged) {
      scheduleRender(true);
    }
  });

  post({ type: 'ready' });
})();
</script>
</body>
</html>";
    }
}
