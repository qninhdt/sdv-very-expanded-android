let manifest = null;
let cacheBust = Date.now();
let activeView = 'gallery'; // 'gallery' | 'detail'
let activeGroup = 'all';
let activeNpc = null;
let activeOutfit = null;
let activeFrameIdx = 0;
let activeBg = localStorage.getItem('ps_bg') || 'dark';
let activeZoom = Number(localStorage.getItem('ps_zoom') || 256);
let leftSource = 'orig'; // 'orig' | 'oho'
let rightSource = 'design'; // 'design' | 'output'
let mobCompareMode = 'after'; // 'after' | 'before' | 'split'
let currentSpec = null;

const el = (id) => document.getElementById(id);
const isMobile = () => window.matchMedia('(max-width: 768px)').matches;

function initTheme() {
  const saved = localStorage.getItem('ps_theme') || 'dark';
  document.documentElement.dataset.theme = saved;
}

function toggleTheme() {
  const next = document.documentElement.dataset.theme === 'dark' ? 'light' : 'dark';
  document.documentElement.dataset.theme = next;
  localStorage.setItem('ps_theme', next);
}

function spriteBox(src, cols, rows, frame, sizePx, title = '') {
  const box = document.createElement('div');
  box.className = 'art-box';
  box.style.width = `${sizePx}px`;
  box.style.height = `${sizePx}px`;
  const img = document.createElement('img');
  img.src = `${src}?v=${cacheBust}`;
  img.alt = title;
  img.loading = 'lazy';
  img.style.width = `${cols * 100}%`;
  img.style.height = `${rows * 100}%`;
  img.style.left = `${-(frame % cols) * 100}%`;
  img.style.top = `${-Math.floor(frame / cols) * 100}%`;
  box.append(img);
  return box;
}

function filteredNpcs() {
  if (!manifest) return [];
  const q = el('search-input').value.trim().toLowerCase();
  const st = el('status-filter').value;
  return manifest.npcs.filter((n) => {
    if (activeGroup !== 'all' && n.group !== activeGroup) return false;
    if (q && !n.name.toLowerCase().includes(q) && !n.mod.toLowerCase().includes(q)) return false;
    if (st === 'has_l2' && n.designedOutfits <= 1) return false;
    if (st === 'l1_only' && n.designedOutfits !== 1) return false;
    if (st === 'has_l3' && n.doneOutfits === 0) return false;
    return true;
  });
}

function renderTabs() {
  const container = el('group-tabs');
  container.replaceChildren();

  const totalNpcs = manifest.npcs.length;
  const doneOutfits = manifest.npcs.reduce((s, n) => s + n.doneOutfits, 0);
  const designedOutfits = manifest.npcs.reduce((s, n) => s + n.designedOutfits, 0);
  const totalOutfits = manifest.npcs.reduce((s, n) => s + n.totalOutfits, 0);
  el('global-stats').textContent = `${totalNpcs} NPC · ${designedOutfits}/${totalOutfits} L1+L2 · ${doneOutfits} L3`;

  const makeTab = (id, label, count) => {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'group-tab';
    btn.setAttribute('aria-pressed', String(activeGroup === id));
    btn.innerHTML = `<span>${label}</span><span class="count">${count}</span>`;
    btn.onclick = () => {
      activeGroup = id;
      renderTabs();
      renderGallery();
    };
    return btn;
  };

  container.append(makeTab('all', 'Tất cả', totalNpcs));
  for (const g of manifest.groups) {
    const count = manifest.npcs.filter((n) => n.group === g.id).length;
    container.append(makeTab(g.id, g.label, count));
  }
}

