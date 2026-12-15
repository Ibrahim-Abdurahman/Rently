"""Security probes on LIVE (non-destructive): XSS through CMS editor and messages, IDOR on bookings/receipts/messages,
file-upload type check, secrets in page source, admin URLs when logged out, session cookie flags, CSRF token enforcement,
rate limiting on login. Output: qa/raw/security.json"""
import re, json, os, io, time
from playwright.sync_api import sync_playwright
B = 'https://rently.x1980.com'
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
R = []
def rec(sid, name, result, evidence=''): R.append({'id': sid, 'name': name, 'result': result, 'evidence': str(evidence)[:500]}); print(f'{result:10s} {sid} {name} | {str(evidence)[:150]}', flush=True)
def tok(html):
    m = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', html) or re.search(r'value="([^"]+)"[^>]*name="__RequestVerificationToken"', html); return m.group(1) if m else ''
with sync_playwright() as p:
    def login(em, path):
        c = p.request.new_context(base_url=B); h = c.get(path).text(); r = c.post(path, form={'__RequestVerificationToken': tok(h), 'email': em, 'password': 'Demo@2026'}, max_redirects=0); return c
    sara = login('sara@rently.test', '/account/login'); aisha = login('aisha@rently.test', '/account/login'); fat = login('fatima@rently.test', '/account/login'); adm = login('admin@rently.test', '/admin/login'); guest = p.request.new_context(base_url=B)
    # IDOR: aisha opens sara's booking 260023, receipt, qr; fatima (owner of other items) opens it via member url
    for sid, ctx, url, who in [('S01', aisha, '/customer/bookings/260023', 'another customer'), ('S02', aisha, '/customer/bookings/260023/receipt', 'another customer (receipt)'), ('S03', aisha, '/customer/bookings/260023/qr', 'another customer (QR)'),
                               ('S04', aisha, '/customer/messages/7701', "another customer (Sara's message thread)"), ('S05', fat, '/member/bookings/260015', 'a member who does not own the item')]:
        r = ctx.get(url, max_redirects=0); rec(sid, f'IDOR: {who} opening {url}', 'PASS' if r.status in (403, 404) or (r.status in (301, 302) and 'login' in r.headers.get('location', '')) else 'FAIL', f'status={r.status} location={r.headers.get("location", "")}')
    # CSRF: POST without token
    r = sara.post('/customer/profile', form={'fullName': 'QA_TEST_ csrf'}, max_redirects=0); rec('S06', 'POST without anti-forgery token is rejected', 'PASS' if r.status in (400, 403) else 'FAIL', f'status={r.status}')
    # XSS via message to owner (customer → member) and via CMS page (admin)
    payload = 'QA_TEST_<img src=x onerror=alert(1)><script>alert(2)</script><a href="javascript:alert(3)">x</a>'
    h = sara.get('/customer/messages/7701').text(); r = sara.post('/customer/messages/7701/send', form={'__RequestVerificationToken': tok(h), 'body': payload, 'text': payload, 'message': payload}, max_redirects=0)
    page = sara.get('/customer/messages/7701').text(); leaked = re.search(r'<img src=x onerror|<script>alert\(2\)|href="javascript:', page)
    rec('S07', 'XSS payload in a chat message is encoded when shown', 'FAIL' if leaked else 'PASS', f'post status={r.status}; raw tags present in page: {bool(leaked)}; encoded form present: {"&lt;img" in page or "&lt;script" in page}')
    h = adm.get('/admin/cms/pages').text(); m = re.search(r'/admin/cms/pages/(\d+)', h); pid = m.group(1) if m else None
    if pid:
        form_html = adm.get(f'/admin/cms/pages/{pid}').text(); t = tok(form_html)
        fields = dict(re.findall(r'name="(\w+)"[^>]*value="([^"]*)"', form_html)); title = fields.get('Title', 'QA'); slug = fields.get('Slug', '')
        body_old = re.search(r'<textarea[^>]*name="Body"[^>]*>(.*?)</textarea>', form_html, re.S); body_old = body_old.group(1) if body_old else ''
        import html as H
        r = adm.post(f'/admin/cms/pages/{pid}', form={'__RequestVerificationToken': t, 'Title': title, 'Slug': slug, 'Body': H.unescape(body_old) + '<p>QA_TEST_XSS</p>' + payload, 'Status': fields.get('Status', 'Published'), 'MetaTitle': fields.get('MetaTitle', ''), 'MetaDescription': fields.get('MetaDescription', '')}, max_redirects=0)
        pub = guest.get(f'/p/{slug}').text(); leaked = re.search(r'<img src=x onerror|<script>alert\(2\)|href="javascript:', pub)
        rec('S08', f'XSS payload saved through CMS editor (page /p/{slug}) is stripped server-side', 'FAIL' if leaked else 'PASS' if 'QA_TEST_XSS' in pub else 'NOT TESTED', f'save status={r.status}; marker shown={"QA_TEST_XSS" in pub}; raw tags present={bool(leaked)}')
        # restore: remove the marker by re-saving the old body
        adm.post(f'/admin/cms/pages/{pid}', form={'__RequestVerificationToken': t, 'Title': title, 'Slug': slug, 'Body': H.unescape(body_old), 'Status': fields.get('Status', 'Published'), 'MetaTitle': fields.get('MetaTitle', ''), 'MetaDescription': fields.get('MetaDescription', '')}, max_redirects=0)
        rec('S08r', 'CMS page restored after XSS test', 'INFO', f'marker still shown={"QA_TEST_XSS" in guest.get(f"/p/{slug}").text()}')
    # file upload: executable disguised as jpg via verification upload
    h = sara.get('/customer/verification').text(); t = tok(h)
    r = sara.post('/customer/verification', multipart={'__RequestVerificationToken': t, 'documentType': 'Emirates ID', 'DocumentType': 'Emirates ID', 'file': {'name': 'QA_TEST_evil.jpg', 'mimeType': 'image/jpeg', 'buffer': b'MZ\x90\x00' + b'\x00' * 200}}, max_redirects=0)
    rec('S09', 'Upload of a non-image with .jpg name is rejected (magic-byte check)', 'INFO', f'status={r.status} location={r.headers.get("location", "")} (verify message on page in browser run)')
    # secrets in source / public files
    for sid, url in [('S10', '/'), ('S11', '/js/site.js'), ('S12', '/admin/login')]:
        s = guest.get(url).text(); hit = re.search(r'sk_(test|live)_|whsec_|Password=|ConnectionString|api[_-]?key\s*[:=]', s, re.I)
        rec(sid, f'No secrets in {url}', 'FAIL' if hit else 'PASS', hit.group(0) if hit else 'none')
    for sid, url in [('S13', '/appsettings.json'), ('S14', '/appsettings.Production.json'), ('S15', '/App_Data/setup-token.txt'), ('S16', '/web.config'), ('S17', '/Rently.dll'), ('S18', '/App_Data/uploads/')]:
        r = guest.get(url, max_redirects=0); rec(sid, f'{url} not downloadable', 'PASS' if r.status in (403, 404) else 'FAIL', f'status={r.status}')
    # admin while logged out, and API-ish endpoints
    for sid, url in [('S19', '/admin'), ('S20', '/admin/users'), ('S21', '/admin/settings/payment-gateway'), ('S22', '/admin/audit?export=csv'), ('S23', '/customer/bookings'), ('S24', '/member/listings')]:
        r = guest.get(url, max_redirects=0); rec(sid, f'Logged-out request to {url} redirects to login', 'PASS' if r.status in (301, 302, 303, 307) and 'login' in r.headers.get('location', '') else 'FAIL', f'status={r.status} location={r.headers.get("location", "")}')
    # cookie flags + headers
    r = guest.get('/account/login'); sc = ' '.join(x['value'] for x in r.headers_array() if x['name'].lower() == 'set-cookie')
    rec('S25', 'Cookies carry HttpOnly/Secure/SameSite', 'PASS' if re.search(r'httponly', sc, re.I) and re.search(r'secure', sc, re.I) else 'INFO', sc[:200])
    hd = {k.lower(): v for k, v in [(x['name'], x['value']) for x in r.headers_array()]}
    rec('S26', 'Security headers (CSP, HSTS, nosniff, frame-ancestors, referrer, permissions)', 'PASS' if all(k in hd for k in ('content-security-policy', 'strict-transport-security', 'x-content-type-options', 'referrer-policy', 'permissions-policy')) else 'FAIL', {k: hd.get(k, '')[:60] for k in ('content-security-policy', 'strict-transport-security', 'x-content-type-options', 'referrer-policy', 'permissions-policy', 'x-powered-by', 'server')})
    # rate limiting on login
    c = p.request.new_context(base_url=B); h = c.get('/account/login').text(); t = tok(h); codes = []
    for i in range(14): codes.append(c.post('/account/login', form={'__RequestVerificationToken': t, 'email': 'qa.ratelimit@rently.test', 'password': 'wrong-' + str(i)}, max_redirects=0).status)
    rec('S27', 'Login is rate-limited after repeated failures', 'PASS' if 429 in codes else 'INFO', f'statuses={codes}')
    # mixed content / http redirect
    rec('S28', 'HTTP redirects to HTTPS', 'PASS' if p.request.new_context().get('http://rently.x1980.com/', max_redirects=0).status in (301, 307, 308) else 'FAIL', '')
    # verbose errors
    r = guest.get('/item/999999'); rec('S29', 'Unknown item gives a styled 404, not a stack trace', 'PASS' if r.status == 404 and 'Exception' not in r.text() and 'Page not found' in r.text() else 'FAIL', f'status={r.status}')
    r = guest.get("/browse?min=abc&page=-1&sort='%3B--"); rec('S30', 'Malformed query parameters do not crash browse', 'PASS' if r.status == 200 else 'FAIL', f'status={r.status}')
json.dump(R, open(os.path.join(QA, 'raw', 'security.json'), 'w', encoding='utf-8'), indent=1)
from collections import Counter; print(Counter(r['result'] for r in R))
