// Draws the numbered points over the page. It stays in a closed corner of its own, so the page's style does not reach it.
(() => {
  if (window !== window.top || window.__segni) return;
  const say = (m) => window.chrome?.webview?.postMessage(m);
  let items = [], selected = null, scale = 1, host, layer, line, last = '';
  const place = (el, style) => Object.assign(el.style, style);
  const find = (at) => { try { return at ? document.querySelector(at) : null; } catch { return null; } };

  function start() {
    host = document.createElement('div');
    place(host, { all: 'initial', position: 'absolute', left: '0', top: '0', width: '0', height: '0', zIndex: '2147483647' });
    const inside = host.attachShadow({ mode: 'closed' });
    layer = document.createElement('div');
    line = document.createElement('div');
    place(line, { position: 'fixed', height: '0', pointerEvents: 'none', display: 'none', borderTop: '1.5px solid #151515', boxShadow: '0 0 0 .5px #ffffffb0' });
    inside.append(layer, line);
    document.documentElement.append(host);
    addEventListener('scroll', follow, { capture: true, passive: true });
    addEventListener('resize', draw);
    // Pages move while photos and fonts arrive.
    setInterval(() => { if (items.length && shape() !== last) draw(); }, 400);
  }
  const shape = () => items.map((i) => { const r = find(i.at)?.getBoundingClientRect(); return r ? [r.left + scrollX, r.top + scrollY, r.width, r.height].map(Math.round) : '-'; }).join('|') + scale;

  function draw() {
    if (!host?.isConnected) { if (!document.documentElement) return; start(); }
    last = shape();
    layer.replaceChildren();
    const used = [], base = host.getBoundingClientRect(), k = scale;
    for (const i of items) {
      const el = find(i.at), r = el?.getBoundingClientRect();
      if (!r || r.width < 1 || r.height < 1) continue;
      const color = i.serious ? '#B3261E' : '#8F4A06', x = r.left - base.left, y = r.top - base.top, mine = i.key === selected;
      if (mine) {
        const box = document.createElement('div');
        place(box, { position: 'absolute', left: x - 3 * k + 'px', top: y - 3 * k + 'px', width: r.width + 6 * k + 'px', height: r.height + 6 * k + 'px', border: `${2 * k}px solid ${color}`, borderRadius: 4 * k + 'px', background: color + '14', boxSizing: 'border-box', pointerEvents: 'none' });
        layer.append(box);
      }
      // Above the corner, so as not to cover the text; beside it when there is no room above.
      const above = y + base.top + scrollY > 24 * k;
      let px = Math.max(4 * k, x - (above ? 16 : 30) * k), py = Math.max(4 * k, y - (above ? 23 : 6) * k);
      while (used.some((u) => Math.abs(u[0] - px) < 28 * k && Math.abs(u[1] - py) < 26 * k)) px += 30 * k;
      used.push([px, py]);
      const pin = document.createElement('button');
      pin.textContent = i.number;
      pin.title = i.title;
      place(pin, { position: 'absolute', left: px + 'px', top: py + 'px', minWidth: 26 * k + 'px', height: 26 * k + 'px', padding: `0 ${6 * k}px`, border: '0', margin: '0', borderRadius: [13, 13, 13, 3].map((v) => v * k + 'px').join(' '), background: color, color: '#fff', font: `600 ${13 * k}px/${26 * k}px "Segoe UI",sans-serif`, textAlign: 'center', cursor: 'pointer', boxShadow: `0 0 0 ${2 * k}px #fff,0 0 0 ${(mine ? 4 : 2) * k}px ${mine ? '#151515' : '#fff'},0 ${2 * k}px ${6 * k}px ${2 * k}px #0005` });
      pin.addEventListener('click', (e) => { e.preventDefault(); e.stopPropagation(); say({ tipo: 'scelto', key: i.key }); });
      if (mine) pin.dataset.mine = '1';
      layer.append(pin);
    }
    follow();
  }

  function follow() {
    const pin = layer?.querySelector('[data-mine]'), r = pin?.getBoundingClientRect(), y = r ? r.top + r.height / 2 : -1;
    const shown = r && y > 0 && y < innerHeight;
    if (line) place(line, shown ? { display: 'block', left: r.right + 3 * scale + 'px', right: '0', top: y + 'px' } : { display: 'none' });
    say({ tipo: 'linea', y: shown ? y : -1 });
  }

  Object.defineProperty(window, '__segni', { value: {
    set(list, key, k, move) {
      items = list; selected = key; scale = k;
      draw();
      const el = find(items.find((i) => i.key === key)?.at);
      if (move && el) {
        const r = el.getBoundingClientRect();
        if (r.top < 40 || r.bottom > innerHeight - 20) el.scrollIntoView({ block: r.height > innerHeight * 0.7 ? 'start' : 'center', inline: 'nearest', behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'instant' : 'smooth' });
      }
      return !key || !!el && el.getBoundingClientRect().width > 0;
    }
  } });
})();
