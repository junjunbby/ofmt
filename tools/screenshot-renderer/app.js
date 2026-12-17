/* OFMT preview renderer: static HTML/CSS reconstruction of the studio UI.
   Every view carries the OFMT brand, the preview badge and a diagonal watermark. */

const PREVIEW = 'GERENDERTE VORSCHAU · NICHT DIE ECHTE APP';

function watermark() {
  const row = Array.from({ length: 5 }, () => PREVIEW).join('      ');
  return `<div class="watermark">${Array.from({ length: 9 }, () => `<div class="wm-row">${row} ${row}</div>`).join('')}</div>`;
}

function badge(extra = '') {
  return `<span class="preview-badge" ${extra}>${PREVIEW}</span>`;
}

function dot(cls = '') { return `<span class="dot ${cls}"></span>`; }
function num(v) { return `<span class="num">${v}</span>`; }
function pill(text, cls = '') { return `<span class="pill ${cls}">${text}</span>`; }
function btn(text, cls = '') { return `<span class="btn ${cls}">${text}</span>`; }
function card(title, body, cls = '', right = '') {
  return `<div class="card ${cls}">${title ? `<div class="card-title"><span>${title}</span>${right ? `<span class="right">${right}</span>` : ''}</div>` : ''}${body}</div>`;
}
function kv(k, v) { return `<div class="kv"><span class="k">${k}</span><span class="v">${v}</span></div>`; }
function check(text, on = true) { return `<div class="checkline"><span class="checkbox ${on ? 'on' : ''}">${on ? '✓' : ''}</span><span>${text}</span></div>`; }

function rifleSvg() {
  return `<svg viewBox="0 0 360 140" width="100%" height="100%" aria-label="Synthetic assault rifle model">
    <defs>
      <linearGradient id="g1" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#f4f4f6"/><stop offset="1" stop-color="#c3c3c9"/></linearGradient>
      <linearGradient id="g2" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="#d9d9de"/><stop offset="1" stop-color="#96969e"/></linearGradient>
    </defs>
    <g stroke="#7f7f87" stroke-width="0.8" stroke-linejoin="round">
      <path d="M38 51 L266 47 L302 42 L322 47 L322 58 L300 61 L295 75 L221 75 L210 89 L199 126 L180 126 L187 85 L157 85 L144 99 L112 99 L123 79 L98 77 L80 66 L38 68 Z" fill="url(#g1)"/>
      <path d="M262 29 L318 26 L326 34 L324 43 L266 46 Z" fill="url(#g2)"/>
      <path d="M64 46 L82 21 L99 21 L89 46 Z" fill="#bcbcc3"/>
      <path d="M133 77 L149 77 L141 100 L125 100 Z" fill="#a9a9b1"/>
      <path d="M38 68 L72 68 L62 84 L43 81 Z" fill="#b4b4bb"/>
      <rect x="102" y="85" width="54" height="9" rx="3" fill="#cfcfd5"/>
      <rect x="294" y="49" width="38" height="7" rx="3" fill="#f0f0f3"/>
      <rect x="170" y="47" width="56" height="7" rx="2" fill="#8c8c94"/>
      <rect x="214" y="60" width="12" height="16" rx="2" fill="#a6a6ae"/>
      <circle cx="147" cy="100" r="4" fill="#7c7c84"/>
      <circle cx="256" cy="60" r="3.5" fill="#7c7c84"/>
    </g>
    <ellipse cx="182" cy="130" rx="135" ry="6" fill="#000" opacity=".45"/>
  </svg>`;
}

function itemCard(dmg = '31', dps = '137.88') {
  return `<aside class="item-card">
    <div class="ic-top"><span class="ic-kind">WEAPON</span><span class="ic-rarity">RARE</span><span class="ic-ammo">AthenaAmmoDataRifles</span></div>
    <div class="ic-name">Assault Rifle</div>
    <div class="ic-id">WID_Assault_Auto_Athena_R_Ore_T03 · FortWeaponRangedItemDefinition</div>
    <div class="ic-desc">Automatic assault rifle with steady recoil and medium range.</div>
    <div class="ic-stats">
      <div class="ic-stat"><span>RARITY</span><span class="v gray">Rare</span></div>
      <div class="ic-stat"><span>DAMAGE</span><span class="v">${dmg}</span></div>
      <div class="ic-stat"><span>FIRE RATE</span><span class="v">5.5</span></div>
      <div class="ic-stat"><span>MAGAZINE</span><span class="v">30</span></div>
      <div class="ic-stat"><span>RELOAD</span><span class="v">2.3 s</span></div>
      <div class="ic-stat"><span>DPS (CALC.)</span><span class="v">${dps}</span></div>
      <div class="ic-stat wide"><span>AMMO</span><span class="v gray">AthenaAmmoDataRifles</span></div>
      <div class="ic-stat wide"><span>ROW</span><span class="v gray">Assault_Auto_R_Ore_T03</span></div>
    </div>
    <div class="ic-model">Model: WID_Assault_Auto_Athena_R_Ore_T03.obj · synthetic fixture</div>
  </aside>`;
}

function viewportPanel(detail = false, extraClass = '', dmg = '31', dps = '137.88') {
  return `<div class="viewport ${detail ? 'detail' : ''} ${extraClass}">
    <div class="vp-grid"></div>
    <div class="vp-overlay"><div class="eyebrow">ITEM VIEWPORT</div><div class="vp-title">Assault Rifle</div><div class="vp-sub">Weapon · Rare · Supported</div></div>
    <div class="vp-live">${dot()} LOCAL · PBR</div>
    <div class="vp-toolbar"><span>WIREFRAME</span><span class="on">GRID</span><span>RESET</span></div>
    <div class="vp-rifle">${rifleSvg()}</div>
    ${itemCard(dmg, dps)}
    <div class="vp-hints"><span>Drag · orbit</span><span>Wheel · zoom</span><span>Right-drag · pan</span><span>R · reset</span></div>
    ${detail ? '<div class="vp-brand">OFMT VIEWPORT · RENDERED PREVIEW</div>' : ''}
  </div>`;
}

function topbar(active = 'Library') {
  const tabs = ['Library', 'Item Studio', 'UAsset'];
  const subs = { Library: 'ASSET LIBRARY', 'Item Studio': 'ITEM STUDIO', UAsset: 'UASSET WORKBENCH', SETTINGS: 'SETTINGS' };
  return `<header class="topbar">
    <div class="brand"><div class="monogram">O</div><div><div class="brand-name">OFMT</div><div class="brand-sub">${subs[active] ?? 'ONYX FORTNITE MODDING TOOL'}</div></div></div>
    <div class="tabs">${tabs.map(t => `<div class="tab ${t === active ? 'active' : ''}">${t}</div>`).join('')}</div>
    ${badge()}
    <div class="top-right"><span class="live-pill">${dot()} LOCAL FILES ONLY</span><span class="ghost-pill">${active === 'SETTINGS' ? 'SETTINGS ✓' : 'SETTINGS'}</span><span class="win-btns"><span>—</span><span>□</span><span>×</span></span></div>
  </header>`;
}

function footer(left = 'Ready', right = 'LOCAL FILES ONLY · OFMT · PHASE 5 · 0.5.0', dotCls = '') {
  return `<footer class="footer-status"><div class="left">${dot(dotCls)}<span>${left}</span></div><div class="right">${right}</div></footer>`;
}

function shell({ active = 'Library', left = '', main = '', right = '', two = false, footerLeft = 'Ready', footerRight = 'LOCAL FILES ONLY · OFMT · PHASE 5 · 0.5.0', dotCls = '' }) {
  return `<div class="window">
    ${topbar(active)}
    <div class="body ${two ? 'two' : ''}">
      <div class="col col-left">${left}</div>
      <div class="col col-main">${main}</div>
      ${two ? '' : `<div class="col col-right">${right}</div>`}
    </div>
    ${footer(footerLeft, footerRight, dotCls)}
    ${watermark()}
  </div>`;
}

