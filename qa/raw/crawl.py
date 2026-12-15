"""Crawls the live site as visitor, customer, member and admin. Records for each page: status, final URL, load time,
title, h1, console errors, failed requests, broken images, empty links, forms (action, method, fields, buttons),
and horizontal overflow at the crawl viewport. Output: qa/raw/crawl.json. Usage: python crawl.py <out.json>"""
import sys, re, json, time
from urllib.parse import urljoin, urlparse
from playwright.sync_api import sync_playwright

B = 'https://rently.x1980.com'
OUT = sys.argv[1]
LOGIN = {'customer': ('sara@rently.test', '/account/login'), 'member': ('fatima@rently.test', '/account/login'), 'admin': ('admin@rently.test', '/admin/login')}
SKIP = re.compile(r'/account/logout|/admin/logout|/lang/|export=|\.(csv|xlsx|pdf|zip|png|jpg|jpeg|svg|ico)(\?|$)|/files/|/admin/files/|/rently\.html|/sandbox/', re.I)
START = {'public': ['/', '/browse', '/categories', '/become-a-member', '/help', '/contact', '/account/login', '/account/register', '/account/forgot-password',
                    '/p/terms', '/p/privacy', '/p/refund-policy', '/p/how-it-works', '/sitemap.xml', '/robots.txt', '/does-not-exist', '/error/500', '/error/403'],
         'customer': ['/customer', '/customer/become-member', '/customer/security', '/customer/verification', '/customer/notifications/settings'],
         'member': ['/member', '/member/listings/new', '/member/bank', '/member/profile', '/member/extensions', '/member/reviews'],
         'admin': ['/admin', '/admin/settings', '/admin/audit', '/admin/reports', '/admin/cms/pages', '/admin/notifications/templates']}
CHECK = r'''() => {
  const imgs=[...document.images].filter(i=>i.complete&&i.naturalWidth===0&&i.src&&!i.src.startsWith('data:')).map(i=>i.getAttribute('src')).slice(0,5);
  const empty=[...document.querySelectorAll('a')].filter(a=>{const h=a.getAttribute('href');return h==='#'||h===''||h==null}).filter(a=>!a.dataset.bsToggle&&!a.getAttribute('role')&&!a.hasAttribute('data-confirm')&&!a.hasAttribute('data-bs-toggle')).map(a=>(a.textContent||'').trim().slice(0,30)).slice(0,5);
  const forms=[...document.querySelectorAll('form')].map(f=>({action:f.getAttribute('action')||location.pathname,method:(f.getAttribute('method')||'get').toLowerCase(),
     fields:[...f.querySelectorAll('input:not([type=hidden]),select,textarea')].map(e=>(e.name||e.id)+':'+(e.type||e.tagName.toLowerCase())).slice(0,30),
     buttons:[...f.querySelectorAll('button,input[type=submit]')].map(b=>(b.value||b.textContent||'').trim().slice(0,25)).filter(Boolean).slice(0,6)}));
  const ovf=document.documentElement.scrollWidth-document.documentElement.clientWidth;
  const h1=[...document.querySelectorAll('h1')].map(h=>h.textContent.trim().slice(0,60));
  const links=document.querySelectorAll('a[href]').length, buttons=document.querySelectorAll('button').length;
  return {title:document.title,h1,imgs,empty,forms,ovf,links,buttons,len:document.body.innerText.length};
}'''
def inscope(path): return path.startswith('/')
res = {}
CAP = 450; MERGE = None
if len(sys.argv) > 2:  # second pass: seeds file {role: [paths]}, results merged into an existing crawl.json
    START = json.load(open(sys.argv[2], encoding='utf-8')); MERGE = json.load(open(OUT, encoding='utf-8')); CAP = int(sys.argv[3]) if len(sys.argv) > 3 else 160
    SKIP = re.compile(SKIP.pattern.replace('|/rently\\.html', ''), re.I)
with sync_playwright() as p:
    br = p.chromium.launch(channel='chrome')
    for role in [r for r in ['public', 'customer', 'member', 'admin'] if r in START]:
        ctx = br.new_context(viewport={'width': 1366, 'height': 768}, accept_downloads=True)
        pg = ctx.new_page()
        cons, failed = [], []
        pg.on('console', lambda m: cons.append(m.text[:160]) if m.type == 'error' else None)
        pg.on('pageerror', lambda e: cons.append('pageerror: ' + str(e)[:160]))
        pg.on('requestfailed', lambda r: failed.append(r.url[:120] + ' ' + (r.failure or '')))
        pg.on('response', lambda r: failed.append(f'{r.status} {r.url[:120]}') if r.status >= 400 and urlparse(r.url).netloc == urlparse(B).netloc and not r.request.is_navigation_request() else None)
        if role in LOGIN:
            e, l = LOGIN[role]; pg.goto(B + l); pg.fill('#em', e); pg.fill('#pw', 'Demo@2026')
            pg.locator(f'form[action="{l}"] button[type=submit]').first.click(); pg.wait_for_load_state()
            print(role, 'login ->', pg.url, flush=True)
        queue = list(START[role]); seen = set(p['path'] for p in MERGE.get(role, [])) if MERGE else set(); pages = []
        while queue and len(pages) < CAP:
            path = queue.pop(0)
            if path in seen: continue
            seen.add(path); cons.clear(); failed.clear()
            t = time.time()
            try:
                r = pg.goto(B + path, wait_until='load', timeout=45000)
                status = r.status if r else 0
            except Exception as ex:
                pages.append({'path': path, 'status': 'ERR', 'err': str(ex).split('\n')[0][:150]}); continue
            ms = int((time.time() - t) * 1000)
            final = urlparse(pg.url).path
            ct = (r.headers.get('content-type', '') if r else '')
            info = pg.evaluate(CHECK) if 'html' in ct else {'ct': ct}
            pages.append({'path': path, 'final': final, 'status': status, 'ms': ms, 'console': list(cons)[:5], 'failed': list(failed)[:5], **info})
            if 'html' not in ct or (final != path.split('?')[0] and not inscope(final)): continue
            for h in pg.locator('a[href]').evaluate_all('a=>a.map(x=>x.getAttribute("href"))'):
                if not h or h.startswith(('#', 'mailto:', 'tel:', 'javascript:')): continue
                u = urlparse(urljoin(B + path, h))
                if u.netloc != urlparse(B).netloc: continue
                q = u.path + (('?' + u.query) if u.query and not re.search(r'page=|sort=|dir=|returnUrl=', u.query) else '')
                if inscope(u.path) and not SKIP.search(q) and q not in seen and q not in queue: queue.append(q)
        res[role] = pages
        print(role, len(pages), 'pages', flush=True)
        ctx.close()
    br.close()
if MERGE:
    for role, pages in res.items(): MERGE.setdefault(role, []).extend(pages)
    res = MERGE
json.dump(res, open(OUT, 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