function renderGallery() {
  const grid = el('gallery-grid');
  grid.replaceChildren();
  const list = filteredNpcs();
  el('gallery-empty').hidden = list.length > 0;
  const tilePx = isMobile() ? 96 : 128;

  for (const npc of list) {
    const def = npc.outfits.find((o) => o.key === 'default') || npc.outfits[0];
    const card = document.createElement('button');
    card.type = 'button';
    card.className = 'npc-card';
    card.setAttribute('role', 'listitem');

    const stage = document.createElement('div');
    stage.className = `npc-card-stage bg-${activeBg}`;
    if (def.output && def.outputMeta) {
      stage.append(spriteBox(def.output, def.outputMeta.columns, def.outputMeta.rows, def.outputMeta.frames[0] || 0, tilePx, npc.name));
    } else if (def.design) {
      stage.append(spriteBox(def.design, 1, 1, 0, tilePx, npc.name));
    } else {
      const m = def.originalMeta;
      stage.append(spriteBox(def.original, m.columns, m.rows, m.frames[0] || 0, tilePx, npc.name));
    }

    const badge = document.createElement('span');
    if (npc.doneOutfits > 0) {
      badge.className = 'layer-badge l3';
      badge.textContent = `L3 ${npc.doneOutfits}/${npc.totalOutfits}`;
    } else if (npc.designedOutfits > 1) {
      badge.className = 'layer-badge l2';
      badge.textContent = `L2 ${npc.designedOutfits}/${npc.totalOutfits}`;
    } else if (npc.designedOutfits === 1) {
      badge.className = 'layer-badge l1';
      badge.textContent = 'L1';
    }
    if (badge.textContent) stage.append(badge);

    const foot = document.createElement('div');
    foot.className = 'npc-card-foot';
    foot.innerHTML = `
      <div class="npc-card-name">${npc.name}</div>
      <div class="npc-card-meta">
        <span class="npc-card-mod">${npc.mod}</span>
        <span>${npc.totalOutfits} bộ</span>
      </div>`;

    card.append(stage, foot);
    card.onclick = () => openDetail(npc);
    grid.append(card);
  }
}

function showView(view) {
  activeView = view;
  el('view-gallery').hidden = view !== 'gallery';
  el('view-detail').hidden = view !== 'detail';
  el('mobile-dock').hidden = view !== 'detail';
  if (view === 'gallery') {
    window.scrollTo({ top: 0, behavior: 'instant' });
  } else {
    window.scrollTo({ top: 0, behavior: 'instant' });
  }
}

async function openDetail(npc) {
  cacheBust = Date.now();
  activeNpc = npc;
  showView('detail');
  updateNpcNavState();

  el('char-name').textContent = npc.name;
  el('char-meta').textContent = `${npc.mod} · ${npc.age} · ${npc.designedOutfits}/${npc.totalOutfits} Master · ${npc.doneOutfits} Sheet L3`;

  const badges = el('char-badges');
  badges.replaceChildren();
  if (npc.romanceable) {
    const b = document.createElement('span');
    b.className = 'badge rom';
    b.textContent = 'Romanceable';
    badges.append(b);
  }
  if (npc.hasOhoRef) {
    const b = document.createElement('span');
    b.className = 'badge oho';
    b.textContent = 'Oho Ref';
    badges.append(b);
  }

  // Open spec automatically on desktop, collapse on mobile
  el('spec-details').open = !isMobile();

  try {
    const res = await fetch(`${npc.specPath}?v=${cacheBust}`);
    currentSpec = await res.json();
  } catch {
    currentSpec = null;
  }

  renderOutfitGrid(npc);
  const preferred = npc.outfits.find((o) => o.key === 'default') || npc.outfits[0];
  selectOutfit(preferred);
}

function updateNpcNavState() {
  const list = filteredNpcs();
  const idx = list.findIndex((n) => activeNpc && n.id === activeNpc.id);
  const total = list.length;
  const label = idx >= 0 ? `${idx + 1} / ${total}` : '—';
  el('npc-index-pill').textContent = label;
  el('mob-pos').textContent = idx >= 0 ? `Lưới (${idx + 1}/${total})` : 'Thư viện';

  const prevDisabled = idx <= 0;
  const nextDisabled = idx < 0 || idx >= total - 1;
  el('desk-prev-npc').disabled = prevDisabled;
  el('desk-next-npc').disabled = nextDisabled;
  el('mob-prev').disabled = prevDisabled;
  el('mob-next').disabled = nextDisabled;
}

function stepNpc(delta) {
  const list = filteredNpcs();
  const idx = list.findIndex((n) => activeNpc && n.id === activeNpc.id);
  if (idx < 0) return;
  const target = list[idx + delta];
  if (target) openDetail(target);
}