function inventorySidebar() {
  const items = [
    ['CON', 'Medkit', 'Consumable · Rare · no 3D model', 'AthenaItems · Consumable_Medkit_Default'],
    ['TRP', 'Floor Spike Trap', 'Trap · Uncommon · no 3D model', 'AthenaItems · Trap_Floor_Default'],
    ['UTL', 'Launch Pad', 'Utility · Epic · no 3D model', 'AthenaItems · Utility_LaunchPad_Default'],
    ['WPN', 'Assault Rifle', 'DMG 31 · ROF 5.5 · MAG 30 · AthenaAmmoDataRifles', 'AthenaRangedWeapons · Assault_Auto_R_Ore_T03'],
    ['WPN', 'WID_Custom_Assault_Athena_L_Ore_T05', 'DMG 31 · ROF 5.5 · MAG 30 · AthenaAmmoDataShells', 'AthenaRangedWeapons · Assault_Auto_R_Ore_T03', true],
  ];
  return card('ITEM SOURCE', `<div class="source-buttons">${btn('SCAN FOLDER', 'primary')}${btn('SCAN FILE')}</div><div class="sub">Source details &amp; focus</div>`) +
    card('LOCAL TOOLS', `<div class="empty">5 tools · UAssetGUI, FModel, retoc, repak, Blender <span class="muted">›</span></div>`) +
    card('INVENTORY', `<div class="between"><span class="sub">8 of 8 item(s)</span>${pill('15 FILES', 'blue')}</div>
      <div class="input" style="margin-top:8px">⌕ <span>Search items, kinds, IDs, stats, files</span></div>
      <div class="select" style="margin-top:9px">Focus · Weapons &amp; gameplay</div>
      <div class="row between sub" style="margin-top:8px"><span>Filters &amp; options</span><span>›</span></div>
      <div class="inventory-list">${items.map((it, i) => `<div class="row-item ${i === 3 ? 'selected' : ''}"><div class="icon-box">${it[0]}</div><div style="min-width:0"><div class="title-line ellipsis">${it[1]}</div><div class="sub-line">${it[2]}</div><div class="sub-line ellipsis">${it[3]}</div></div></div>`).join('')}</div>`, 'grow');
}

function itemHeaderCard(dmg = '31') {
  return card('', `<div class="item-head"><div><div class="eyebrow">SELECTED ITEM</div><div class="h1" style="font-size:22px">Assault Rifle</div><div class="item-meta">WID_Assault_Auto_Athena_R_Ore_T03 · Weapon · WID_Assault_Auto_Athena_R_Ore_T03.uasset · FortWeaponRangedItemDefinition</div></div>${pill('3D · GAME CARD')}</div>
    <div class="item-summary">Rare · DMG ${num(dmg)} · ROF ${num('5.5')} · MAG ${num('30')} · Reload ${num('2.3')} s · Ammo AthenaAmmoDataRifles · DPS ${num('137.88')} (calc.) · 3D model WID_Assault_Auto_Athena_R_Ore_T03.obj (OBJ) · icon WID_Assault_Auto_Athena_R_Ore_T03.png</div>
    <div class="item-meta">Stat table: AthenaRangedWeapons · row Assault_Auto_R_Ore_T03 · /Game/Athena/Items/Weapons/AthenaRangedWeapons</div>
    <div class="item-summary">Automatic assault rifle with steady recoil and medium range.</div>
    <div class="collapsed-row"><span>Export &amp; exchange</span><span>›</span></div>`);
}

function propertiesCard(compact = false, selected = 'DmgPB', valueOverride = null) {
  const rows = [
    ['Stat table row', 'WeaponStatHandle', 'table AthenaRangedWeapons [ /Game/Athena/Items/Weapons/AthenaRangedWeapons ] · row Assault_Auto_R_Ore_T03', 'WeaponStatHandle', 'READ'],
    ['Rarity', 'Rarity', 'Rare', 'raw: EFortRarity::Rare', 'EDIT'],
    ['Item tier', 'Tier', 'III', 'raw: EFortItemTier::III', 'EDIT'],
    ['Description', 'Description', 'Automatic assault rifle with steady recoil and medium range.', 'raw: Automatic assault rifle…', 'EDIT'],
    ['Ammunition type', 'AmmoType', 'AthenaAmmoDataRifles', 'raw: AthenaAmmoDataRifles', 'EDIT'],
    ['Damage (close range)', 'DmgPB', valueOverride ?? '31', 'raw: 31.0', 'EDIT'],
    ['Fire rate', 'FiringRate', '5.5', 'raw: 5.5', 'EDIT'],
    ['Magazine size', 'ClipSize', '30', 'raw: 30', 'EDIT'],
  ];
  const body = `<div class="between"><span class="sub">23 of 23 properties</span></div>
    <div class="prop-toolbar"><div class="input" style="flex:1">⌕ <span>Search properties, raw values, readable values</span></div><div class="select" style="width:138px">DataTable row</div></div>
    <div>${rows.map(([label, name, val, raw, mode]) => `<div class="prop-row ${name === selected && selected !== 'none' ? 'selected' : ''}"><div><div class="prop-name">${label}</div><div class="prop-label">${name}</div></div><div class="prop-value">${num(val)}</div><div class="prop-side"><span class="raw-line">${raw}</span><div class="row"><span class="pill">${name === 'DmgPB' ? 'STAT TABLE' : 'WEAPON'}</span>${pill(mode, mode === 'EDIT' ? 'gold' : '')}</div></div></div>`).join('')}</div>`;
  return card('PROPERTIES', body, compact ? '' : 'grow');
}

function editBuildCard(mode = 'A') {
  if (mode === 'B') {
    return card('EDIT &amp; BUILD', `<div class="h3">CHOOSE EDITED FILES</div><div class="sub" style="margin:4px 0 8px">Open the item and/or its linked DataTable in UAssetGUI, or export the item JSON, edit it and import it back. OFMT validates, compares, backs up, packages and deploys.</div>
      <div class="eyebrow">Approach</div><div class="select" style="margin:5px 0 8px">B · Edited DataTable / JSON</div>
      <div class="row wrap"><span class="pill blue">DataTable</span>${pill('JSON')}${pill('UASSET')}</div>
      <div class="eyebrow" style="margin-top:9px">1 · Edited DataTable (optional)</div><div class="input" style="margin-top:5px">AthenaRangedWeapons (edited) · DataTable</div>
      <div class="btn-grid"><span class="btn small">CHOOSE DATATABLE</span><span class="btn small">IMPORT TABLE JSON</span></div>
      <div class="eyebrow" style="margin-top:9px">2 · Edited item (optional)</div><div class="input" style="margin-top:5px">WID_Assault_Auto_Athena_R_Ore_T03 (edited)</div>
      <div class="divider"></div><div class="between"><span class="h3">Staged change</span>${pill('1 CHANGE', 'gold')}</div><div class="sub" style="margin-top:5px">DmgPB <span class="old">31</span> → <span class="new">35</span> damage</div>`);
  }
  return card('EDIT &amp; BUILD', `<div class="h3">CHOOSE EDITED FILES</div><div class="sub" style="margin:4px 0 8px">Open the item in UAssetGUI or export JSON, save a copy, then choose the edited file here.</div>
    <div class="eyebrow">Approach</div><div class="select" style="margin:5px 0 9px">A · UAssetGUI or JSON</div>
    <div class="eyebrow">1 · Edited item (.uasset or .json)</div><div class="input" style="margin:5px 0 7px">No edited item file chosen (optional)</div>
    <div class="btn-grid three"><span class="btn small">CHOOSE UASSET</span><span class="btn small">IMPORT JSON</span><span class="btn small">OPEN UASSETGUI</span></div>
    <div class="sub" style="margin:7px 0">No edited item file chosen yet.</div>
    <div class="eyebrow">2 · Edited DataTable (optional)</div><div class="input" style="margin:5px 0 7px">No edited DataTable chosen</div>
    <div class="btn-grid"><span class="btn small">CHOOSE EDITED DATATABLE</span><span class="btn small">OPEN UASSETGUI</span></div>
    <div class="hint-box" style="margin-top:9px">UAssetGUI edits assets only; OFMT Studio builds the package. Originals are never overwritten. JSON covers structs, arrays, maps, enums, text and references.</div>`);
}

