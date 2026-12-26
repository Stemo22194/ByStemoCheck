// Before the page starts: keeps its errors, and remembers which elements a script listens to.
(() => {
  if (window !== window.top) return;
  const heard = { errors: [], failed: [], on: new WeakMap() };
  Object.defineProperty(window, '__ascolto', { value: heard, enumerable: false });
  const add = EventTarget.prototype.addEventListener;
  EventTarget.prototype.addEventListener = function (type, ...rest) {
    try {
      if (type === 'submit' || type === 'click') {
        const at = this || window;
        if (!heard.on.has(at)) heard.on.set(at, new Set());
        heard.on.get(at).add(type);
      }
    } catch { /* The page goes on as if nothing were there. */ }
    return add.call(this, type, ...rest);
  };
  add.call(window, 'error', (e) => {
    if (e.target && e.target !== window) {
      const url = e.target.src || e.target.href;
      if (/^(LINK|SCRIPT)$/.test(e.target.tagName) && url && heard.failed.length < 50) heard.failed.push(String(url));
    } else if (e.message && e.message !== 'Script error.' && heard.errors.length < 20) heard.errors.push(String(e.message).slice(0, 300));
  }, true);
  add.call(window, 'unhandledrejection', (e) => {
    const text = e.reason && e.reason.message;
    if (text && e.reason.name !== 'AbortError' && heard.errors.length < 20) heard.errors.push(String(text).slice(0, 300));
  });
})();