function renderOutfitGrid(npc) {
  const grid = el('outfit-grid');
  grid.replaceChildren();
  el('outfit-count').textContent = `${npc.designedOutfits}/${npc.totalOutfits} Master`;
  const thumbPx = isMobile() ? 72 : 96;

  for (const o of npc.outfits) {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = `outfit-card ${o.design || o.output ? '' : 'is-pending'}`;
    btn.dataset.key = o.key;
    btn.setAttribute('role', 'listitem');

    const thumb = document.createElement('div');
    thumb.className = `outfit-thumb bg-${activeBg}`;
    if (o.output && o.outputMeta) {
      thumb.append(spriteBox(o.output, o.outputMeta.columns, o.outputMeta.rows, o.outputMeta.frames[0] || 0, thumbPx, o.label));
    } else if (o.design) {
      thumb.append(spriteBox(o.design, 1, 1, 0, thumbPx, o.label));
    } else {
      const m = o.originalMeta;
      thumb.append(spriteBox(o.original, m.columns, m.rows, m.frames[0] || 0, thumbPx, o.label));
    }

    const dot = document.createElement('span');
    dot.className = `outfit-tag ${o.status}`;
    thumb.append(dot);

    const foot = document.createElement('div');
    foot.className = 'outfit-foot';
    const subTag = o.output ? 'L3' : (o.design ? 'L2' : 'Gốc');
    foot.innerHTML = `<span>${o.label}</span><span class="outfit-sub">${subTag}</span>`;

    btn.append(thumb, foot);
    btn.onclick = () => selectOutfit(o);
    grid.append(btn);
  }
}

function selectOutfit(outfit) {
  activeOutfit = outfit;
  activeFrameIdx = 0;
  leftSource = 'orig';
  rightSource = outfit.output ? 'output' : 'design';

  for (const b of el('outfit-grid').querySelectorAll('.outfit-card')) {
    b.setAttribute('aria-pressed', String(b.dataset.key === outfit.key));
  }

  el('dl-orig').href = outfit.original;
  if (outfit.design) {
    el('dl-design').href = outfit.design;
    el('dl-design').hidden = false;
  } else {
    el('dl-design').hidden = true;
  }
  if (outfit.output) {
    el('dl-out').href = outfit.output;
    el('dl-out').hidden = false;
  } else {
    el('dl-out').hidden = true;
  }

  // Left toggle (Original vs Oho Ref)
  const hasOho = Boolean(outfit.oho && outfit.ohoMeta);
  el('left-toggle').hidden = !hasOho;
  updateToggleButtons('left', leftSource);

  // Right toggle (Master Design vs Sheet L3 Output)
  const hasBothRight = Boolean(outfit.design && outfit.output);
  el('right-toggle').hidden = !hasBothRight;
  updateToggleButtons('right', rightSource);

  // Expression strip
  const strip = el('expr-grid');
  strip.replaceChildren();
  const origM = outfit.originalMeta;
  origM.frames.forEach((slot, idx) => {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'expr-btn';
    btn.title = `Slot ${slot}`;
    const thumb = document.createElement('div');
    thumb.className = `expr-thumb bg-${activeBg}`;
    if (outfit.output && outfit.outputMeta && outfit.outputMeta.frames.includes(slot)) {
      thumb.append(spriteBox(outfit.output, outfit.outputMeta.columns, outfit.outputMeta.rows, slot, 56));
    } else {
      thumb.append(spriteBox(outfit.original, origM.columns, origM.rows, slot, 56));
    }
    const idxLbl = document.createElement('span');
    idxLbl.className = 'expr-idx';
    idxLbl.textContent = String(slot).padStart(2, '0');
    btn.append(thumb, idxLbl);
    btn.onclick = () => renderFrame(idx);
    strip.append(btn);
  });

  renderFrame(0);
  renderSpec();
}

function updateToggleButtons(side, val) {
  const attr = side === 'left' ? 'data-left' : 'data-right';
  for (const b of document.querySelectorAll(`[${attr}]`)) {
    b.setAttribute('aria-pressed', String(b.getAttribute(attr) === val));
  }
}

function effectiveZoom() {
  if (isMobile()) {
    if (mobCompareMode === 'split') {
      return Math.min(156, Math.floor((window.innerWidth - 52) / 2));
    }
    return Math.min(256, window.innerWidth - 56);
  }
  return activeZoom;
}