function compareCard(mode = 'empty') {
  if (mode === 'one') {
    return card('COMPARE · OLD → NEW', `<div class="between"><span class="sub">Staged DataTable change</span>${pill('1 CHANGE', 'gold')}</div>
      <div class="row" style="margin-top:8px"><span class="pill">STAT TABLE</span><span class="mono" style="font-size:9px">Rows[Assault_Auto_R_Ore_T03].DmgPB</span></div>
      <div class="between" style="margin-top:7px"><span class="old">31.0</span><span class="dim">→</span><span class="new">35.0</span><span class="pill gold">CHANGED</span></div>
      <div class="sub" style="margin-top:8px">Damage (close range) · staged preview only. No file changed.</div>`);
  }
  if (mode === 'two') {
    return card('COMPARE · OLD → NEW', `<div class="between"><span class="sub">2 changes · deploy verified</span>${pill('2 CHANGES', 'gold')}</div>
      <div class="row" style="margin-top:8px"><span class="pill">WEAPON</span><span class="mono" style="font-size:8.5px">Rarity</span><span class="spacer"></span><span class="old">Rare</span><span class="dim">→</span><span class="new">Epic</span></div>
      <div class="row" style="margin-top:6px"><span class="pill">STAT TABLE</span><span class="mono" style="font-size:8.5px">DmgPB</span><span class="spacer"></span><span class="old">31.0</span><span class="dim">→</span><span class="new">35.0</span></div>`);
  }
  if (mode === 'replace') {
    const rows = [
      ['ASSET FILE', 'WID_Assault_Auto_Athena_R_Ore_T03.uasset', 'WID_Shotgun_Standard_Athena_C_Ore_T03.uasset'],
      ['RARITY', 'Rare', 'Epic'],
      ['TIER', 'II', 'III'],
      ['STAT TABLE', 'Assault_Auto_R_Ore_T03', 'Shotgun_Standard_C_Ore_T03'],
      ['AMMO TYPE', 'AthenaAmmoDataRifles', 'AthenaAmmoDataShells'],
      ['DMG PB', '31.0', '42.0'],
      ['DMG MID', '28.0', '36.0'],
      ['FIRE RATE', '5.5', '1.5'],
      ['MAGAZINE', '30', '8'],
    ];
    return card('COMPARE · OLD → NEW', `<div class="between"><span class="sub">Approach C · replace with existing weapon</span>${pill('15 CHANGES', 'gold')}</div>
      <div class="input" style="margin:8px 0 6px">Replacement · Pump Shotgun · WID_Shotgun_Standard_Athena_C_Ore_T03</div>
      ${rows.map(([tag, oldV, newV]) => `<div style="padding:6px 0;border-bottom:1px solid var(--line-soft)"><div class="row between"><span class="pill">${tag}</span><span class="raw-line">${tag === 'ASSET FILE' ? 'sha kürzen…' : ''}</span></div><div class="row" style="margin-top:4px;gap:6px"><span class="old ellipsis" style="font-size:8.5px;max-width:44%">${oldV}</span><span class="dim">→</span><span class="new ellipsis" style="font-size:8.5px;max-width:46%">${newV}</span></div></div>`).join('')}
      <div class="scroll-hint">6 weitere Änderungen im Scrollbereich</div>`);
  }
  return card('COMPARE · OLD → NEW', `<div class="empty"><div class="h3" style="margin-bottom:5px">No changes to compare yet.</div>Choose an approach above. Old → new values appear here before anything is written.</div>`);
}

function datatableCard() {
  return card('DATATABLE', `<div class="sub">Create a new DataTable for the selected item with the standard schema prefilled, or link the item to an existing table row. New tables are plain .uasset/.uexp files under /Game/Athena/Items/&lt;Table&gt;; no cooking or pak is needed.</div>
    <div class="btn-grid"><span class="btn small">NEW DATATABLE</span><span class="btn small">LINK DATATABLE ROW</span></div>`);
}

function buildCard(deployed = true) {
  return card('BUILD &amp; DEPLOY', `
    <div class="eyebrow">MOD NAME</div><div class="input" style="margin:5px 0 8px"><strong>AssaultRifle_Premium</strong></div>
    <div class="row"><div class="select" style="flex:1">Classic (.pak) · *_P.pak</div><span class="pill green">READY</span></div>
    <div class="btn-col">
      <span class="btn ${deployed ? 'disabled' : 'primary'}">BUILD + DEPLOY · F9</span>
      <span class="btn ${deployed ? 'disabled' : ''}">BUILD PACKAGE</span>
      <span class="btn ${deployed ? 'disabled' : ''}">DEPLOY NEW FILES</span>
    </div>
    <div class="sub" style="margin-top:8px">Workspace: <span class="mono">/tmp/ofmt-render-build</span><br/>Paks target: <span class="mono">/tmp/ofmt-demo-paks</span></div>
    ${deployed ? `<div class="row" style="margin-top:8px">${dot()} <span class="green" style="font-size:10px">Deployed · AssaultRifle_Premium_P.pak · 3,559 bytes</span></div>` : ''}`);
}

function cookCard(compact = false) {
  return card('COOK ASSETS (UNREAL ENGINE)', `
    <div class="btn-grid"><span class="btn small">COOK &amp; PACKAGE</span><span class="btn small">COOK, PACK &amp; DEPLOY</span></div>
    <div class="sub" style="margin-top:9px">FortniteGame/Content → staged cook → Classic .pak</div>
    <div style="height:6px;border-radius:999px;background:#1d1d21;margin:9px 0;overflow:hidden"><div style="width:100%;height:100%;background:var(--green)"></div></div>
    <div class="row between"><span class="green" style="font-size:10px">Completed · 12 files cooked</span><span class="dim mono" style="font-size:8px">100%</span></div>
    <div class="divider"></div>
    ${kv('Paket', '<span class="mono">AssaultRifle_Premium_P.pak</span>')}
    ${!compact ? kv('Deploy target', '<span class="mono">/tmp/ofmt-demo-paks</span>') : ''}
    ${kv('Log', '<span class="mono">cook-20261217-1042.log</span>')}
    <div class="sub" style="margin-top:7px">Cook and pack finished. Review the log before deploying to a test build.</div>`);
}

function lastBuildCard() {
  return card('LAST BUILD', `
    <div class="between"><span class="h3">AssaultRifle_Premium</span>${pill('VERIFIED', 'green')}</div>
    <div class="divider"></div>
    ${kv('Workspace', '<span class="mono">/tmp/ofmt-render-build</span>')}
    ${kv('Output', '<span class="mono">AssaultRifle_Premium_P.pak</span>')}
    ${kv('Container', 'Classic · V8B · 4 files · 3,559 bytes')}
    ${kv('Built UTC', '2026-12-17 10:42:18')}
    <div class="log-box" style="margin-top:8px"><span class="ok">OK</span> Package verified: AssaultRifle_Premium_P.pak<br/><span class="ok">OK</span> 4 files read byte-for-byte<br/><span class="ok">OK</span> 7 verification checks passed<br/><span class="ok">OK</span> Deployed 1 file to /tmp/ofmt-demo-paks<br/>SHA-256 9f2c41b8a6d0e7f3…</div>`);
}

function activityCard(extra = '') {
  return card('ACTIVITY LOG', `<div class="log-box" style="max-height:112px">
    <span class="ok">10:42:19</span> Build verified · AssaultRifle_Premium_P.pak<br/>
    <span class="ok">10:42:19</span> Deploy · 1 file · 3,559 bytes<br/>
    <span class="dim">10:42:18</span> Read-back verified: 4 files, 2 changes<br/>
    <span class="dim">10:42:17</span> Package built · Classic · V8B<br/>
    ${extra || '<span class="dim">10:42:15</span> Cook finished · 12 files'}</div>`);
}

