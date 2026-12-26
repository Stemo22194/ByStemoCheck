// What a visitor would find in the page. Reads and scrolls: it never clicks, writes or sends.
async () => {
  const wait = (ms) => new Promise((done) => setTimeout(done, ms));
  const heard = window.__ascolto || { errors: [], failed: [], on: new WeakMap() };
  const root = document.documentElement;
  for (const image of document.images) if (image.loading === 'lazy') image.loading = 'eager';
  for (let y = 0; y < root.scrollHeight && y < 20000; y += innerHeight * 0.8) { scrollTo({ top: y, behavior: 'instant' }); await wait(60); }
  await Promise.race([Promise.all([document.fonts.ready, ...[...document.images].map((i) => i.complete ? 0 : new Promise((d) => { i.onload = i.onerror = d; }))]), wait(5000)]);
  scrollTo({ top: 0, left: 0, behavior: 'instant' });
  await wait(250);

  const clean = (t) => (t || '').replace(/\s+/g, ' ').trim();
  const path = (el) => {
    const parts = [];
    for (; el && el !== root; el = el.parentElement) {
      if (el.id && /^[A-Za-z][\w-]*$/.test(el.id) && document.querySelectorAll('#' + el.id).length === 1) { parts.unshift('#' + el.id); return parts.join('>'); }
      let n = 1;
      for (let s = el.previousElementSibling; s; s = s.previousElementSibling) if (s.tagName === el.tagName) n++;
      parts.unshift(`${el.tagName.toLowerCase().replace(/[^a-z0-9-]/g, '\\$&')}:nth-of-type(${n})`);
    }
    return 'html>' + parts.join('>');
  };
  const name = (el) => el.tagName.toLowerCase() + (typeof el.className === 'string' && el.className.trim() ? '.' + el.className.trim().split(/\s+/)[0] : el.id ? '#' + el.id : '');
  const seen = (el) => {
    if (!el.checkVisibility || !el.checkVisibility({ opacityProperty: true, visibilityProperty: true })) return false;
    const r = el.getBoundingClientRect();
    return r.width > 1 && r.height > 1 && r.right + scrollX > 0 && r.bottom + scrollY > 0;
  };
  const meta = (key) => document.querySelector(`meta[name="${key}" i],meta[property="${key}" i]`)?.getAttribute('content') ?? null;
  const listens = (el, type) => { for (let e = el; e; e = e.parentNode) if (heard.on.get(e)?.has(type)) return true; return !!heard.on.get(window)?.has(type); };

  // ---- Links
  const links = [...document.querySelectorAll('a[href],area[href]')].slice(0, 1500).map((a) => {
    const raw = a.getAttribute('href');
    let lost = false;
    if (/^#./.test(raw) && raw !== '#top') {
      let id = raw.slice(1);
      try { id = decodeURIComponent(id); } catch { /* as written */ }
      // Paths such as #/menu belong to a script.
      lost = !/^[/!]/.test(id) && !document.getElementById(id) && !document.getElementsByName(id).length && !heard.on.get(a)?.has('click');
    }
    const handled = a.hasAttribute('onclick') || a.getAttribute('role') === 'button' || a.hasAttribute('aria-expanded') || a.hasAttribute('aria-controls') || [...a.attributes].some((x) => /^data-(bs-)?(toggle|target)/.test(x.name)) || !!heard.on.get(a)?.has('click');
    return { raw, url: a.href && a.href.baseVal === undefined ? a.href : '', text: clean(a.innerText || a.getAttribute('aria-label') || a.title || a.querySelector('img')?.alt).slice(0, 120), at: path(a), handled, lost };
  });

  // ---- Images. A picture not asked for yet is not a broken one.
  const images = [...document.images].filter((i) => (i.getAttribute('src') || i.srcset) && !/^data:/.test(i.currentSrc || i.src)).slice(0, 500).map((i) => {
    const r = i.getBoundingClientRect();
    return { raw: i.getAttribute('src') || i.currentSrc, url: i.currentSrc || i.src, at: path(i), broken: i.complete && i.naturalWidth === 0 && !/\.svg(\?|$)/i.test(i.currentSrc || i.src) || i.complete && i.naturalWidth === 0 && heardBroken(i), alt: i.hasAttribute('alt') || i.closest('[aria-hidden=true]') !== null || (r.width <= 2 && r.height <= 2) };
  });
  // An SVG without its own size may say zero even when it is fine: decoding tells.
  function heardBroken(i) { return i.dataset.checkBroken === '1'; }
  for (const [n, i] of [...document.images].filter((i) => (i.getAttribute('src') || i.srcset) && !/^data:/.test(i.currentSrc || i.src)).slice(0, 500).entries())
    if (i.complete && i.naturalWidth === 0 && !images[n].broken) images[n].broken = await i.decode().then(() => false, () => true);

  // ---- Texts
  const color = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
  const rgba = (text) => {
    const m = /^rgba?\(([\d.]+), ([\d.]+), ([\d.]+)(?:, ([\d.]+))?\)$/.exec(text);
    if (m) return [+m[1], +m[2], +m[3], m[4] === undefined ? 1 : +m[4]];
    // oklch, color() and the others: let the browser convert them.
    color.clearRect(0, 0, 1, 1); color.fillStyle = text; color.fillRect(0, 0, 1, 1);
    const d = color.getImageData(0, 0, 1, 1).data;
    return [d[0], d[1], d[2], d[3] / 255];
  };
  const over = (a, b) => [0, 1, 2].map((i) => a[i] * a[3] + b[i] * (1 - a[3])).concat(1);
  const hex = (c) => '#' + c.slice(0, 3).map((v) => Math.round(v).toString(16).padStart(2, '0')).join('').toUpperCase();
  const light = (c) => { const [r, g, b] = c.map((v) => { v /= 255; return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
  const ratio = (a, b) => { const x = light(a), y = light(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };

  // Whatever may lie behind a text without being one of its parents.
  const layers = [];
  for (const el of document.body ? document.body.querySelectorAll('*') : []) {
    const picture = /^(IMG|VIDEO|CANVAS|PICTURE|IFRAME|svg)$/.test(el.tagName);
    const s = getComputedStyle(el);
    if (picture || s.backgroundImage !== 'none' || (/absolute|fixed|sticky/.test(s.position) && rgba(s.backgroundColor)[3] > 0)) {
      const r = el.getBoundingClientRect();
      if (r.width > 1 && r.height > 1 && s.visibility !== 'hidden') layers.push({ el, r });
    }
    if (layers.length > 3000) break;
  }
  const behind = (el, r) => layers.some((l) => l.el !== el && !el.contains(l.el) && !l.el.contains(el) && l.r.left < r.right - 1 && l.r.right > r.left + 1 && l.r.top < r.bottom - 1 && l.r.bottom > r.top + 1);

  const pale = [], small = [], marks = [];
  let covered = 0;
  const provisional = /__[A-Z][A-Z0-9_]*(?::[a-z]+)?__|\{\{[^{}]{1,60}\}\}|\blorem ipsum\b|\[(?:inserisci|inserire|il tuo|la tua|nome|testo|da completare)\b[^\]]{0,40}\]|\bX{4,}\b|\bil tuo testo qui\b|\bTODO:|(?:\+39 ?)?\b0\d{1,3}[ /]?0{6,8}\b|\b[\w.-]+@(?:example|esempio|tuodominio|dominio)\.(?:com|it|org)\b/i;
  const texts = new Map();
  const walk = document.createTreeWalker(document.body || root, NodeFilter.SHOW_TEXT);
  while (walk.nextNode() && texts.size < 6000) {
    const el = walk.currentNode.parentElement, text = clean(walk.currentNode.data);
    if (text && el && !/^(SCRIPT|STYLE|NOSCRIPT|TEXTAREA|OPTION|TEMPLATE)$/.test(el.tagName) && !el.closest('svg')) texts.set(el, ((texts.get(el) || '') + ' ' + text).trim());
  }
  for (const [el, text] of texts) {
    if (!seen(el)) continue;
    const mark = provisional.exec(text);
    if (mark && marks.length < 60) marks.push({ at: path(el), text: mark[0] });
    const s = getComputedStyle(el), size = parseFloat(s.fontSize);
    if (size < 11.95 && text.length > 3 && small.length < 60) small.push({ at: path(el), text: text.slice(0, 120), size: Math.round(size * 10) / 10 });
    if (!/[\p{L}\p{N}]/u.test(text) || el.closest('[disabled],[aria-disabled=true]') || /text/.test(s.webkitBackgroundClip)) continue;
    // Outlined letters, and huge faint ones, are decoration.
    const strength = rgba(s.color)[3];
    if (parseFloat(s.webkitTextStrokeWidth) > 0 || strength < 0.05 || (strength < 0.35 && size > 60)) continue;
    let back = null, unsure = false;
    const pile = [];
    for (let e = el; e; e = e.parentElement) {
      const c = getComputedStyle(e);
      if (+c.opacity < 0.99 || c.mixBlendMode !== 'normal' || c.filter !== 'none') { unsure = true; break; }
      if (c.backgroundImage !== 'none') { unsure = true; break; }
      const b = rgba(c.backgroundColor);
      if (b[3] > 0) pile.push(b);
      if (b[3] >= 0.999) break;
    }
    if (unsure || behind(el, el.getBoundingClientRect())) { covered++; continue; }
    back = pile.reverse().reduce((under, c) => over(c, under), [255, 255, 255, 1]);
    const front = over(rgba(s.color), back), r = ratio(front, back), large = size >= 24 || (size >= 18.66 && +s.fontWeight >= 700);
    if (r < (large ? 3 : 4.5) - 0.02 && pale.length < 120) pale.push({ at: path(el), text: text.slice(0, 120), fore: hex(front), back: hex(back), ratio: r, large });
  }
  for (const el of document.querySelectorAll('[href*="__"],[src*="__"],[alt*="__"],[title*="__"],[content*="__"],[placeholder*="__"]')) {
    if (el.tagName === 'SCRIPT') continue;
    for (const a of ['href', 'src', 'alt', 'title', 'content', 'placeholder']) {
      const mark = /__[A-Z][A-Z0-9_]*(?::[a-z]+)?__/.exec(el.getAttribute(a) || '');
      if (mark && marks.length < 60 && !marks.some((m) => m.text === mark[0])) marks.push({ at: path(el), text: mark[0] });
    }
  }

  // ---- What does not fit. The first element that goes beyond the edge, not all those inside it.
  const wide = [];
  if (root.scrollWidth > root.clientWidth + 2) {
    const edge = root.clientWidth + 2;
    const cut = (el) => { for (let e = el.parentElement; e && e !== document.body && e !== root; e = e.parentElement) if (getComputedStyle(e).overflowX !== 'visible') return true; return false; };
    for (const el of document.body.querySelectorAll('*')) {
      const r = el.getBoundingClientRect();
      if (r.right + scrollX <= edge || r.width < 2 || getComputedStyle(el).position === 'fixed' || cut(el)) continue;
      const up = el.parentElement.getBoundingClientRect();
      if (el.parentElement !== document.body && up.right + scrollX > edge) continue;
      wide.push({ at: path(el), name: name(el), right: Math.round(r.right + scrollX) });
      if (wide.length === 5) break;
    }
  }

  // ---- Forms
  const forms = [...document.forms].map((f) => {
    const buttons = [...f.querySelectorAll('button,input[type=submit],input[type=button]')];
    return {
      at: path(f), action: f.getAttribute('action') || '',
      handled: f.hasAttribute('onsubmit') || listens(f, 'submit') || buttons.some((b) => b.hasAttribute('onclick') || b.hasAttribute('formaction') || heard.on.get(b)?.has('click')) || [...f.attributes].some((a) => /^(data-(netlify|wf|form)|netlify|hx-)/.test(a.name)),
      search: f.getAttribute('role') === 'search' || !!f.querySelector('input[type=search]') || (f.method === 'get' && f.querySelectorAll('input:not([type=hidden]):not([type=submit])').length === 1)
    };
  });

  const nav = performance.getEntriesByType('navigation')[0];
  return JSON.stringify({
    url: location.href, type: document.contentType, title: clean(document.title), description: meta('description'), lang: root.lang, viewport: meta('viewport'), robots: meta('robots'),
    ogTitle: meta('og:title'), ogImage: meta('og:image'), icon: !!document.querySelector('link[rel~="icon" i],link[rel="apple-touch-icon" i]'),
    text: (document.body?.innerText || '').slice(0, 200000), width: root.clientWidth, scrollWidth: root.scrollWidth, covered, loadMs: nav ? nav.loadEventEnd || nav.domContentLoadedEventEnd : 0,
    links, images, pale, small, wide, forms, marks, errors: [...new Set(heard.errors)], failed: heard.failed,
    langs: [...document.querySelectorAll("link[rel~=alternate][hreflang]")].map((l) => l.hreflang).filter((l) => l !== "x-default"), password: !!document.querySelector("input[type=password]"),
    frames: [...document.querySelectorAll('iframe[src]')].map((f) => f.src).filter((u) => /^https?:/.test(u))
  });
}