function renderFrame(idx) {
  const frames = activeOutfit.originalMeta.frames;
  activeFrameIdx = Math.max(0, Math.min(idx, frames.length - 1));
  const slot = frames[activeFrameIdx];
  const zoom = effectiveZoom();

  el('expr-pos').textContent = `${activeFrameIdx + 1} / ${frames.length}`;
  el('prev-expr').disabled = activeFrameIdx === 0;
  el('next-expr').disabled = activeFrameIdx === frames.length - 1;

  for (const [i, btn] of Array.from(el('expr-grid').children).entries()) {
    btn.setAttribute('aria-pressed', String(i === activeFrameIdx));
  }

  // Left stage
  if (leftSource === 'oho' && activeOutfit.oho && activeOutfit.ohoMeta) {
    const om = activeOutfit.ohoMeta;
    const ohoSlot = om.frames.includes(slot) ? slot : om.frames[0];
    el('left-label').textContent = 'Oho Davi Ref';
    el('orig-dim').textContent = `${om.width}×${om.height}`;
    el('stage-left').replaceChildren(spriteBox(activeOutfit.oho, om.columns, om.rows, ohoSlot, zoom));
  } else {
    const m = activeOutfit.originalMeta;
    el('left-label').textContent = `Gốc (${activeOutfit.label})`;
    el('orig-dim').textContent = `${m.width}×${m.height}`;
    el('stage-left').replaceChildren(spriteBox(activeOutfit.original, m.columns, m.rows, slot, zoom));
  }

  // Right stage (Focal Primary)
  if (rightSource === 'output' && activeOutfit.output && activeOutfit.outputMeta) {
    const om = activeOutfit.outputMeta;
    el('right-label').textContent = 'Sheet L3 (128×128)';
    el('right-dim').textContent = `${om.width}×${om.height}`;
    if (om.frames.includes(slot)) {
      el('stage-right').replaceChildren(spriteBox(activeOutfit.output, om.columns, om.rows, slot, zoom));
    } else {
      el('stage-right').innerHTML = '<p class="stage-empty">Chưa có frame cho slot này</p>';
    }
  } else if (activeOutfit.design) {
    el('right-label').textContent = `Master (${activeOutfit.label})`;
    el('right-dim').textContent = '128×128';
    el('stage-right').replaceChildren(spriteBox(activeOutfit.design, 1, 1, 0, zoom));
  } else {
    el('right-label').textContent = `Master (${activeOutfit.label})`;
    el('right-dim').textContent = 'Chưa sinh';
    el('stage-right').innerHTML = '<p class="stage-empty">Chưa sinh Layer 2 cho trang phục này</p>';
  }
}

function renderSpec() {
  const body = el('spec-body');
  if (!currentSpec) {
    body.innerHTML = '<p class="muted">Chưa có character.json</p>';
    return;
  }
  const ds = currentSpec.designSpec || {};
  const rawSpec = (currentSpec.outfits && currentSpec.outfits[activeOutfit.key]) || {};
  const outfitSpec = rawSpec.mirrorOf && currentSpec.outfits && currentSpec.outfits[rawSpec.mirrorOf]
    ? currentSpec.outfits[rawSpec.mirrorOf]
    : rawSpec;
  const mirrorNote = rawSpec.mirrorOf ? ` (Mirror của ${rawSpec.mirrorOf})` : '';
  const outfitTxt = outfitSpec.outfit || outfitSpec.notes || '—';
  const accTxt = outfitSpec.accessories || '—';
  const hairTxt = outfitSpec.hairStyle || ds.hair || '—';
  const bustTxt = outfitSpec.bust || ds.bustSize || '—';
  const bodyPoseTxt = outfitSpec.bodyPose || outfitSpec.pose || ds.pose || '—';
  const handPoseTxt = outfitSpec.handPose || '—';
  const exprTxt = outfitSpec.expression || (ds.expressions && ds.expressions[0]) || '—';
  body.innerHTML = `
    <div class="spec-item"><h3>Trang phục (${activeOutfit.label}${mirrorNote})</h3><p>${outfitTxt}</p></div>
    <div class="spec-item"><h3>Phụ kiện</h3><p>${accTxt}</p></div>
    <div class="spec-item"><h3>Kiểu tóc</h3><p>${hairTxt}</p></div>
    <div class="spec-item"><h3>Dáng ngực &amp; Độ tuổi</h3><p>${ds.ageBracket || currentSpec.age} · ${bustTxt}</p></div>
    <div class="spec-item"><h3>Body Pose</h3><p>${bodyPoseTxt}</p></div>
    <div class="spec-item"><h3>Hand / Arm Pose</h3><p>${handPoseTxt}</p></div>
    <div class="spec-item"><h3>Biểu cảm &amp; Ánh mắt</h3><p>${exprTxt}</p></div>
  `;
}