/* ---------- View 00 ---------- */
function view00() {
  const left = card('PROJECT', `<div class="between"><span class="h3">No project open</span>${pill('LOCAL CATALOG')}</div><div class="sub" style="margin:6px 0 9px">Open a folder to group assets into a project.</div><div class="btn-grid"><span class="btn primary small">OPEN PROJECT</span><span class="btn small">ADD FOLDER</span></div><div class="sub" style="margin-top:9px">Project options <span style="float:right">›</span></div>`) +
    card('LIBRARY', `${kv('All assets', '15')}${kv('Project assets', '0')}${kv('Favorites', '2')}${kv('Recent imports', '3')}`) +
    card('RECENT IMPORTS', [['WID_Assault_Auto_Athena_R_Or…', 'Item · UASSET · 2.1 KB'], ['WID_Shotgun_Standard_Athena_…', 'Item · UASSET · 2.0 KB'], ['Consumable_Medkit_Default', 'Item · UASSET · 1.7 KB']].map(([n, s]) => `<div class="row-item"><div class="icon-box">◇</div><div><div class="title-line ellipsis">${n}</div><div class="sub-line">${s}</div></div></div>`).join('')) +
    card('FOLDERS', `<div class="tree-line"><span class="caret">▾</span>▱ FortniteGame</div><div class="tree-line" style="padding-left:14px"><span class="caret">▾</span>▱ Content</div><div class="tree-line" style="padding-left:28px"><span class="caret">▸</span>▱ Athena</div><div class="tree-line" style="padding-left:42px"><span class="caret">▸</span>▱ Items</div><div class="tree-line" style="padding-left:56px"><span class="caret">▸</span>▱ Weapons</div>`, 'grow');

  const tiles = [
    ['ITEM', 'WID_Assault_Auto_Athena_…', 'UASSET', '2.1 KB', true, true],
    ['ITEM', 'WID_Shotgun_Standard_Ath…', 'UASSET', '2.0 KB', false, false],
    ['ITEM', 'Consumable_Medkit_Defaul…', 'UASSET', '1.7 KB', false, true],
    ['MESH', 'WID_Assault_Auto_Athena_…', 'OBJ', '2.0 KB', false, false],
    ['ITEM', 'Ammo_Rifle_Default.uasset', 'UASSET', '1.7 KB', false, false],
    ['ITEM', 'Trap_Floor_Default.uasset', 'UASSET', '1.7 KB', false, false],
    ['TEXTURE', 'WID_Assault_Auto_Athena_…', 'PNG', '139 B', false, false],
    ['ITEM', 'AthenaPickaxe_Default.uas…', 'UASSET', '1.8 KB', false, false],
    ['ITEM', 'WID_Assault_Auto_Athena_…', 'UASSET', '2.1 KB', false, false],
  ];
  const main = `<div class="page-head"><div><div class="eyebrow">WORKSPACE</div><div class="h1">Asset Library</div><div class="sub">15 assets</div></div><div class="actions">${btn('IMPORT FOLDER')}${btn('IMPORT FILES', 'primary')}</div></div>
    <div class="filters"><div class="input">⌕ <span>Search assets</span></div><div class="select">All types</div><div class="select">All formats</div><div class="select">Newest first</div><span class="btn small">↓</span><span class="btn small">GRID</span></div>
    <div class="card grow flush" style="padding:13px;background:#0f0f11"><div class="tile-grid">${tiles.map(([tag, name, fmt, size, selected, star]) => `<div class="tile ${selected ? 'selected' : ''}">${star ? '<span class="tile-star">★</span>' : ''}<div class="tile-art"><span class="glyph">${tag === 'MESH' ? '▣' : tag === 'TEXTURE' ? '▧' : '◇'}</span><span class="type-badge">${pill(tag)}</span></div><div class="tile-name">${name}</div><div class="tile-meta"><span>${fmt}</span><span>${size}</span></div></div>`).join('')}</div></div>`;
  const right = card('INSPECTOR', `<div class="inspector-art"><div class="glyph">◇</div><div class="cap">UASSET · ITEM</div></div><div class="h2">WID_Assault_Auto_Athena_R_Ore_T03.uasset</div><div class="sub break" style="font-size:8.5px;margin-top:4px">/tmp/ofmt-fixture-v2/source/FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uasset</div><div style="height:9px"></div>${btn('OPEN IN ITEM STUDIO', 'primary block')}<div class="btn-grid"><span class="btn small">3D PREVIEW</span><span class="btn small">EXPORT FBX</span></div><div class="row between sub" style="margin-top:8px"><span>FAVORITED</span><span>REVEAL</span><span>REMOVE</span></div><div style="height:8px"></div>${btn('ASSIGN TO PROJECT', 'disabled block')}`) +
    card('FILE', `${kv('Format', 'UASSET')}${kv('Type', 'Item')}${kv('Size', '2.1 KB')}${kv('Imported', '2026-12-16 12:42')}${kv('Status', '<span class="green">Ready</span>')}${kv('Project', '—')}${kv('SHA-256', '<span class="mono">1411803fc24bab97…</span>')}`) +
    card('', `<div class="collapsed-row" style="margin:0;border:0;padding:0">ITEM DETAILS <span>›</span></div>`) + card('', `<div class="collapsed-row" style="margin:0;border:0;padding:0">MATERIALS &amp; TEXTURES <span>›</span></div>`) + card('', `<div class="collapsed-row" style="margin:0;border:0;padding:0">SOURCE &amp; LICENSE <span>›</span></div>`);
  return shell({ active: 'Library', left, main, right, footerLeft: 'Ready', footerRight: 'Unreal Engine not detected · LOCAL FILES ONLY · OFMT · PHASE 5 · 0.5.0' });
}

/* ---------- Views 01, 03, 04, 05, 10 (Item Studio shell) ---------- */
function view01() {
  const left = inventorySidebar();
  const main = `${itemHeaderCard()}${viewportPanel()}${propertiesCard(false, 'none', '31')}`;
  const right = `${editBuildCard('A')}${compareCard('empty')}${datatableCard()}`;
  return shell({ active: 'Item Studio', left, main, right, footerLeft: 'Loaded 15 item(s): 8 weapons &amp; gameplay, 6 cosmetics (readable), 14 supported, 5 with 3D model, 8 with icon, 14 with linked DataTable row.' });
}

function view03() {
  const left = inventorySidebar();
  const main = `${itemHeaderCard('35')}${viewportPanel(false, '', '35', '192.5')}${propertiesCard(false, 'DmgPB', '35')}`;
  const right = `<div class="card"><div class="card-title"><span>NEXT STEP</span><span class="right">03 / 04</span></div><div class="between"><span class="h3">Review the diff</span>${pill('READY', 'gold')}</div><div class="sub" style="margin-top:5px">DmgPB <span class="old">31</span> → <span class="new">35</span> · 1 staged change in the DataTable row.</div></div>
    ${editBuildCard('B')}${compareCard('one')}<div class="card"><div class="btn-col" style="margin-top:0"><span class="btn primary">BUILD + DEPLOY · F9</span><span class="btn">BUILD PACKAGE</span><span class="btn">DEPLOY NEW FILES</span></div></div>`;
  return shell({ active: 'Item Studio', left, main, right, footerLeft: 'Staged 1 change · nothing written yet' });
}

function view04() {
  const left = inventorySidebar();
  const main = `<div class="page-head"><div><div class="eyebrow">ITEM STUDIO</div><div class="h1" style="font-size:24px">Assault Rifle</div><div class="sub">Deployed · AssaultRifle_Premium_P.pak</div></div><div class="actions">${pill('DEPLOYED', 'green')}${pill('2 CHANGES', 'gold')}</div></div>${viewportPanel(false, '', '35', '192.5')}${propertiesCard(false, 'DmgPB', '35')}`;
  const right = `<div class="card"><div class="card-title"><span>NEXT STEP</span><span class="right">04 / 04</span></div><div class="between"><span class="h3">Deployed</span>${dot()}${pill('DONE', 'green')}</div><div class="sub" style="margin-top:5px">All build and deploy buttons are disabled until an input changes. The green status dot confirms the deploy.</div></div>
    ${compareCard('two')}${datatableCard()}${buildCard(true)}${cookCard()}<div style="min-height:2px"></div>${lastBuildCard()}`;
  return shell({ active: 'Item Studio', left, main, right, footerLeft: 'Deployed AssaultRifle_Premium_P.pak · 3,559 bytes', footerRight: 'LOCAL FILES ONLY · OFMT · PHASE 5 · 0.5.0' });
}

function view05() {
  const left = inventorySidebar();
  const main = `${itemHeaderCard()}${viewportPanel()}${propertiesCard(false, 'DmgPB', '31')}`;
  const right = `<div class="card"><div class="card-title"><span>NEXT STEP</span><span class="right">REPLACE</span></div><div class="between"><span class="h3">Review the diff</span>${pill('15 CHANGES', 'gold')}</div><div class="sub" style="margin-top:5px">Approach C · replace Assault Rifle with Pump Shotgun. Review all 15 changes before building.</div></div>
    ${compareCard('replace')}<div class="card"><div class="btn-col" style="margin-top:0"><span class="btn primary">BUILD + DEPLOY · F9</span><span class="btn">BUILD PACKAGE</span></div></div>`;
  return shell({ active: 'Item Studio', left, main, right, footerLeft: 'Replacement staged · Pump Shotgun · 15 changes' });
}

function view10() {
  const left = inventorySidebar();
  const main = `${itemHeaderCard('35')}${viewportPanel(false, '', '35', '192.5')}${propertiesCard(false, 'DmgPB', '35')}`;
  const right = `${datatableCard()}${buildCard(false)}${cookCard()}${lastBuildCard()}<div style="min-height:2px"></div>${activityCard()}`;
  return shell({ active: 'Item Studio', left, main, right, footerLeft: 'Cook finished · ready to deploy', footerRight: 'LOCAL FILES ONLY · OFMT · PHASE 5 · 0.5.0' });
}

/* ---------- View 02 ---------- */
function view02() {
  return `<div class="window detail detail-02">
    <div class="detail-badge-bar"><span class="brand-mini"><span class="mono-box">O</span>OFMT VIEWPORT · ITEM CARD</span>${badge()}</div>
    ${viewportPanel(true, '')}
    ${watermark()}
  </div>`;
}

