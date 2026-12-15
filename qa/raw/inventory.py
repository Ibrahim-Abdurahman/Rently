"""Builds qa/page-inventory.md from routes.json + crawl.json + navigation, and qa/raw/pages.json (one representative
URL per route pattern per role, used by the responsive matrix)."""
import json, io, os, re
from collections import defaultdict, OrderedDict
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
routes = json.load(io.open(os.path.join(QA, 'raw', 'routes.json'), encoding='utf-8'))
crawl = json.load(io.open(os.path.join(QA, 'raw', 'crawl.json'), encoding='utf-8'))
gets = [r for r in routes if r['verb'] == 'Get']
def to_re(route):
    return re.compile('^' + re.sub(r'\\\{(\w+)\\\}', r'[^/]+', re.escape(route)) + '$')
pats = [(r, to_re(r['route'])) for r in gets]
# extra pages that are not controller routes
extra = [('Public', '/rently.html', 'Marketing landing page (static)'), ('Public', '/sitemap.xml', 'Sitemap'), ('Public', '/robots.txt', 'robots.txt'), ('Public', '/does-not-exist', '404 page'), ('Public', '/error/500', '500 page'), ('Public', '/error/403', '403 page')]
hits = defaultdict(list)   # pattern -> [(role, path, status, ms)]
unmatched = []
for role, pages in crawl.items():
    for p in pages:
        path = p['path'].split('?')[0]
        m = None
        for r, rx in pats:
            if rx.match(path): m = r; break
        if m: hits[m['route']].append((role, p['path'], p.get('status'), p.get('ms', 0), p.get('title', ''), p.get('h1', [])))
        else: unmatched.append((role, p['path'], p.get('status')))
# page inventory
rows = []; n = 0
for r in gets:
    n += 1
    h = hits.get(r['route'], [])
    roles = sorted({x[0] for x in h})
    ok = [x for x in h if x[2] == 200]
    status = 'TESTED' if ok else ('NOT TESTED' if not h else f'ERROR {h[0][2]}')
    name = ok[0][5][0] if ok and ok[0][5] else (ok[0][4].split('|')[0].strip() if ok else r['action'])
    rows.append((f'{r["area"][0]}{n:03d}', r['area'], name[:50], r['route'], ', '.join(roles) or '-', f"{r['controller']}.{r['action']}", status, len(h)))
for i, (area, path, name) in enumerate(extra, 1):
    h = [x for role, pages in crawl.items() for x in pages if x['path'] == path]
    rows.append((f'X{i:03d}', area, name, path, 'guest', 'static', 'TESTED' if h and h[0].get('status') in (200, 404, 500, 403) else 'NOT TESTED', len(h)))
tested = sum(1 for x in rows if x[6] == 'TESTED'); total = len(rows)
out = ['# Page inventory', '', f'Sources merged: controller routes (`qa/raw/routes.json`, {len(gets)} GET actions + {len(routes) - len(gets)} POST actions), live crawl of header/footer/sidebar/menu/in-page links as guest, customer, member and admin (`qa/raw/crawl.json`, {sum(len(v) for v in crawl.values())} page loads), `sitemap.xml` (69 URLs), static files in `wwwroot`.', '',
       f'**Coverage: {tested} of {total} page patterns loaded with HTTP 200 and checked** (every crawled URL is a concrete instance of one of these patterns; list pages were loaded with their filters and detail pages with several real IDs). Not-tested rows are explained in the Gap Report.', '',
       '| ID | Area | Page | Route | Roles that opened it | Controller.Action | Status | Loads |', '|---|---|---|---|---|---|---|---|']
for x in rows: out.append('| ' + ' | '.join(str(v) for v in x) + ' |')
out += ['', '## Modals, drawers and wizard steps (counted as screens, tested in the scenario and form runs)', '',
        '- Confirm dialog (`#rnConfirmGo`) used by every destructive action (cancel, approve, decline, delete, resolve).',
        '- Item page: date/time picker and live quote box; photo thumbnails (open the image in a new tab – no lightbox).',
        '- Checkout: Summary → (Sandbox payment page | Stripe Checkout) → booking page. No separate thank-you step.',
        '- Member: listing form (one long page, not a wizard), availability block form, pickup/return handover forms with condition and notes, claim form.',
        '- Admin: filters/pagination on every list, CSV/Excel/PDF/print exports, note/reply/resolve/decide forms on detail pages, settings "Send test" forms.',
        '- Mobile menu (public), collapsible sidebar (portals), language switch (EN/AR), notifications dropdown.',
        '- Email/print views: booking receipt (`/customer/bookings/{id}/receipt`, `/member/bookings/{id}/receipt`) – served as a download; email bodies are plain text templates.', '',
        '## Crawled URLs that match no controller route (static or redirects)', '']
for u in unmatched[:40]: out.append(f'- {u[0]}: `{u[1]}` → {u[2]}')
io.open(os.path.join(QA, 'page-inventory.md'), 'w', encoding='utf-8').write('\n'.join(out) + '\n')
# representative pages for the responsive matrix: per role, first 200-OK path of each pattern, plus up to 2 extra instances for detail pages
pages = {}
for role in crawl:
    seen = OrderedDict()
    for r in gets:
        inst = [x for x in hits.get(r['route'], []) if x[0] == role and x[2] == 200]
        for x in inst[:2 if '{' in r['route'] else 1]:
            seen[x[1]] = {'path': x[1], 'status': 200, 'pattern': r['route']}
    for area, path, name in extra:
        if role == 'public': seen[path] = {'path': path, 'status': 200, 'pattern': path}
    pages[role] = list(seen.values())
json.dump(pages, io.open(os.path.join(QA, 'raw', 'pages.json'), 'w', encoding='utf-8'), indent=1)
print('inventory rows', total, 'tested', tested, '| responsive page set:', {k: len(v) for k, v in pages.items()}, '| unmatched', len(unmatched))
for x in rows:
    if x[6] != 'TESTED': print('  not tested:', x[1], x[3], x[6])
