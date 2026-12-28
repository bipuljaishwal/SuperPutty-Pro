/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

#nullable enable

namespace SuperPutty.Gui
{
    /// <summary>
    /// Self-contained, 100% offline HTML5 + SVG + HiDPI Canvas observability dashboard
    /// hosted inside WebView2. Uses zero external CDNs and strict DOM textContent escaping.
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
    --border: rgba(148,163,184,0.14);
    --border-strong: rgba(56,189,248,0.45);
    --text: #f1f5f9;
    --text-2: #cbd5e1;
    --muted: #8b9ab0;
    --accent: #3b82f6;
    --cpu: #38bdf8;
    --ram: #a78bfa;
    --disk: #10b981;
    --rx: #10b981;
    --tx: #60a5fa;
    --ok: #10b981;
    --warn: #f59e0b;
    --crit: #ef4444;
    --off: #64748b;
    --shadow: 0 8px 24px rgba(0,0,0,0.28);
    --grid-dot: rgba(148,163,184,0.06);
  }
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body {
    height: 100%;
    background: var(--bg);
    background-image: radial-gradient(var(--grid-dot) 1px, transparent 1px);
    background-size: 20px 20px;
    color: var(--text);
    font-family: 'Segoe UI Variable Text', 'Segoe UI', system-ui, -apple-system, sans-serif;
    font-size: 13px;
    overflow-x: hidden;
    -webkit-font-smoothing: antialiased;
    user-select: none;
  }
  .mono { font-family: 'Cascadia Mono', Consolas, ui-monospace, monospace; font-variant-numeric: tabular-nums; }
  .shell { padding: 18px 22px 28px; max-width: 1920px; margin: 0 auto; }

  /* Header */
  .topbar {
    display: flex; align-items: center; justify-content: space-between;
    gap: 12px; margin-bottom: 16px; flex-wrap: wrap;
  }
  .brand { display: flex; align-items: center; gap: 12px; }
  .brand-icon {
    width: 34px; height: 34px; border-radius: 10px;
    background: linear-gradient(135deg, rgba(56,189,248,0.22), rgba(167,139,250,0.22));
    border: 1px solid rgba(56,189,248,0.35);
    display: grid; place-items: center; color: var(--cpu);
  }
  .brand h1 { font-size: 17px; font-weight: 700; letter-spacing: -0.02em; }
  .brand-sub { font-size: 11.5px; color: var(--muted); display: flex; align-items: center; gap: 6px; margin-top: 1px; }
  .pulse-dot {
    width: 7px; height: 7px; border-radius: 50%; background: var(--ok);
    box-shadow: 0 0 0 0 rgba(16,185,129,0.7);
    animation: pulse 2s infinite;
  }
  .pulse-dot.paused { background: var(--warn); animation: none; }
  @keyframes pulse {
    0% { box-shadow: 0 0 0 0 rgba(16,185,129,0.65); }
    70% { box-shadow: 0 0 0 7px rgba(16,185,129,0); }
    100% { box-shadow: 0 0 0 0 rgba(16,185,129,0); }
  }

  /* KPI Strip */
  .kpi-grid {
    display: grid;
    grid-template-columns: repeat(5, minmax(175px, 1fr));
    gap: 12px;
    margin-bottom: 16px;
  }
  @media (max-width: 1100px) { .kpi-grid { grid-template-columns: repeat(3, 1fr); } }
  @media (max-width: 720px) { .kpi-grid { grid-template-columns: repeat(2, 1fr); } }
  .kpi {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: 12px;
    padding: 13px 15px;
    display: flex; align-items: center; justify-content: space-between; gap: 10px;
    box-shadow: var(--shadow);
    position: relative; overflow: hidden;
  }
  .kpi::after {
    content: ''; position: absolute; inset: 0 0 auto 0; height: 2px;
    background: linear-gradient(90deg, var(--kpi-accent, var(--accent)), transparent 80%);
    opacity: 0.7;
  }
  .kpi-label { font-size: 10px; font-weight: 700; letter-spacing: 0.08em; text-transform: uppercase; color: var(--muted); }
  .kpi-val { font-size: 24px; font-weight: 700; line-height: 1.15; margin-top: 4px; font-variant-numeric: tabular-nums; }
  .kpi-sub { font-size: 11px; color: var(--muted); margin-top: 3px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .kpi-bar { height: 8px; border-radius: 99px; background: var(--surface-2); overflow: hidden; display: flex; margin-top: 9px; width: 100%; }
  .kpi-bar > span { height: 100%; transition: width 0.35s ease; }

  /* Toolbar */
  .toolbar {
    display: flex; align-items: center; justify-content: space-between;
    gap: 10px; flex-wrap: wrap;
    background: var(--surface); border: 1px solid var(--border);
    border-radius: 10px; padding: 8px 12px; margin-bottom: 16px;
  }
  .tb-group { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
  .pill {
    appearance: none; border: 1px solid var(--border); background: var(--surface-2);
    color: var(--text-2); font-size: 11.5px; font-weight: 600;
    padding: 5px 11px; border-radius: 99px; cursor: pointer;
    display: inline-flex; align-items: center; gap: 6px;
    transition: all 0.16s ease;
  }
  .pill:hover { border-color: var(--border-strong); color: var(--text); transform: translateY(-1px); }
  .pill.active { background: var(--pill-c, var(--accent)); border-color: var(--pill-c, var(--accent)); color: #fff; }
  .pill .cnt { font-size: 10px; opacity: 0.85; background: rgba(0,0,0,0.2); padding: 1px 6px; border-radius: 99px; }
  .search {
    background: var(--surface-2); border: 1px solid var(--border); color: var(--text);
    border-radius: 8px; padding: 5px 11px; font-size: 12px; width: 200px; outline: none;
    transition: border-color 0.16s ease;
  }
  .search:focus { border-color: var(--accent); }
  select.ctrl {
    background: var(--surface-2); border: 1px solid var(--border); color: var(--text);
    border-radius: 8px; padding: 5px 9px; font-size: 12px; outline: none; cursor: pointer;
  }
  .btn {
    appearance: none; background: var(--surface-2); border: 1px solid var(--border);
    color: var(--text); border-radius: 8px; padding: 5px 11px; font-size: 12px; font-weight: 600;
    cursor: pointer; transition: all 0.15s ease;
  }
  .btn:hover { background: var(--surface-hover); border-color: var(--border-strong); }
  .btn.active-warn { border-color: rgba(245,158,11,0.55); color: var(--warn); background: rgba(245,158,11,0.12); }

  /* Card Grid */
  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(490px, 1fr));
    gap: 16px;
  }
  @media (max-width: 560px) { .grid { grid-template-columns: 1fr; } }

  .card {
    background: var(--surface);
    border: 1px solid var(--border);
    border-radius: 14px;
    padding: 16px 18px 14px;
    box-shadow: var(--shadow);
    position: relative; overflow: hidden;
    transition: transform 0.18s cubic-bezier(0.22,1,0.36,1), border-color 0.18s ease, box-shadow 0.18s ease;
    cursor: pointer;
  }
  .card:hover {
    transform: translateY(-2px);
    border-color: var(--border-strong);
  }
  .card-stripe {
    position: absolute; left: 0; top: 0; bottom: 0; width: 4px;
    background: var(--h-color, var(--off));
  }
  .card-head {
    display: flex; align-items: flex-start; justify-content: space-between; gap: 10px;
    padding-bottom: 12px; border-bottom: 1px solid var(--border);
  }
  .card-title { font-size: 15px; font-weight: 700; letter-spacing: -0.01em; color: var(--text); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .card-sub { font-size: 11.5px; color: var(--muted); margin-top: 3px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .card-sub.err { color: var(--crit); white-space: normal; line-height: 1.35; }
  .badges { display: flex; align-items: center; gap: 6px; flex-shrink: 0; }
  .env-badge {
    font-size: 10px; font-weight: 800; letter-spacing: 0.06em; padding: 3px 8px;
    border-radius: 5px; color: #fff; text-transform: uppercase;
  }
  .status-pill {
    font-size: 10px; font-weight: 800; letter-spacing: 0.06em; padding: 3px 9px;
    border-radius: 99px; display: inline-flex; align-items: center; gap: 5px;
    border: 1px solid currentColor; text-transform: uppercase;
  }
  .status-pill .sdot { width: 6px; height: 6px; border-radius: 50%; background: currentColor; }

  /* Gauges + Charts Layout */
  .metrics-top {
    display: grid;
    grid-template-columns: repeat(3, 1fr);
    gap: 10px;
    margin-top: 13px;
  }
  .gauge-box {
    background: var(--surface-2);
    border: 1px solid var(--border);
    border-radius: 10px;
    padding: 9px 6px 8px;
    display: flex; flex-direction: column; align-items: center;
  }
  .gauge-title { font-size: 9.5px; font-weight: 700; letter-spacing: 0.08em; color: var(--muted); text-transform: uppercase; margin-bottom: 3px; }
  .gauge-wrap { position: relative; width: 76px; height: 66px; }
  .gauge-wrap svg { width: 76px; height: 76px; display: block; }
  .gauge-val {
    position: absolute; inset: 0; display: flex; align-items: center; justify-content: center;
    padding-top: 4px; font-size: 15px; font-weight: 800; font-variant-numeric: tabular-nums;
  }
  .gauge-sub { font-size: 10px; color: var(--muted); margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; max-width: 100%; }

  .charts-row {
    display: grid;
    grid-template-columns: 1.35fr 1fr;
    gap: 10px;
    margin-top: 11px;
  }
  @media (max-width: 560px) { .charts-row { grid-template-columns: 1fr; } }
  .chart-box {
    background: var(--surface-2);
    border: 1px solid var(--border);
    border-radius: 10px;
    padding: 8px 10px 6px;
    position: relative;
  }
  .chart-head { display: flex; align-items: center; justify-content: space-between; gap: 6px; margin-bottom: 4px; }
  .chart-title { font-size: 9.5px; font-weight: 700; letter-spacing: 0.07em; color: var(--muted); text-transform: uppercase; }
  .legend { display: flex; align-items: center; gap: 9px; font-size: 10.5px; font-weight: 600; font-variant-numeric: tabular-nums; }
  .legend span { display: inline-flex; align-items: center; gap: 4px; }
  .legend i { width: 7px; height: 7px; border-radius: 50%; display: inline-block; }
  canvas.spark { width: 100%; height: 92px; display: block; cursor: crosshair; }

  .card-foot {
    display: flex; align-items: center; justify-content: space-between; gap: 8px; flex-wrap: wrap;
    margin-top: 12px; padding-top: 10px; border-top: 1px solid var(--border);
  }
  .foot-meta { font-size: 10.5px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
  .actions { display: flex; gap: 5px; }
  .act {
    appearance: none; background: var(--surface-2); border: 1px solid var(--border);
    color: var(--text-2); border-radius: 6px; padding: 3px 9px; font-size: 10.5px; font-weight: 600;
    cursor: pointer; transition: all 0.14s ease;
  }
  .act:hover { background: var(--accent); border-color: var(--accent); color: #fff; }

  /* Floating Chart Tooltip */
  #tooltip {
    position: fixed; pointer-events: none; z-index: 9999; display: none;
    background: rgba(15,23,42,0.95); color: #f8fafc;
    border: 1px solid rgba(148,163,184,0.28); border-radius: 8px;
    padding: 7px 10px; font-size: 11px; line-height: 1.45;
    box-shadow: 0 10px 26px rgba(0,0,0,0.45);
    backdrop-filter: blur(8px);
    min-width: 138px;
  }
  #tooltip .tt-time { font-size: 10px; color: #94a3b8; margin-bottom: 2px; border-bottom: 1px solid rgba(148,163,184,0.2); padding-bottom: 2px; }
  #tooltip .tt-row { display: flex; justify-content: space-between; gap: 12px; font-variant-numeric: tabular-nums; }

  .empty {
    background: var(--surface); border: 1px dashed var(--border); border-radius: 14px;
    padding: 58px 24px; text-align: center; color: var(--muted); margin-top: 12px;
  }
  .empty h2 { color: var(--text); font-size: 16px; margin-bottom: 8px; }
  .empty p { max-width: 520px; margin: 0 auto; line-height: 1.5; }
</style>
</head>
<body>
<div class='shell'>
  <div class='topbar'>
    <div class='brand'>
      <div class='brand-icon'>
        <svg width='18' height='18' viewBox='0 0 24 24' fill='none' stroke='currentColor' stroke-width='2.1' stroke-linecap='round' stroke-linejoin='round'>
          <polyline points='22 12 18 12 15 21 9 3 6 12 2 12'></polyline>
        </svg>
      </div>
      <div>
        <h1>Infrastructure Dashboard</h1>
        <div class='brand-sub'><span id='pulseDot' class='pulse-dot'></span><span id='liveSub'>Real-time SSH telemetry • Waiting for hosts</span></div>
      </div>
    </div>
    <div class='tb-group'>
      <span id='lastUpdated' class='mono' style='font-size:11px;color:var(--muted);'>Updated --</span>
    </div>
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
        <option value='30'>30s</option>
      </select>
    </div>
  </div>

  <div id='gridRoot'></div>
</div>
<div id='tooltip'></div>

<script>
(function() {
  let state = { servers: [], paused: false, intervalSeconds: 5, isDark: true };
  let activeFilter = 'all';
  let searchTerm = '';
  let sortBy = 'health';
  const cardRegistry = new Map();
  const hoverState = new Map();
  const tt = document.getElementById('tooltip');

  const post = msg => {
    try { window.chrome.webview.postMessage(msg); } catch (e) {}
  };

  function el(tag, cls, text) {
    const n = document.createElement(tag);
    if (cls) n.className = cls;
    if (text !== undefined && text !== null) n.textContent = String(text);
    return n;
  }

  function applyTheme(t) {
    if (!t) return;
    const r = document.documentElement.style;
    r.setProperty('--bg', t.bg);
    r.setProperty('--surface', t.surface);
    r.setProperty('--surface-2', t.surfaceAlt);
    r.setProperty('--surface-hover', t.hover);
    r.setProperty('--border', t.border);
    r.setProperty('--text', t.text);
    r.setProperty('--text-2', t.textSecondary);
    r.setProperty('--muted', t.muted);
    r.setProperty('--accent', t.accent);
    r.setProperty('--shadow', t.isDark ? '0 8px 24px rgba(0,0,0,0.32)' : '0 4px 16px rgba(15,23,42,0.08)');
    r.setProperty('--grid-dot', t.isDark ? 'rgba(148,163,184,0.06)' : 'rgba(15,23,42,0.045)');
    state.isDark = !!t.isDark;
  }

  function healthColor(h) {
    if (h === 'Healthy') return '#10b981';
    if (h === 'Warning') return '#f59e0b';
    if (h === 'Critical') return '#ef4444';
    return '#64748b';
  }

  function metricColor(v, warn, crit, base) {
    if (v === null || v === undefined) return '#64748b';
    if (v > crit) return '#ef4444';
    if (v >= warn) return '#f59e0b';
    return base;
  }

  function envBg(env) {
    const e = (env || '').toUpperCase();
    if (e === 'PROD') return '#dc2626';
    if (e === 'STAGING') return '#d97706';
    return '#059669';
  }

  function miniArcSvg(pct, color, size) {
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    svg.setAttribute('viewBox', '0 0 80 80');
    svg.style.width = size + 'px';
    svg.style.height = size + 'px';
    const r = 30;
    const circ = 2 * Math.PI * r;
    const arcLen = circ * 0.75; // 270 deg
    const track = document.createElementNS(ns, 'circle');
    track.setAttribute('cx', '40'); track.setAttribute('cy', '40'); track.setAttribute('r', String(r));
    track.setAttribute('fill', 'none');
    track.setAttribute('stroke', state.isDark ? 'rgba(148,163,184,0.16)' : 'rgba(15,23,42,0.10)');
    track.setAttribute('stroke-width', '8');
    track.setAttribute('stroke-linecap', 'round');
    track.setAttribute('stroke-dasharray', arcLen + ' ' + circ);
    track.setAttribute('transform', 'rotate(135 40 40)');
    svg.appendChild(track);

    const valArc = document.createElementNS(ns, 'circle');
    valArc.setAttribute('cx', '40'); valArc.setAttribute('cy', '40'); valArc.setAttribute('r', String(r));
    valArc.setAttribute('fill', 'none');
    valArc.setAttribute('stroke', color);
    valArc.setAttribute('stroke-width', '8');
    valArc.setAttribute('stroke-linecap', 'round');
    const norm = (pct !== null && pct !== undefined) ? Math.max(0, Math.min(100, pct)) / 100 : 0;
    valArc.setAttribute('stroke-dasharray', (arcLen * norm) + ' ' + circ);
    valArc.setAttribute('transform', 'rotate(135 40 40)');
    valArc.style.transition = 'stroke-dasharray 0.45s cubic-bezier(0.22,1,0.36,1), stroke 0.3s ease';
    svg.appendChild(valArc);
    return svg;
  }

  function renderKpis(servers) {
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

    const dot = document.getElementById('pulseDot');
    dot.className = state.paused ? 'pulse-dot paused' : 'pulse-dot';
    document.getElementById('liveSub').textContent = state.paused
      ? 'Polling paused • ' + online + ' online, ' + offline + ' offline'
      : 'Live telemetry • ' + online + ' online' + (offline > 0 ? ', ' + offline + ' offline' : '');
    document.getElementById('lastUpdated').textContent = 'Updated ' + new Date().toLocaleTimeString();

    const cpus = servers.filter(s => s.isConnected && s.latest && s.latest.cpu !== null).map(s => s.latest.cpu);
    const rams = servers.filter(s => s.isConnected && s.latest && s.latest.ram !== null).map(s => s.latest.ram);
    const avgCpu = cpus.length ? cpus.reduce((a,b)=>a+b,0) / cpus.length : null;
    const avgRam = rams.length ? rams.reduce((a,b)=>a+b,0) / rams.length : null;
    const totalRx = servers.filter(s => s.isConnected && s.latest).reduce((a,s)=>a+(s.latest.rx || 0), 0);
    const totalTx = servers.filter(s => s.isConnected && s.latest).reduce((a,s)=>a+(s.latest.tx || 0), 0);
    const ramUsedGb = servers.filter(s => s.isConnected && s.latest).reduce((a,s)=>a+(s.latest.memUsed || 0), 0) / 1073741824;
    const ramTotGb = servers.filter(s => s.isConnected && s.latest).reduce((a,s)=>a+(s.latest.memTotal || 0), 0) / 1073741824;

    const kpiGrid = document.getElementById('kpiGrid');
    kpiGrid.textContent = '';

    // 1. Hosts
    const k1 = el('div', 'kpi'); k1.style.setProperty('--kpi-accent', online > 0 ? '#10b981' : '#64748b');
    const k1l = el('div');
    k1l.appendChild(el('div', 'kpi-label', 'Monitored Hosts'));
    k1l.appendChild(el('div', 'kpi-val', String(total)));
    const s1 = el('div', 'kpi-sub', online + ' online  •  ' + offline + ' offline');
    s1.style.color = offline > 0 ? '#f59e0b' : '#10b981';
    k1l.appendChild(s1); k1.appendChild(k1l); kpiGrid.appendChild(k1);

    // 2. Health segmented bar
    const k2 = el('div', 'kpi'); k2.style.setProperty('--kpi-accent', crit > 0 ? '#ef4444' : warn > 0 ? '#f59e0b' : '#10b981');
    const k2l = el('div'); k2l.style.width = '100%';
    k2l.appendChild(el('div', 'kpi-label', 'Fleet Health'));
    const bar = el('div', 'kpi-bar');
    if (total > 0) {
      const seg = (n, c) => { if (n > 0) { const sp = el('span'); sp.style.width = (n * 100 / total) + '%'; sp.style.background = c; bar.appendChild(sp); } };
      seg(ok, '#10b981'); seg(warn, '#f59e0b'); seg(crit, '#ef4444'); seg(off, '#64748b');
    }
    k2l.appendChild(bar);
    k2l.appendChild(el('div', 'kpi-sub', ok + ' healthy • ' + warn + ' warn • ' + crit + ' crit • ' + off + ' off'));
    k2.appendChild(k2l); kpiGrid.appendChild(k2);

    // 3. Avg CPU
    const cpuC = metricColor(avgCpu, 70, 90, '#38bdf8');
    const k3 = el('div', 'kpi'); k3.style.setProperty('--kpi-accent', cpuC);
    const k3l = el('div');
    k3l.appendChild(el('div', 'kpi-label', 'Average CPU'));
    k3l.appendChild(el('div', 'kpi-val', avgCpu !== null ? avgCpu.toFixed(1) + '%' : '--'));
    k3l.appendChild(el('div', 'kpi-sub', cpus.length ? cpus.length + ' active host(s)' : 'warming up'));
    k3.appendChild(k3l); k3.appendChild(miniArcSvg(avgCpu, cpuC, 54)); kpiGrid.appendChild(k3);

    // 4. Avg RAM
    const ramC = metricColor(avgRam, 75, 90, '#a78bfa');
    const k4 = el('div', 'kpi'); k4.style.setProperty('--kpi-accent', ramC);
    const k4l = el('div');
    k4l.appendChild(el('div', 'kpi-label', 'Average Memory'));
    k4l.appendChild(el('div', 'kpi-val', avgRam !== null ? avgRam.toFixed(1) + '%' : '--'));
    k4l.appendChild(el('div', 'kpi-sub', ramTotGb > 0 ? ramUsedGb.toFixed(1) + ' / ' + ramTotGb.toFixed(1) + ' GB' : 'no samples'));
    k4.appendChild(k4l); k4.appendChild(miniArcSvg(avgRam, ramC, 54)); kpiGrid.appendChild(k4);

    // 5. Net I/O
    const k5 = el('div', 'kpi'); k5.style.setProperty('--kpi-accent', '#10b981');
    const k5l = el('div');
    k5l.appendChild(el('div', 'kpi-label', 'Network I/O'));
    const nv = el('div', 'kpi-val'); nv.style.fontSize = '18px'; nv.style.display = 'flex'; nv.style.gap = '12px'; nv.style.marginTop = '8px';
    const rxS = el('span', 'mono', '↓' + totalRx.toFixed(1)); rxS.style.color = '#10b981';
    const txS = el('span', 'mono', '↑' + totalTx.toFixed(1)); txS.style.color = '#60a5fa';
    nv.appendChild(rxS); nv.appendChild(txS);
    k5l.appendChild(nv);
    k5l.appendChild(el('div', 'kpi-sub', 'KB/s aggregate throughput'));
    k5.appendChild(k5l); kpiGrid.appendChild(k5);
  }

  function makeGaugeRef(title) {
    const box = el('div', 'gauge-box');
    box.appendChild(el('div', 'gauge-title', title));
    const wrap = el('div', 'gauge-wrap');
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    svg.setAttribute('viewBox', '0 0 80 80');
    svg.style.width = '76px';
    svg.style.height = '76px';
    const r = 30, circ = 2 * Math.PI * r, arcLen = circ * 0.75;
    const track = document.createElementNS(ns, 'circle');
    track.setAttribute('cx', '40'); track.setAttribute('cy', '40'); track.setAttribute('r', String(r));
    track.setAttribute('fill', 'none');
    track.setAttribute('stroke-width', '8');
    track.setAttribute('stroke-linecap', 'round');
    track.setAttribute('stroke-dasharray', arcLen + ' ' + circ);
    track.setAttribute('transform', 'rotate(135 40 40)');
    const valArc = document.createElementNS(ns, 'circle');
    valArc.setAttribute('cx', '40'); valArc.setAttribute('cy', '40'); valArc.setAttribute('r', String(r));
    valArc.setAttribute('fill', 'none');
    valArc.setAttribute('stroke-width', '8');
    valArc.setAttribute('stroke-linecap', 'round');
    valArc.setAttribute('stroke-dasharray', '0 ' + circ);
    valArc.setAttribute('transform', 'rotate(135 40 40)');
    valArc.style.transition = 'stroke-dasharray 0.5s cubic-bezier(0.22,1,0.36,1), stroke 0.3s ease';
    svg.appendChild(track); svg.appendChild(valArc);
    wrap.appendChild(svg);
    const valEl = el('div', 'gauge-val mono', '--');
    wrap.appendChild(valEl);
    box.appendChild(wrap);
    const subEl = el('div', 'gauge-sub mono', '--');
    box.appendChild(subEl);
    return { box, track, valArc, valEl, subEl, circ, arcLen };
  }

  function updateGaugeRef(g, pct, color, sub) {
    g.track.setAttribute('stroke', state.isDark ? 'rgba(148,163,184,0.16)' : 'rgba(15,23,42,0.10)');
    const norm = (pct !== null && pct !== undefined) ? Math.max(0, Math.min(100, pct)) / 100 : 0;
    g.valArc.setAttribute('stroke', color);
    g.valArc.setAttribute('stroke-dasharray', (g.arcLen * norm) + ' ' + g.circ);
    g.valEl.textContent = (pct !== null && pct !== undefined) ? Math.round(pct) + '%' : '--';
    g.subEl.textContent = sub || '--';
  }

  function drawChart(canvas, history, keyA, colA, keyB, colB, autoScale, suffix, hoverIdx) {
    const dpr = window.devicePixelRatio || 1;
    const rect = canvas.getBoundingClientRect();
    const w = Math.max(120, Math.round(rect.width));
    const h = Math.max(70, Math.round(rect.height));
    if (canvas.width !== Math.round(w * dpr) || canvas.height !== Math.round(h * dpr)) {
      canvas.width = Math.round(w * dpr);
      canvas.height = Math.round(h * dpr);
    }
    const ctx = canvas.getContext('2d');
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, w, h);

    const padL = autoScale ? 32 : 28, padR = 8, padT = 8, padB = 10;
    const pw = Math.max(10, w - padL - padR);
    const ph = Math.max(10, h - padT - padB);

    let maxY = 100;
    if (autoScale) {
      let peak = 0;
      for (const s of history) {
        if (s[keyA] > peak) peak = s[keyA];
        if (s[keyB] > peak) peak = s[keyB];
      }
      maxY = peak <= 1 ? 10 : Math.ceil(peak * 1.25);
    }

    // Gridlines + Y-axis labels
    ctx.strokeStyle = state.isDark ? 'rgba(148,163,184,0.13)' : 'rgba(15,23,42,0.09)';
    ctx.fillStyle = state.isDark ? '#64748b' : '#94a3b8';
    ctx.font = '10px Cascadia Mono, Consolas, monospace';
    ctx.lineWidth = 1;
    ctx.setLineDash([3, 3]);
    for (let i = 0; i <= 2; i++) {
      const y = padT + ph * (i / 2);
      ctx.beginPath(); ctx.moveTo(padL, y); ctx.lineTo(w - padR, y); ctx.stroke();
      const val = Math.round(maxY * (1 - i / 2));
      ctx.fillText(autoScale ? String(val) : val + '%', 2, y + 3);
    }
    ctx.setLineDash([]);

    const span = Math.max(1, history.length - 1);
    function plotSeries(key, col) {
      const pts = [];
      for (let i = 0; i < history.length; i++) {
        const v = history[i][key];
        if (v === null || v === undefined) continue;
        const norm = Math.max(0, Math.min(1, v / maxY));
        pts.push({ x: padL + (i / span) * pw, y: padT + ph - norm * ph, v });
      }
      if (!pts.length) return;
      if (pts.length === 1) {
        ctx.fillStyle = col; ctx.beginPath(); ctx.arc(pts[0].x, pts[0].y, 3, 0, Math.PI * 2); ctx.fill();
        return;
      }
      // Smooth area fill
      ctx.beginPath();
      ctx.moveTo(pts[0].x, pts[0].y);
      for (let i = 1; i < pts.length; i++) {
        const xc = (pts[i - 1].x + pts[i].x) / 2;
        const yc = (pts[i - 1].y + pts[i].y) / 2;
        ctx.quadraticCurveTo(pts[i - 1].x, pts[i - 1].y, xc, yc);
      }
      const last = pts[pts.length - 1];
      ctx.lineTo(last.x, last.y);
      ctx.lineTo(last.x, padT + ph);
      ctx.lineTo(pts[0].x, padT + ph);
      ctx.closePath();
      const grad = ctx.createLinearGradient(0, padT, 0, padT + ph);
      grad.addColorStop(0, col + '44');
      grad.addColorStop(1, col + '04');
      ctx.fillStyle = grad;
      ctx.fill();

      // Smooth stroke
      ctx.beginPath();
      ctx.moveTo(pts[0].x, pts[0].y);
      for (let i = 1; i < pts.length; i++) {
        const xc = (pts[i - 1].x + pts[i].x) / 2;
        const yc = (pts[i - 1].y + pts[i].y) / 2;
        ctx.quadraticCurveTo(pts[i - 1].x, pts[i - 1].y, xc, yc);
      }
      ctx.lineTo(last.x, last.y);
      ctx.strokeStyle = col;
      ctx.lineWidth = 2;
      ctx.lineJoin = 'round';
      ctx.stroke();

      // Glowing last point
      ctx.fillStyle = col + '44'; ctx.beginPath(); ctx.arc(last.x, last.y, 5.5, 0, Math.PI * 2); ctx.fill();
      ctx.fillStyle = col; ctx.beginPath(); ctx.arc(last.x, last.y, 2.7, 0, Math.PI * 2); ctx.fill();
    }

    plotSeries(keyA, colA);
    plotSeries(keyB, colB);

    // Interactive crosshair
    if (hoverIdx !== null && hoverIdx !== undefined && hoverIdx >= 0 && hoverIdx < history.length) {
      const cx = padL + (hoverIdx / span) * pw;
      ctx.strokeStyle = state.isDark ? 'rgba(248,250,252,0.4)' : 'rgba(15,23,42,0.35)';
      ctx.lineWidth = 1;
      ctx.setLineDash([2, 2]);
      ctx.beginPath(); ctx.moveTo(cx, padT); ctx.lineTo(cx, padT + ph); ctx.stroke();
      ctx.setLineDash([]);
      const sample = history[hoverIdx];
      [[keyA, colA], [keyB, colB]].forEach(([k, c]) => {
        if (sample[k] !== null && sample[k] !== undefined) {
          const norm = Math.max(0, Math.min(1, sample[k] / maxY));
          const cy = padT + ph - norm * ph;
          ctx.fillStyle = '#fff'; ctx.beginPath(); ctx.arc(cx, cy, 4, 0, Math.PI * 2); ctx.fill();
          ctx.fillStyle = c; ctx.beginPath(); ctx.arc(cx, cy, 2.6, 0, Math.PI * 2); ctx.fill();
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
      const v = el('span', 'mono', val !== null && val !== undefined ? val.toFixed(1) + suffix : '--');
      row.appendChild(l); row.appendChild(v);
      tt.appendChild(row);
    });
    tt.style.display = 'block';
    const x = Math.min(window.innerWidth - 180, ev.clientX + 14);
    const y = Math.min(window.innerHeight - 90, ev.clientY - 12);
    tt.style.left = x + 'px';
    tt.style.top = y + 'px';
  }

  function bindChartHover(canvas, key, chartId, sRef, labelA, keyA, colA, labelB, keyB, colB, autoScale, suffix) {
    canvas.addEventListener('mousemove', ev => {
      const s = sRef.current;
      if (!s || !s.history || !s.history.length) return;
      const rect = canvas.getBoundingClientRect();
      const padL = autoScale ? 32 : 28, padR = 8;
      const frac = Math.max(0, Math.min(1, (ev.clientX - rect.left - padL) / Math.max(1, rect.width - padL - padR)));
      const idx = Math.round(frac * Math.max(0, s.history.length - 1));
      hoverState.set(key + ':' + chartId, idx);
      drawChart(canvas, s.history, keyA, colA, keyB, colB, autoScale, suffix, idx);
      showTooltip(ev, s.history[idx], s.name, labelA, keyA, colA, labelB, keyB, colB, suffix);
    });
    canvas.addEventListener('mouseleave', () => {
      hoverState.delete(key + ':' + chartId);
      tt.style.display = 'none';
      const s = sRef.current;
      if (s) drawChart(canvas, s.history || [], keyA, colA, keyB, colB, autoScale, suffix, null);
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
    const hl = el('div'); hl.style.minWidth = '0';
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
    const lCpu = el('span'); lCpu.style.color = '#38bdf8';
    const lRam = el('span'); lRam.style.color = '#a78bfa';
    leg1.appendChild(lCpu); leg1.appendChild(lRam);
    c1Head.appendChild(leg1);
    const cv1 = el('canvas', 'spark');
    c1Box.appendChild(c1Head); c1Box.appendChild(cv1);

    const c2Box = el('div', 'chart-box');
    const c2Head = el('div', 'chart-head');
    c2Head.appendChild(el('span', 'chart-title', 'Network I/O (KB/s)'));
    const leg2 = el('div', 'legend');
    const lRx = el('span'); lRx.style.color = '#10b981';
    const lTx = el('span'); lTx.style.color = '#60a5fa';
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

    bindChartHover(cv1, s.key, 'cr', ref, 'CPU', 'cpu', '#38bdf8', 'RAM', 'ram', '#a78bfa', false, '%');
    bindChartHover(cv2, s.key, 'nt', ref, 'RX', 'rx', '#10b981', 'TX', 'tx', '#60a5fa', true, ' KB/s');

    return { root: card, ref, stripe, title, sub, envBadge, statusPill, stxt, gCpu, gRam, gDisk, lCpu, lRam, lRx, lTx, cv1, cv2, footMeta };
  }

  function updateCard(entry, s) {
    entry.ref.current = s;
    const hc = healthColor(s.health);
    entry.stripe.style.background = hc;
    entry.title.textContent = s.name;
    if (s.lastError) {
      entry.sub.className = 'card-sub err';
      entry.sub.textContent = s.lastError;
    } else {
      entry.sub.className = 'card-sub';
      entry.sub.textContent = s.endpoint + '  •  ' + (s.latest && s.latest.uptime ? s.latest.uptime : (s.isConnected ? 'collecting samples...' : 'offline'));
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
    entry.statusPill.style.background = hc + '1a';
    entry.stxt.textContent = pillLabel;

    const L = s.latest || {};
    const cpuC = metricColor(L.cpu, 70, 90, '#38bdf8');
    const ramC = metricColor(L.ram, 75, 90, '#a78bfa');
    const diskC = metricColor(L.disk, 80, 90, '#10b981');
    const ramSub = (L.memTotal > 0) ? (L.memUsed / 1073741824).toFixed(1) + '/' + (L.memTotal / 1073741824).toFixed(1) + 'G' : 'mem --';
    const cpuSub = (L.load1 !== null && L.load1 !== undefined) ? 'LD ' + L.load1.toFixed(2) : 'load --';

    updateGaugeRef(entry.gCpu, L.cpu, cpuC, cpuSub);
    updateGaugeRef(entry.gRam, L.ram, ramC, ramSub);
    updateGaugeRef(entry.gDisk, L.disk, diskC, 'root vol');

    entry.lCpu.textContent = '● CPU ' + (L.cpu !== null && L.cpu !== undefined ? L.cpu.toFixed(1) + '%' : '--');
    entry.lRam.textContent = '● RAM ' + (L.ram !== null && L.ram !== undefined ? L.ram.toFixed(1) + '%' : '--');
    entry.lRx.textContent = '↓ ' + (L.rx !== null && L.rx !== undefined ? L.rx.toFixed(1) : '--');
    entry.lTx.textContent = '↑ ' + (L.tx !== null && L.tx !== undefined ? L.tx.toFixed(1) : '--');

    const loadTxt = (L.load1 !== null && L.load1 !== undefined)
      ? 'Load ' + L.load1.toFixed(2) + ' / ' + (L.load5 || 0).toFixed(2) + ' / ' + (L.load15 || 0).toFixed(2)
      : 'Load --';
    entry.footMeta.textContent = loadTxt + '  •  ' + (s.source || '');

    drawChart(entry.cv1, s.history || [], 'cpu', '#38bdf8', 'ram', '#a78bfa', false, '%', hoverState.get(s.key + ':cr'));
    drawChart(entry.cv2, s.history || [], 'rx', '#10b981', 'tx', '#60a5fa', true, ' KB/s', hoverState.get(s.key + ':nt'));
  }

  function renderAll() {
    const all = state.servers || [];
    renderKpis(all);

    const q = searchTerm.toLowerCase();
    let list = all.filter(s => {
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
      cardRegistry.clear();
      root.textContent = '';
      const empty = el('div', 'empty');
      empty.appendChild(el('h2', '', all.length ? 'No matching servers' : 'No SSH servers monitored yet'));
      empty.appendChild(el('p', '', all.length
        ? 'Adjust the search box or health filter pills above to display your hosts.'
        : 'Open one or more SSH tabs (with plink.exe beside putty.exe or a saved Vault Secret) to watch real-time radial gauges, CPU/RAM curves, and network throughput charts here.'));
      root.appendChild(empty);
      return;
    }

    let grid = root.querySelector('.grid');
    if (!grid) {
      root.textContent = '';
      grid = el('div', 'grid');
      root.appendChild(grid);
    }

    const keep = new Set(list.map(s => s.key));
    for (const [k, entry] of cardRegistry.entries()) {
      if (!keep.has(k)) {
        entry.root.remove();
        cardRegistry.delete(k);
      }
    }

    for (const s of list) {
      let entry = cardRegistry.get(s.key);
      if (!entry) {
        entry = buildCard(s);
        cardRegistry.set(s.key, entry);
      }
      grid.appendChild(entry.root);
      updateCard(entry, s);
    }
  }

  // Controls
  document.getElementById('filterGroup').addEventListener('click', ev => {
    const btn = ev.target.closest('.pill');
    if (!btn) return;
    activeFilter = btn.dataset.filter;
    document.querySelectorAll('.pill').forEach(p => p.classList.toggle('active', p === btn));
    renderAll();
  });
  document.getElementById('searchInput').addEventListener('input', ev => {
    searchTerm = ev.target.value.trim();
    renderAll();
  });
  document.getElementById('sortSelect').addEventListener('change', ev => {
    sortBy = ev.target.value;
    renderAll();
  });
  document.getElementById('btnPause').addEventListener('click', () => {
    state.paused = !state.paused;
    const bp = document.getElementById('btnPause');
    bp.textContent = state.paused ? 'Resume' : 'Pause';
    bp.classList.toggle('active-warn', state.paused);
    post({ type: 'pause', value: state.paused });
    renderAll();
  });
  document.getElementById('btnRefresh').addEventListener('click', () => post({ type: 'refresh' }));
  document.getElementById('intervalSelect').addEventListener('change', ev => {
    state.intervalSeconds = parseInt(ev.target.value, 10) || 5;
    post({ type: 'interval', value: state.intervalSeconds });
  });

  window.addEventListener('resize', () => {
    for (const entry of cardRegistry.values()) {
      const s = entry.ref.current;
      if (s) {
        drawChart(entry.cv1, s.history || [], 'cpu', '#38bdf8', 'ram', '#a78bfa', false, '%', null);
        drawChart(entry.cv2, s.history || [], 'rx', '#10b981', 'tx', '#60a5fa', true, ' KB/s', null);
      }
    }
  });

  window.chrome.webview.addEventListener('message', ev => {
    const msg = ev.data;
    if (!msg) return;
    if (msg.theme) applyTheme(msg.theme);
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
      renderAll();
    }
  });

  post({ type: 'ready' });
})();
</script>
</body>
</html>";
    }
}