/* ---------- View 03b ---------- */
function view03b() {
  const rows = [
    ['Stat table row', 'WeaponStatHandle', 'table AthenaRangedWeapons · row Assault_Auto_R_Ore_T03', 'WEAPON', 'READ'],
    ['Rarity', 'Rarity', 'Rare', 'WEAPON', 'EDIT'],
    ['Item tier', 'Tier', 'III', 'WEAPON', 'EDIT'],
    ['Description', 'Description', 'Automatic assault rifle with steady recoil and medium range.', 'WEAPON', 'EDIT'],
    ['Ammunition type', 'AmmoType', 'AthenaAmmoDataRifles', 'WEAPON', 'EDIT'],
    ['Damage (close range)', 'DmgPB', '31.0', 'STAT TABLE', 'EDIT', true],
    ['Damage (mid range)', 'DmgMid', '28.0', 'STAT TABLE', 'EDIT'],
    ['Damage (long range)', 'DmgLong', '24.0', 'STAT TABLE', 'EDIT'],
    ['Fire rate', 'FiringRate', '5.5', 'STAT TABLE', 'EDIT'],
    ['Magazine size', 'ClipSize', '30', 'STAT TABLE', 'EDIT'],
  ];
  return `<div class="window detail detail-03b">
    <div class="detail-badge-bar"><span class="brand-mini"><span class="mono-box">O</span>OFMT · PROPERTIES · DATATABLE ROW</span>${badge()}</div>
    <div class="detail-head"><div><div class="eyebrow">PROPERTIES</div><div class="h2">23 of 23 properties · filter: DataTable row</div></div><span class="pill blue">STAT TABLE</span></div>
    <div class="prop-toolbar" style="padding:0 12px"><div class="input" style="flex:1">⌕ <span>Search properties, raw values, readable values</span></div><div class="select" style="width:126px">DataTable row</div></div>
    <div class="detail-table">${rows.map(([label, raw, val, role, mode, selected]) => `<div class="prop-row ${selected ? 'selected' : ''}"><div><div class="prop-name">${label}</div><div class="prop-label">${raw}</div></div><div class="prop-value"><span class="mono">${val}</span><div class="raw-line">raw: ${val}</div></div><div class="prop-side"><span class="pill">${role}</span>${pill(mode, mode === 'EDIT' ? 'gold' : '')}</div></div>`).join('')}</div>
    <div class="detail-foot"><span>OFMT · ITEM STUDIO</span><span>${PREVIEW}</span></div>
    ${watermark()}
  </div>`;
}

/* ---------- View 04b ---------- */
function view04b() {
  return `<div class="window detail detail-04b">
    <div class="detail-badge-bar" style="margin:-12px -12px 0;flex:0 0 34px"><span class="brand-mini"><span class="mono-box">O</span>RIGHT COLUMN · DEPLOYED</span>${badge()}</div>
    <div class="card"><div class="card-title"><span>NEXT STEP</span><span class="right">04 / 04</span></div><div class="between"><span class="h3">Deployed</span>${dot()}<span class="pill green">DONE</span></div><div class="sub" style="margin-top:5px">All build and deploy buttons are disabled until an input changes. Inputs: item, mode, container, mod name, workspace, edited files, replacement, custom asset.</div></div>
    ${compareCard('two')}${datatableCard()}
    ${card('BUILD &amp; DEPLOY', `
      <div class="eyebrow">MOD NAME</div><div class="input" style="margin:5px 0 7px"><strong>AssaultRifle_Premium</strong></div>
      <div class="row"><div class="select" style="flex:1">Classic (.pak) · *_P.pak</div><span class="pill green">VERIFIED</span></div>
      <div style="margin-top:8px">${kv('Workspace', '<span class="mono">/tmp/ofmt-render-build</span>')}${kv('Paks target', '<span class="mono">/tmp/ofmt-demo-paks</span>')}</div>
      <div class="btn-col"><span class="btn disabled">BUILD + DEPLOY · F9</span><span class="btn disabled">BUILD PACKAGE</span><span class="btn disabled">DEPLOY NEW FILES</span></div>
      <div class="sub" style="margin-top:7px">Mod name, container and output paths are locked after a successful build. Change any input to build again.</div>`)}
    ${cookCard()}
    ${card('LAST BUILD', `<div class="between"><span class="h3">AssaultRifle_Premium</span><span class="pill green">VERIFIED</span></div><div class="divider"></div>${kv('Output', '<span class="mono">AssaultRifle_Premium_P.pak</span>')}${kv('Container', 'Classic · V8B · 4 files · 3,559 bytes')}${kv('Built UTC', '2026-12-17 10:42:18')}${kv('Output SHA-256', '<span class="mono">9f2c41b8a6d0e7f3…</span>')}<div class="log-box" style="margin-top:8px"><span class="ok">OK</span> Package verified: AssaultRifle_Premium_P.pak<br/><span class="ok">OK</span> 4 files read byte-for-byte<br/><span class="ok">OK</span> 7 verification checks passed<br/><span class="ok">OK</span> 2 changes staged from DataTable + item<br/><span class="dim">Log: /tmp/ofmt-render-build/build.log</span></div>`)}
    ${card('DEPLOY RESULT', `<div class="row"><span class="pill green">DEPLOYED</span><span class="h3">AssaultRifle_Premium_P.pak</span></div><div class="divider"></div>${kv('Target', '<span class="mono">/tmp/ofmt-demo-paks</span>')}${kv('Size', '3,559 bytes')}${kv('SHA-256', '<span class="mono">9f2c41b8a6d0e7f3…</span>')}${kv('Files', '1 deployed · existing targets untouched')}<div class="notice" style="margin-top:8px">Green status dot: deploy finished and read-back matches the local package.</div>`)}
    ${card('PACKAGE CONTENTS', `<div class="log-box" style="max-height:none"><span class="ok">FILE</span> FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uasset · 1,948 B<br/><span class="ok">FILE</span> FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uexp · 512 B<br/><span class="ok">FILE</span> FortniteGame/Content/Athena/Items/Weapons/AthenaRangedWeapons.uasset · 733 B<br/><span class="ok">FILE</span> FortniteGame/Content/Athena/Items/Weapons/AthenaRangedWeapons.uexp · 366 B</div><div class="sub" style="margin-top:7px">4 files · 3,559 bytes · Classic pak V8B · read byte-for-byte after packing.</div>`)}
    ${card('VERIFICATION CHECKS', `<div class="log-box" style="max-height:none"><span class="ok">PASS</span> Package signature and footer<br/><span class="ok">PASS</span> 4 file entries listed in the index<br/><span class="ok">PASS</span> 4 files read back byte-for-byte<br/><span class="ok">PASS</span> 7 verification checks passed<br/><span class="ok">PASS</span> Rarity Rare → Epic applied in WID<br/><span class="ok">PASS</span> DmgPB 31.0 → 35.0 applied in row<br/><span class="ok">PASS</span> Original source files untouched<br/><span class="ok">PASS</span> No existing target file overwritten</div>`)}
    ${card('DEPLOY &amp; ROLLBACK', `${kv('Deploy target', '<span class="mono">/tmp/ofmt-demo-paks</span>')}${kv('Deployed file', '<span class="mono">AssaultRifle_Premium_P.pak</span>')}${kv('Backup', '<span class="mono">rollback/AssaultRifle_Premium_P.pak.bak</span>')}${kv('Existing targets', 'none overwritten · 0 conflicts')}${kv('Deploy log', '<span class="mono">deploy-20261217-1042.log</span>')}${kv('Read-back', '<span class="green">match · 3,559 bytes</span>')}<div class="hint-box" style="margin-top:8px">Rollback restores the previous file from the backup folder. The source workspace and the original game files stay untouched.</div>`)}
    ${card('ACTIVITY LOG', `<div class="log-box" style="max-height:none"><span class="dim">10:42:08</span> Cook started · 12 asset files queued<br/><span class="dim">10:42:11</span> Staged FortniteGame/Content tree<br/><span class="dim">10:42:13</span> Unreal cook finished · 0 errors<br/><span class="dim">10:42:15</span> Packed 4 files into Classic V8B pak<br/><span class="dim">10:42:17</span> Package verified · 7 checks passed<br/><span class="dim">10:42:18</span> Staged Rarity and DmgPB changes<br/><span class="dim">10:42:18</span> Backup and deploy target checked<br/><span class="ok">10:42:19</span> Deployed AssaultRifle_Premium_P.pak<br/><span class="ok">10:42:19</span> Read-back verified · 3,559 bytes<br/><span class="ok">10:42:19</span> Build and deploy complete · all buttons locked</div>`)}
    <div class="scroll-hint">— END OF BUILD &amp; DEPLOY —</div>
    ${watermark()}
  </div>`;
}

