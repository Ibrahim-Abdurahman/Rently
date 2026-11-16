/* Rently landing — runtime helpers: dynamic state styles + preloader */
(function () {
  function split(s) { var out = [], d = 0, q = null, cur = ''; for (var i = 0; i < s.length; i++) { var ch = s[i]; if (q) { cur += ch; if (ch === q) q = null; continue; } if (ch === '"' || ch === "'") { q = ch; cur += ch; continue; } if (ch === '(') d++; if (ch === ')') d--; if (ch === ';' && d === 0) { if (cur.trim()) out.push(cur.trim()); cur = ''; continue; } cur += ch; } if (cur.trim()) out.push(cur.trim()); return out; }
  function apply(el) {
    var v = el.getAttribute('data-dyn'); if (v == null || el.__dyn === v) return;
    var prev = el.__dynProps || {}, next = {};
    split(v).forEach(function (d) { var i = d.indexOf(':'); if (i < 1) return; var p = d.slice(0, i).trim(), val = d.slice(i + 1).trim(); if (!val || val.indexOf('{{') > -1) return; if (p === 'background' && /gradient\(/.test(val) && (function () { var cs = getComputedStyle(el); return cs.webkitBackgroundClip === 'text' || cs.backgroundClip === 'text'; })()) { el.style.removeProperty('background'); p = 'background-image'; }
      next[p] = 1; el.style.setProperty(p, val); });
    Object.keys(prev).forEach(function (p) { if (!next[p]) el.style.removeProperty(p); });
    el.__dyn = v; el.__dynProps = next;
  }
  function applySrc(el) { var v = el.getAttribute('data-src-dyn'); if (v && v.indexOf('{{') < 0 && el.getAttribute('src') !== v) { el.removeAttribute('loading'); el.src = v; } }
  function scan(root) { if (root.nodeType !== 1) return; if (root.hasAttribute('data-dyn')) apply(root); if (root.hasAttribute('data-src-dyn')) applySrc(root); root.querySelectorAll('[data-dyn]').forEach(apply); root.querySelectorAll('[data-src-dyn]').forEach(applySrc); }
  new MutationObserver(function (list) {
    list.forEach(function (m) { if (m.type === 'attributes') { if (m.attributeName === 'data-src-dyn') applySrc(m.target); else apply(m.target); } else m.addedNodes.forEach(scan); });
  }).observe(document.documentElement, { subtree: true, childList: true, attributes: true, attributeFilter: ['data-dyn', 'data-src-dyn'] });

  /* Preloader */
  var t0 = Date.now(), pct = 0, done = false;
  function tick() {
    var pre = document.getElementById('site-preloader'); if (!pre || done) return;
    var ready = document.readyState !== 'loading' && document.querySelector('header'); /* page drawn; images keep loading behind */
    pct = Math.min(ready ? 100 : 92, pct + (ready ? 9 : Math.max(0.6, (92 - pct) * 0.05)));
    var f = pre.querySelector('.site-preloader__fill'), n = pre.querySelector('.site-preloader__pct');
    if (f) f.style.width = pct + '%'; if (n) n.textContent = Math.round(pct) + '%';
    if (pct >= 100 && Date.now() - t0 > 900) { done = true; pre.classList.add('is-hidden'); setTimeout(function () { pre.remove(); }, 800); return; }
    if (Date.now() - t0 > 4000) { pct = 100; }
    requestAnimationFrame(tick);
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', tick); else tick();
})();