function applyBackdrop(bg) {
  activeBg = bg;
  localStorage.setItem('ps_bg', bg);
  for (const s of document.querySelectorAll('.stage, .npc-card-stage, .outfit-thumb, .expr-thumb')) {
    s.classList.remove('bg-checker', 'bg-dark', 'bg-light');
    s.classList.add(`bg-${bg}`);
  }
  for (const b of document.querySelectorAll('[data-bg]')) {
    b.setAttribute('aria-pressed', String(b.dataset.bg === bg));
  }
}

function applyZoom(px) {
  activeZoom = Number(px);
  localStorage.setItem('ps_zoom', String(activeZoom));
  for (const b of document.querySelectorAll('[data-zoom]')) {
    b.setAttribute('aria-pressed', String(Number(b.dataset.zoom) === activeZoom));
  }
  if (activeView === 'detail' && activeOutfit) renderFrame(activeFrameIdx);
}

async function loadManifest(keepSelection = false) {
  cacheBust = Date.now();
  const res = await fetch(`manifest.json?v=${cacheBust}`);
  manifest = await res.json();
  renderTabs();
  renderGallery();
  applyBackdrop(activeBg);
  applyZoom(activeZoom);

  if (keepSelection && activeView === 'detail' && activeNpc) {
    const refreshed = manifest.npcs.find((n) => n.id === activeNpc.id);
    if (refreshed) {
      const prevKey = activeOutfit?.key;
      await openDetail(refreshed);
      const match = refreshed.outfits.find((o) => o.key === prevKey);
      if (match) selectOutfit(match);
    }
  }
}

// Event bindings
initTheme();
el('theme-btn').addEventListener('click', toggleTheme);
el('brand-home').addEventListener('click', () => showView('gallery'));
el('back-to-grid').addEventListener('click', () => showView('gallery'));
el('mob-grid').addEventListener('click', () => showView('gallery'));
el('reload-btn').addEventListener('click', () => loadManifest(true));
el('search-input').addEventListener('input', renderGallery);
el('status-filter').addEventListener('change', renderGallery);
el('prev-expr').addEventListener('click', () => renderFrame(activeFrameIdx - 1));
el('next-expr').addEventListener('click', () => renderFrame(activeFrameIdx + 1));
el('desk-prev-npc').addEventListener('click', () => stepNpc(-1));
el('desk-next-npc').addEventListener('click', () => stepNpc(1));
el('mob-prev').addEventListener('click', () => stepNpc(-1));
el('mob-next').addEventListener('click', () => stepNpc(1));

for (const b of document.querySelectorAll('[data-bg]')) {
  b.addEventListener('click', () => applyBackdrop(b.dataset.bg));
}
for (const b of document.querySelectorAll('[data-zoom]')) {
  b.addEventListener('click', () => applyZoom(b.dataset.zoom));
}
for (const b of document.querySelectorAll('[data-left]')) {
  b.addEventListener('click', () => {
    leftSource = b.dataset.left;
    updateToggleButtons('left', leftSource);
    renderFrame(activeFrameIdx);
  });
}
for (const b of document.querySelectorAll('[data-right]')) {
  b.addEventListener('click', () => {
    rightSource = b.dataset.right;
    updateToggleButtons('right', rightSource);
    renderFrame(activeFrameIdx);
  });
}
for (const b of document.querySelectorAll('[data-mob-mode]')) {
  b.addEventListener('click', () => {
    mobCompareMode = b.dataset.mobMode;
    el('compare-stage').dataset.mobMode = mobCompareMode;
    for (const btn of document.querySelectorAll('[data-mob-mode]')) {
      btn.setAttribute('aria-pressed', String(btn.dataset.mobMode === mobCompareMode));
    }
    if (activeOutfit) renderFrame(activeFrameIdx);
  });
}

document.addEventListener('keydown', (e) => {
  if (e.target.tagName === 'INPUT' || e.target.tagName === 'SELECT') return;
  if (activeView !== 'detail') return;
  if (e.key === 'Escape') showView('gallery');
  else if (e.key === 'ArrowLeft') renderFrame(activeFrameIdx - 1);
  else if (e.key === 'ArrowRight') renderFrame(activeFrameIdx + 1);
  else if (e.key === 'ArrowUp' || e.key === 'k') { e.preventDefault(); stepNpc(-1); }
  else if (e.key === 'ArrowDown' || e.key === 'j') { e.preventDefault(); stepNpc(1); }
});

window.addEventListener('resize', () => {
  if (activeView === 'detail' && activeOutfit) renderFrame(activeFrameIdx);
});

loadManifest();