/* ---------- Workbench views 06, 06b, 06c, 06d, 08 ---------- */
function wbSidebar(mode = 'props') {
  return card('SOURCE', `<div class="row between"><span class="h3 ellipsis">AthenaRangedWeapons.uasset</span>${pill('UE 4.26', 'blue')}</div><div class="sub break" style="font-size:8.5px;margin-top:4px">/tmp/ofmt-fixture-v2/source/FortniteGame/Content/Athena/Items/Weapons/AthenaRangedWeapons.uasset</div><div class="btn-grid"><span class="btn small">OPEN / REOPEN</span><span class="btn small">CHANGE ENGINE</span></div><div class="divider"></div>${kv('Engine version', 'UE 4.26')}${kv('.usmap', 'Auto-detect · none needed')}${kv('Map overrides', '1 · OfmtTracks')}${kv('Overview', 'DataTableExport · 2 rows · 13 columns')}${kv('Read-only', 'false')}<div class="btn-col"><span class="btn small">NEW DATATABLE (.UASSET)</span><span class="btn small">COPY ENTRY</span><span class="btn small">PASTE ENTRY</span><span class="btn small">REPLACE REFERENCES…</span><span class="btn small">BATCH REPLACE REFERENCES IN FOLDER…</span><span class="btn small">PATCH .USMAP…</span><span class="btn small">COMPARE / CHECK .USMAP</span></div>`) +
    card('PROPERTY TYPES · 27 KINDS', `<div class="sub" style="margin-bottom:7px">Single source of truth in <span class="mono">UAssetPropertyTypeCatalog</span>.</div><div class="type-list">${['Bool', 'Byte', 'Int', 'Int8', 'Int16', 'Int64', 'UInt16', 'UInt32', 'UInt64', 'Float', 'Double', 'Enum', 'Name', 'String', 'Text', 'Object', 'SoftObject', 'SoftObjectPath', 'Struct', 'RawStruct', 'Array', 'Set', 'Map', 'GameplayTagContainer', 'Delegate', 'MulticastDelegate', 'FieldPath'].map(k => `<span class="type-chip">${k}</span>`).join('')}</div>`) +
    (mode === 'tables' || mode === 'diff' ? card('DATA TABLE TOOLS', `<div class="btn-col"><span class="btn small">EXPORT CSV</span><span class="btn small">IMPORT CSV</span><span class="btn small">EXPORT JSON</span><span class="btn small">IMPORT JSON</span><span class="btn small">VALIDATE TABLE</span><span class="btn small">RENAME / DELETE COLUMN</span><span class="btn small">RENAME / DUPLICATE ROW</span></div>`) : '') +
    card('MAP STRUCT TYPE OVERRIDES', `<div class="input"><span class="mono" style="font-size:9px">OfmtTracks = OfmtTrackKey:OfmtTrackSettings</span></div><div class="sub" style="margin-top:6px">Optional overrides for MapProperty&lt;Struct, Struct&gt;. Values round-trip byte-identically when unchanged.</div>`);
}

function wbTabs(active) {
  const tabs = ['PROPERTIES', 'JSON', 'DIFF', 'HEADER', 'NAMES', 'IMPORTS', 'EXPORTS', 'CONTAINER'];
  return `<div class="wb-tabs">${tabs.map(t => `<span class="wb-tab ${t === active ? 'active' : ''}">${t}</span>`).join('')}</div>`;
}

function wbToolbar(extra = '') {
  return `<div class="wb-toolbar"><span class="btn small">UNDO · Ctrl+Z</span><span class="btn small">REDO · Ctrl+Y</span><span class="btn small">COPY</span><span class="btn small">PASTE</span><span class="btn small">HIDE READ-ONLY</span><span class="btn small">+ ROW</span><span class="btn small">+ COLUMN</span><span class="spacer"></span>${extra || '<span class="badge-ro">DATA TABLE · 2 ROWS × 13 COLS</span>'}</div>`;
}

function dtTree(selected = 'DmgPB') {
  const fields = [
    ['DmgPB', 'FloatProperty', '35.0', 'row 0'], ['DmgMid', 'FloatProperty', '24.0', 'row 0'], ['DmgLong', 'FloatProperty', '22.0', 'row 0'],
    ['DmgMaxRange', 'FloatProperty', '20.0', 'row 0'], ['FiringRate', 'FloatProperty', '5.5', 'row 0'], ['ClipSize', 'IntProperty', '30', 'row 0'],
    ['ReloadTime', 'FloatProperty', '2.2', 'row 0'], ['MaxSpareAmmo', 'IntProperty', '150', 'row 0'], ['Spread', 'FloatProperty', '2.0', 'row 0'],
    ['SpreadDownsights', 'FloatProperty', '1.0', 'row 0'], ['CartridgePerFire', 'IntProperty', '1', 'row 0'], ['BulletsPerCartridge', 'IntProperty', '1', 'row 0'],
    ['Durability', 'FloatProperty', '150.0', 'row 0'],
  ];
  return `<div class="wb-tree">
    <div class="wb-row head"><span class="name">ROW / FIELD</span><span class="type">TYPE</span><span class="val" style="color:var(--muted)">VALUE</span><span class="tag">NOTE</span></div>
    <div class="wb-row"><span class="name"><span class="dim">▾</span> Assault_Auto_R_Ore_T03</span><span class="type">Struct · FortRangedWeaponStats</span><span class="val gray">13 fields</span><span class="tag">ROW 0</span></div>
    ${fields.map(([name, type, val, note]) => `<div class="wb-row ${name === selected ? 'selected' : ''}"><span class="name" style="padding-left:16px">${name}</span><span class="type">${type}</span><span class="val">${val}</span><span class="tag">${note}</span></div>`).join('')}
    <div class="wb-row"><span class="name"><span class="dim">▸</span> Shotgun_Standard_C_Ore_T03</span><span class="type">Struct · FortRangedWeaponStats</span><span class="val gray">13 fields</span><span class="tag">ROW 1</span></div>
    <div class="scroll-hint">2 rows × 13 columns · every field editable · + ROW / + COLUMN / ADD FIELD</div>
  </div>`;
}

function wbRight(selected = 'DmgPB', value = '35', lastOp = 'Set Rows[Assault_Auto_R_Ore_T03].Fields[DmgPB] = 35.0') {
  return card('SELECTED ROW', `<div class="between"><span class="h3">${selected}</span>${pill('EDITABLE', 'gold')}</div><div class="sub" style="margin-top:3px">Assault_Auto_R_Ore_T03 · FloatProperty · row 0</div>
    <div class="eyebrow" style="margin-top:10px">VALUE</div><div class="field-box"><span>${value}</span><span style="font-size:8px;color:var(--dim)">float · current 35.0</span></div>
    <div class="btn-col"><span class="btn primary small">APPLY VALUE</span><div class="btn-grid"><span class="btn small">ADD FIELD</span><span class="btn small">DUPLICATE</span><span class="btn small">DELETE</span></div></div>
    <div class="divider"></div><div class="h3">LINK DATATABLE ROW</div><div class="sub" style="margin-top:4px">Set or create a <span class="mono">DataTableRowHandle</span> on an export so an item points at a row in this table. The row must exist; the table itself is never modified by the link.</div>
    <div class="btn-col"><span class="btn small">LINK DATATABLE ROW…</span><span class="btn small">EXPORT CSV / JSON</span></div>
    <div class="divider"></div><div class="eyebrow">LAST OPERATION</div><div class="sub" style="margin-top:4px">${lastOp}</div>
    <div class="divider"></div><div class="eyebrow">ACTIVITY LOG</div><div class="log-box" style="margin-top:6px">OPEN · AthenaRangedWeapons.uasset (UE 4.26)<br/>SELECT · Rows[0].Fields[0] DmgPB<br/>EDIT · 31.0 → 35.0 (staged)<br/>UNDO stack: 1 · REDO stack: 0</div>`);
}

