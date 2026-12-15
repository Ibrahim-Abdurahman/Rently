"""Role access matrix: every GET route x every role (guest, customer, member, admin). Records the HTTP status and final
URL without a browser (cookie jar via Playwright request context), and flags pages a role can open but should not.
Usage: python access.py routes.json out.csv"""
import sys, json, csv, re
from playwright.sync_api import sync_playwright

B = 'https://rently.x1980.com'
routes = json.load(open(sys.argv[1], encoding='utf-8'))
SAMPLE = {'id': '1007', 'slug': 'electronics', 'ref': 'BK-260023', 'token': 'x', 'key': 'general', 'code': 'bookings', 'name': 'bookings-daily', 'type': 'bookings-daily'}
IDS = {'Customer': {'id': '260023'}, 'Member': {'id': '1007'}, 'Admin': {'id': '1'}}
gets = sorted({(r['area'], r['route']) for r in routes if r['verb'] == 'Get'})
def fill(area, route):
    def rep(m):
        k = m.group(1); return IDS.get(area, {}).get(k) or SAMPLE.get(k, '1')
    return re.sub(r'\{(\w+)\}', rep, route)
ROLES = {'guest': None, 'customer': ('sara@rently.test', '/account/login'), 'member': ('fatima@rently.test', '/account/login'), 'admin': ('admin@rently.test', '/admin/login')}
EXPECT = {'Public': {'guest': 'open', 'customer': 'open', 'member': 'open', 'admin': 'open'},
          'Customer': {'guest': 'blocked', 'customer': 'open', 'member': 'open', 'admin': 'blocked'},
          'Member': {'guest': 'blocked', 'customer': 'blocked', 'member': 'open', 'admin': 'blocked'},
          'Admin': {'guest': 'blocked', 'customer': 'blocked', 'member': 'blocked', 'admin': 'open'}}
rows = []
with sync_playwright() as p:
    for role, cred in ROLES.items():
        ctx = p.request.new_context(base_url=B, max_redirects=0)
        if cred:
            page = ctx.get(cred[1]); html = page.text()
            tok = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', html) or re.search(r'value="([^"]+)"[^>]*name="__RequestVerificationToken"', html)
            r = ctx.post(cred[1], form={'__RequestVerificationToken': tok.group(1), 'email': cred[0], 'password': 'Demo@2026'})
            print(role, 'login status', r.status, r.headers.get('location'), flush=True)
        for area, route in gets:
            url = fill(area, route)
            if re.search(r'logout|/files/|export|sandbox|/setup|/payments/webhook|/error/', url): continue
            try:
                r = ctx.get(url)
                st, loc = r.status, r.headers.get('location', '')
            except Exception as ex:
                rows.append([area, route, role, 'ERR', str(ex)[:60], 'NOT TESTED']); continue
            if st in (301, 302, 303, 307): outcome = 'redirect->' + loc[:50]
            elif st == 200: outcome = 'open'
            else: outcome = str(st)
            exp = EXPECT[area][role]
            blocked = st in (401, 403, 404) or (st in (301, 302, 303, 307) and re.search(r'/login|/account|/admin/login|^/$|/customer$|/member$', loc or ''))
            if exp == 'open': result = 'PASS' if st == 200 or (st in (302, 303) and not re.search(r'login', loc or '')) else 'FAIL' if st not in (404,) else 'CHECK'
            else: result = 'PASS' if blocked else 'FAIL'
            rows.append([area, route, role, st, outcome, result])
        ctx.dispose()
with open(sys.argv[2], 'w', newline='', encoding='utf-8') as f:
    w = csv.writer(f); w.writerow(['Area', 'Route', 'Role', 'Status', 'Outcome', 'Result']); w.writerows(rows)
from collections import Counter
print(Counter(r[5] for r in rows))
for r in rows:
    if r[5] == 'FAIL': print('FAIL', r)