function view06_variant(tab, kind) {
  const isJson = kind === 'json';
  const isContainer = kind === 'container';
  const isDiff = kind === 'diff';
  const isTables = kind === 'tables';
  let center;
  if (isJson) {
    center = `<div class="code-panel"><span class="dim">{</span>
  <span class="key">"Name"</span>: <span class="str">"AthenaRangedWeapons"</span>,
  <span class="key">"Class"</span>: <span class="str">"DataTable"</span>,
  <span class="key">"Rows"</span>: {
    <span class="key">"Assault_Auto_R_Ore_T03"</span>: {
      <span class="key">"DmgPB"</span>: <span class="n">35.0</span>,
      <span class="key">"DmgMid"</span>: <span class="n">24.0</span>,
      <span class="key">"DmgLong"</span>: <span class="n">22.0</span>,
      <span class="key">"DmgMaxRange"</span>: <span class="n">20.0</span>,
      <span class="key">"FiringRate"</span>: <span class="n">5.5</span>,
      <span class="key">"ClipSize"</span>: <span class="n">30</span>,
      <span class="key">"ReloadTime"</span>: <span class="n">2.2</span>,
      <span class="key">"MaxSpareAmmo"</span>: <span class="n">150</span>,
      <span class="key">"Spread"</span>: <span class="n">2.0</span>,
      <span class="key">"SpreadDownsights"</span>: <span class="n">1.0</span>,
      <span class="key">"CartridgePerFire"</span>: <span class="n">1</span>,
      <span class="key">"BulletsPerCartridge"</span>: <span class="n">1</span>,
      <span class="key">"Durability"</span>: <span class="n">150.0</span>
    },
    <span class="key">"Shotgun_Standard_C_Ore_T03"</span>: { <span class="dim">… 13 fields …</span> }
  }
}</div>`;
    center = wbTabs('JSON') + wbToolbar('<span class="badge-ro">READ-ONLY VIEW</span>') + center;
  } else if (isContainer) {
    center = wbTabs('CONTAINER') + wbToolbar('<span class="badge-ro">READ-ONLY VIEW</span>') + `<div class="wb-tree">
      <div class="wb-row head"><span class="name">CONTAINER ENTRY</span><span class="type">KIND</span><span class="val" style="color:var(--muted)">VALUE</span><span class="tag">NOTE</span></div>
      ${[['Package', 'Package', 'AthenaRangedWeapons', 'PKG'], ['NameMap[0]', 'Name', 'None', '#0'], ['NameMap[1]', 'Name', 'AthenaRangedWeapons', '#1'], ['NameMap[2]', 'Name', 'DataTable', '#2'], ['Import[-#1]', 'Import', 'Class /Script/Engine.DataTable', '-1'], ['Export[+#0]', 'DataTableExport', 'AthenaRangedWeapons · Rows=2', '+0'], ['Soft Object Path List', 'SoftObjectPath', '2 entries', 'TERM']].map(([n, t, v, tag]) => `<div class="wb-row"><span class="name mono" style="font-size:9px">${n}</span><span class="type">${t}</span><span class="val gray">${v}</span><span class="tag">${tag}</span></div>`).join('')}
      <div class="hint-box" style="margin-top:10px">Container view is read-only. Name map entries are numbered by index; imports show negative indices, exports positive indices.</div></div>`;
  } else if (isDiff) {
    center = wbTabs('DIFF') + wbToolbar('<span class="badge-ro">COMPARE · 3 CHANGED · 1 ADDED · 1 UNCHANGED</span>') +
      `<div class="wb-toolbar"><div class="input" style="flex:1">⌕ <span>Dmg</span></div><span class="btn small">COMPARE WITH…</span><span class="btn small">CLEAR</span><span class="row" style="margin-left:6px">${check('Only changed')}</span></div>
      <div style="padding:7px 12px">
      ${[['CHANGED', 'Rows.Assault_Auto_R_Ore_T03.DmgPB', '31.0', '35.0'], ['CHANGED', 'Rows.Assault_Auto_R_Ore_T03.FiringRate', '5.5', '5.8'], ['CHANGED', 'Rows.Shotgun_Standard_C_Ore_T03.ClipSize', '8', '10'], ['ADDED', 'Rows.Shotgun_Standard_C_Ore_T03.Notes', '—', 'Tuned'], ['UNCHANGED', 'Rows.Assault_Auto_R_Ore_T03.DmgMid', '24.0', '24.0']].map(([tag, path, oldV, newV]) => `<div class="diff-row"><span class="pill ${tag === 'CHANGED' ? 'gold' : tag === 'ADDED' ? 'green' : ''}">${tag}</span><span class="path">${path}</span><span class="${tag === 'UNCHANGED' ? 'unchanged' : 'old'}">${oldV}</span><span class="dim">→</span><span class="${tag === 'UNCHANGED' ? 'unchanged' : 'new'}">${newV}</span></div>`).join('')}
      </div><div class="hint-box" style="margin:8px 12px">Compare <span class="mono">AthenaRangedWeapons.uasset</span> against <span class="mono">AthenaRangedWeapons-copy.uasset</span>. Read-only view; nothing is written.</div>`;
  } else {
    const help = isTables ? `<div class="help-strip"><strong>DataTable workflow:</strong> 2 rows · up to 13 columns · field names come from the row struct. Next: edit cells, add rows/columns, export CSV/JSON or validate.</div>` : '';
    center = wbTabs('PROPERTIES') + wbToolbar(isTables ? '<span class="badge-ro">+ ROW · + COLUMN · 2 ROWS × 13 COLS</span>' : '') + help + dtTree(isTables ? 'Notes' : 'DmgPB');
  }
  const right = wbRight(isTables ? 'Notes' : 'DmgPB', isTables ? 'Tuned' : '35', isTables ? "Added Float column 'Notes' to 2 row(s) at Rows[0]/Fields[13]" : 'Set Rows[Assault_Auto_R_Ore_T03].Fields[DmgPB] = 35.0');
  const left = wbSidebar(isTables ? 'tables' : isDiff ? 'diff' : 'props');
  const main = `<div class="card" style="padding-bottom:10px"><div class="row between"><div><div class="eyebrow">UASSET WORKBENCH</div><div class="h2" style="margin-top:2px">AthenaRangedWeapons.uasset</div><div class="sub">DataTable · UE 4.26 · 2 rows × 13 columns</div></div><div class="row">${pill('PROPERTIES', 'blue')}${pill('READ-BACK VERIFIED', 'green')}</div></div></div>
    <div class="card flush grow">${center}</div>`;
  return shell({ active: 'UAsset', left, main, right, footerLeft: kind === 'tables' ? 'Ready · staged column Notes' : 'Ready · UAsset Workbench', footerRight: 'LOCAL FILES ONLY · OFMT · PHASE 5 · 0.5.0' });
}
function view06() { return view06_variant('PROPERTIES', 'props'); }
function view06b() { return view06_variant('JSON', 'json'); }
function view06c() { return view06_variant('CONTAINER', 'container'); }
function view06d() { return view06_variant('DIFF', 'diff'); }
function view08() { return view06_variant('PROPERTIES', 'tables'); }

/* ---------- Settings views 07, 09 ---------- */
function settingsSidebar(active) {
  return card('WORKSPACE', `<div class="row-item ${active === 'appearance' ? 'selected' : ''}"><div class="icon-box">◐</div><div><div class="title-line">Design</div><div class="sub-line">Theme · Accent · Density</div></div></div><div class="row-item"><div class="icon-box">⌘</div><div><div class="title-line">Numbers</div><div class="sub-line">Highlight · Accent</div></div></div><div class="row-item"><div class="icon-box">◈</div><div><div class="title-line">Viewport</div><div class="sub-line">Grid · Profile · Rotation</div></div></div><div class="row-item"><div class="icon-box">▣</div><div><div class="title-line">Layout &amp; Startup</div><div class="sub-line">Sidebar · Default workspace</div></div></div><div class="row-item"><div class="icon-box">⊞</div><div><div class="title-line">UAsset Workbench</div><div class="sub-line">Expand mode · Read-only</div></div></div><div class="row-item"><div class="icon-box">⌂</div><div><div class="title-line">Paths &amp; Tools</div><div class="sub-line">13 paths · Detect · Save</div></div></div>`, 'grow') +
    card('SETTINGS FILE', `<div class="mono break" style="font-size:9px;color:var(--blue)">AppData\\Local\\OFMT\\settings.json</div><div class="sub" style="margin-top:6px">Shared by OFMT App and CLI. Legacy OnyxStudio settings migrate automatically once.</div>`);
}

function view07() {
  const left = settingsSidebar('appearance');
  const main = `<div class="page-head"><div><div class="eyebrow">MODE · SETTINGS</div><div class="h1">Settings</div><div class="sub">UI settings · saved to <span class="mono" style="color:var(--blue)">AppData\\Local\\OFMT\\settings.json</span></div></div><div class="actions">${pill('ACTIVE TAB · SETTINGS', 'blue')}</div></div>
    <div class="settings-grid">
      <div class="settings-card"><div class="card-title">DESIGN</div><div class="between" style="margin:7px 0"><span class="sub">Theme</span><span class="seg"><span class="on">Black</span><span>Graphite</span></span></div><div class="between" style="margin:7px 0"><span class="sub">Accent</span><span class="seg"><span class="on">Neutral</span><span>Ice</span></span></div><div class="swatch-row" style="margin-top:9px">${['#f5f5f7', '#8ac7e8', '#f2c879', '#86c99a', '#e58a8a'].map(c => `<span class="swatch" style="background:${c}"></span>`).join('')}</div></div>
      <div class="settings-card"><div class="card-title">TYPE &amp; DENSITY</div><div class="between" style="margin:7px 0"><span class="sub">Font size</span><span class="seg"><span class="on">Normal</span><span>Compact</span></span></div><div class="between" style="margin:7px 0"><span class="sub">Density</span><span class="seg"><span class="on">Normal</span><span>Tight</span></span></div><div class="hint-box">Fixed widths and heights stay stable so the viewport and game card never overlap.</div></div>
      <div class="settings-card"><div class="card-title">NUMBERS</div>${check('Highlight numbers in values and logs')}<div class="between" style="margin:7px 0"><span class="sub">Accent color</span><span class="seg"><span class="on">Ice</span><span>Mint</span><span>Gold</span></span></div><div class="row" style="margin-top:8px"><span class="sub">Preview</span><span class="spacer"></span><span class="old">31.0</span><span class="dim">→</span><span class="new">35.0</span><span class="num">137.88</span></div><div class="hint-box">Diff colors stay semantic: old red, new gold. Number accent only applies to editable values.</div></div>
      <div class="settings-card"><div class="card-title">VIEWPORT</div>${check('Show viewport grid')}<div class="between" style="margin:7px 0"><span class="sub">Lighting profile</span><span class="seg"><span class="on">Studio</span><span>Flat</span></span></div>${check('Auto-rotate model', false)}<div class="hint-box">Grid and lighting are preview hints only; they never modify the asset.</div></div>
      <div class="settings-card"><div class="card-title">LAYOUT &amp; STARTUP</div><div class="between" style="margin:7px 0"><span class="sub">Sidebar width</span><span class="input" style="width:84px;justify-content:center"><strong class="mono">264 px</strong></span></div><div class="between" style="margin:7px 0"><span class="sub">Default workspace</span><span class="select" style="width:130px">Library</span></div>${check('Remember last open workspace')}<div class="hint-box">LastWorkspace is always stored; the default is only used on a fresh profile.</div></div>
      <div class="settings-card"><div class="card-title">UASSET WORKBENCH</div><div class="between" style="margin:7px 0"><span class="sub">Expand mode</span><span class="seg"><span class="on">Default</span><span>All</span><span>None</span></span></div>${check('Remember expand/collapse per asset')}${check('Hide read-only rows')}<div class="hint-box">Undo/redo keeps 20 steps per open asset; value edits store a delta snapshot.</div></div>
    </div>
    <div class="card" style="margin-top:14px"><div class="card-title"><span>PATHS &amp; TOOLS</span><span class="right">8 set · 5 auto-detect · follows below</span></div><div class="sub">Fortnite path · Paks folder · FModel · UAssetGUI · Blender · Unreal Editor · UE 4.23 · Retoc · Repak · vgmstream · Retrac mods · Descriptions · Cook output</div><div class="row" style="margin-top:10px"><span class="pill">13 FIELDS</span><span class="pill gold">8 SET</span><span class="pill">5 AUTO-DETECT</span></div></div>`;
  return shell({ active: 'SETTINGS', left, main, two: true, footerLeft: 'Settings · unsaved changes preview', footerRight: 'AppData\\Local\\OFMT\\settings.json · OFMT · PHASE 5 · 0.5.0' });
}

function view09() {
  const left = settingsSidebar('paths');
  const fields = [
    ['Fortnite path', 'C:\\Fortnite\\FortniteGame', 'Folder found', 'folder'],
    ['Paks folder', 'C:\\Fortnite\\Content\\Paks', 'Folder found', 'folder'],
    ['FModel', 'C:\\Tools\\FModel\\FModel.exe', 'File found', 'found'],
    ['UAssetGUI', 'C:\\Tools\\UAssetGUI\\UAssetGUI.exe', 'File found', 'found'],
    ['Blender', 'C:\\Program Files\\Blender Foundation\\5.2\\blender.exe', 'File found', 'found'],
    ['Unreal Editor', 'C:\\UE_4.26\\Engine\\Binaries\\Win64\\UE4Editor-Cmd.exe', 'File found', 'found'],
    ['UE 4.23', '', 'Not set', ''],
    ['Retoc', 'C:\\Tools\\retoc\\retoc.exe', 'File found', 'found'],
    ['Repak', 'C:\\Tools\\repak\\repak.exe', 'File found', 'found'],
    ['vgmstream', '', 'Not set', ''],
    ['Retrac mods', '', 'Not set', ''],
    ['Descriptions', '', 'Not set', ''],
    ['Cook output', '', 'Not set', ''],
  ];
  const main = `<div class="page-head"><div><div class="eyebrow">MODE · SETTINGS</div><div class="h1">Paths &amp; Tools</div><div class="sub">13 path fields · 8 set · 5 empty (auto-detect)</div></div><div class="actions">${pill('SETTINGS', 'blue')}</div></div>
    <div class="card"><div class="card-title"><span>UASSET WORKBENCH</span><span class="right">end of card above</span></div><div class="row between"><span class="sub">Expand mode Default · remember expand/collapse per asset · hide read-only rows</span><span class="seg"><span class="on">Default</span><span>All</span><span>None</span></span></div></div>
    <div class="card grow"><div class="card-title"><span>PATHS &amp; TOOLS</span><span class="right">8 set · 5 auto-detect</span></div>
      <div style="display:grid;grid-template-columns:1fr 1fr;gap:0 18px">${fields.map(([label, val, status, cls]) => `<div class="field-row"><span class="field-label">${label}</span><div class="input" style="padding:6px 8px;font-size:9px"><span class="ellipsis ${val ? '' : 'dim'}" style="color:${val ? 'var(--text)' : 'var(--dim)'}">${val || 'Auto-detect'}</span></div><span class="field-status ${cls}">${status}</span><span class="btn small">BROWSE…</span></div>`).join('')}</div>
      <div class="row" style="margin-top:10px">${btn('DETECT TOOLS')}${btn('CLEAR ALL')}${pill('DETECTED 2 PATH(S) AS SUGGESTIONS', 'green')}</div>
      <div class="hint-box" style="margin-top:9px">Detected 2 path(s) as suggestions. Paths can also be set with <span class="mono">OFMT_*</span> environment variables; old <span class="mono">ONYXSTUDIO_*</span> values remain readable as fallback.</div>
      <div class="save-bar"><span class="btn primary">SAVE SETTINGS</span><span class="btn">RESET DEFAULTS</span><span class="btn">CLOSE</span><span class="spacer"></span><span class="sub">Saved to AppData\\Local\\OFMT\\settings.json</span></div>
    </div>`;
  return shell({ active: 'SETTINGS', left, main, two: true, footerLeft: 'Settings · 13 fields · 2 suggestions', footerRight: 'AppData\\Local\\OFMT\\settings.json · OFMT · PHASE 5 · 0.5.0' });
}

const VIEWS = {
  '00-asset-library': view00,
  '01-inventar': view01,
  '02-viewport-item-karte': view02,
  '03-eigenschaften': view03,
  '03b-eigenschaften-detail': view03b,
  '04-build-deploy': view04,
  '04b-build-deploy-detail': view04b,
  '05-ersetzen': view05,
  '06-uasset-workbench': view06,
  '06b-uasset-workbench-json': view06b,
  '06c-uasset-workbench-container': view06c,
  '06d-uasset-workbench-diff': view06d,
  '07-ui-settings': view07,
  '08-datatable-workflow': view08,
  '09-paths-settings': view09,
  '10-cook-datatable': view10,
};

function renderView(name) {
  const key = name || new URLSearchParams(location.search).get('view') || '00-asset-library';
  const view = VIEWS[key];
  if (!view) throw new Error(`Unknown preview view: ${key}`);
  document.getElementById('app').innerHTML = view();
  window.__previewView = key;
  window.__previewReady = true;
}

window.renderView = renderView;
if (typeof location !== 'undefined' && location.search.includes('view=')) {
  renderView();
}
