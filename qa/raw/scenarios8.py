"""Scenario run 8 on LIVE: complete the member listing lifecycle (3 photos -> submit -> approve -> public -> pause ->
unpause -> edit price -> feature), and the admin inventory (RentlyLocationId) + promotion (page id 0) flows.
Output: qa/raw/scenarios8.json"""
import datetime as dt, re, json, os, time, traceback
from playwright.sync_api import sync_playwright
B = 'https://rently.x1980.com'
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SS = os.path.join(QA, 'screenshots', 'scenarios'); os.makedirs(SS, exist_ok=True)
R = []; created = {'listings': [], 'inventory': [], 'promotions': [], 'bookings': []}
def png(c):  # 1x1 solid-colour png so the 3 photos differ
    import struct, zlib
    raw = b'\x00' + bytes(c)
    idat = zlib.compress(raw)
    def ch(t, d): return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    ihdr = struct.pack('>IIBBBBB', 1, 1, 8, 2, 0, 0, 0)
    return b'\x89PNG\r\n\x1a\n' + ch(b'IHDR', ihdr) + ch(b'IDAT', idat) + ch(b'IEND', b'')
P1, P2, P3 = png((200, 50, 50)), png((50, 200, 50)), png((50, 50, 200))
def rec(sid, name, result, evidence='', shot=''):
    R.append({'id': sid, 'name': name, 'result': result, 'evidence': str(evidence)[:700], 'screenshot': shot}); print(f'{result:10s} {sid} {name} | {str(evidence)[:170]}', flush=True)
def shot(pg, name):
    p = os.path.join(SS, name + '.png')
    try: pg.screenshot(path=p, full_page=False)
    except Exception: return ''
    return os.path.relpath(p, QA).replace('\\', '/')
def txt(pg, sel, n=400):
    try: return ' '.join(t.strip() for t in pg.locator(sel).all_inner_texts() if t.strip()).replace('\n', ' ')[:n]
    except Exception: return ''
def flash(pg): return txt(pg, '.alert, .flash, .notice, .invalid-feedback, .validation-summary-errors, .field-validation-error')
def main(pg): return txt(pg, 'main', 2000)
def body(pg): return pg.locator('body').inner_text()
def go(pg, url): pg.goto(url); pg.wait_for_timeout(200); pg.evaluate("document.querySelectorAll('details').forEach(d=>d.open=true)")
def login(br, em, path='/account/login', pw='Demo@2026'):
    c = br.new_context(viewport={'width': 1366, 'height': 800}, accept_downloads=True); pg = c.new_page(); pg.set_default_timeout(20000)
    pg.goto(B + path); pg.fill('#em', em); pg.fill('#pw', pw); pg.locator(f'form[action="{path}"] button[type=submit]').first.click(); pg.wait_for_load_state(); return c, pg
def confirm(pg, reason=None):
    pg.wait_for_timeout(500)
    if pg.locator('#rnConfirmGo').is_visible():
        if reason and pg.locator('#rnReason').is_visible(): pg.fill('#rnReason', reason)
        pg.locator('#rnConfirmGo').click()
    pg.wait_for_load_state(); pg.wait_for_timeout(300)
def day(n): return (dt.date.today() + dt.timedelta(days=n)).isoformat()
def pick(form, name, prefer=None):
    sel = form.locator(f'select[name="{name}"]')
    if not sel.count(): return None
    opts = sel.locator('option').evaluate_all('o=>o.map(x=>[x.value,x.textContent.trim()])'); v = None
    if prefer:
        for val, t in opts:
            if prefer.lower() in (val + ' ' + t).lower() and val: v = val; break
    if v is None: v = next((val for val, t in opts if val), None)
    if v is not None: sel.select_option(v, force=True)
    return v
def fill_if(form, name, value):
    el = form.locator(f'[name="{name}"]')
    if el.count():
        try: el.first.fill(str(value), force=True)
        except Exception: pass
def click_submit(form, pg, value=None, reason=None):
    sel = f'button[value="{value}"]' if value else 'button[type=submit], input[type=submit]'
    form.locator(sel).first.click(force=True); confirm(pg, reason)

with sync_playwright() as p:
    br = p.chromium.launch(channel='chrome')
    ca, a = login(br, 'admin@rently.test', '/admin/login'); cm, mp = login(br, 'fatima@rently.test')
    guest = br.new_context(viewport={'width': 1366, 'height': 800}); gp = guest.new_page(); gp.set_default_timeout(20000)
    lid = 2043
    try:
        go(mp, B + f'/member/listings/{lid}/edit'); f = mp.locator('form[action$="/edit"]').first
        f.locator('input[name=photos]').set_input_files([
            {'name': 'QA_TEST_1.png', 'mimeType': 'image/png', 'buffer': P1},
            {'name': 'QA_TEST_2.png', 'mimeType': 'image/png', 'buffer': P2},
            {'name': 'QA_TEST_3.png', 'mimeType': 'image/png', 'buffer': P3}])
        fill_if(f, 'Name', 'QA_TEST_ Projector'); click_submit(f, mp, value='submit')
        rec('L04', 'Member submits the listing with 3 photos for approval', 'PASS' if re.search(r'submitted|review|approval', flash(mp), re.I) and 'photos' not in flash(mp).lower() else 'FAIL', f'url={mp.url.replace(B, "")} flash="{flash(mp)}"', shot(mp, 'L04-submit'))
        go(a, B + '/admin/listings?status=Pending'); row = [r.inner_text().replace('\n', ' | ')[:150] for r in a.locator('tbody tr').all() if 'QA_TEST_' in r.inner_text()]
        rec('L05', 'Pending listing in admin approval queue', 'PASS' if row else 'FAIL', row[:1] or main(a)[:200])
        go(a, B + f'/admin/listings/{lid}'); fa = a.locator(f'form[action="/admin/listings/{lid}/approve"]')
        if fa.count(): click_submit(fa, a); rec('L07', 'Admin approves the listing', 'PASS' if re.search(r'approved|live|publish', flash(a), re.I) else 'FAIL', flash(a)[:200], shot(a, 'L07-approve'))
        else: rec('L07', 'Admin approve form', 'FAIL', f'no approve form; status={txt(a, "main .status", 40)} actions={a.evaluate("[...document.querySelectorAll(chr(109)+chr(97)+chr(105)+chr(110)+chr(32)+chr(102)+chr(111)+chr(114)+chr(109))].map(f=>f.getAttribute(chr(97)+chr(99)+chr(116)+chr(105)+chr(111)+chr(110)))")}')
        gp.goto(B + f'/item/{lid}'); rec('L08', 'Approved listing is public and bookable', 'PASS' if 'QA_TEST_ Projector' in body(gp) and gp.locator('form[action="/checkout/reserve"]').count() else 'FAIL', f'title="{gp.title()}" reserve={gp.locator("form[action=\'/checkout/reserve\']").count()}', shot(gp, 'L08-public'))
        gp.goto(B + '/browse?q=QA_TEST_'); rec('L09', 'Listing appears in browse search', 'PASS' if 'QA_TEST_ Projector' in body(gp) else 'FAIL', f'cards={gp.locator(".item-card").count()}')
        go(mp, B + f'/member/listings/{lid}'); acts = mp.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))"); fp = [x for x in acts if x and x.endswith('/pause')]
        if fp:
            click_submit(mp.locator(f'form[action="{fp[0]}"]'), mp); gp.goto(B + f'/item/{lid}'); pub = gp.locator('form[action="/checkout/reserve"] input[name=StartDate]').count()
            rec('L11', 'Pause -> not bookable publicly', 'PASS' if re.search(r'paused|hidden', flash(mp), re.I) and (not pub or re.search(r'paused|unavailable|not available', body(gp), re.I)) else 'FAIL', f'flash="{flash(mp)}" public reserve inputs={pub}')
            go(mp, B + f'/member/listings/{lid}'); acts = mp.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))"); fu = [x for x in acts if x and re.search(r'/(unpause|resume|activate|publish|list)$', x)]
            if fu: click_submit(mp.locator(f'form[action="{fu[0]}"]'), mp); gp.goto(B + f'/item/{lid}'); rec('L12', 'Unpause -> bookable again', 'PASS' if gp.locator('form[action="/checkout/reserve"]').count() else 'FAIL', f'flash="{flash(mp)}" reserve={gp.locator("form[action=\'/checkout/reserve\']").count()}')
            else: rec('L12', 'Unpause form', 'FAIL', f'no unpause form; actions={acts}')
        else: rec('L11', 'Pause form', 'FAIL', f'no pause form; actions={acts}')
        go(mp, B + f'/member/listings/{lid}/edit'); fe = mp.locator('form[action$="/edit"]').first; fill_if(fe, 'DailyPrice', 95); click_submit(fe, mp, value='submit'); gp.goto(B + f'/item/{lid}')
        rec('L14', 'Edit price -> public shows new price', 'PASS' if 'AED 95' in body(gp) else 'FAIL', f'flash="{flash(mp)}" public AED 95={"AED 95" in body(gp)}')
    except Exception as e: rec('L00', 'Listing lifecycle', 'NOT TESTED', traceback.format_exc()[-300:])
    # M06 inventory with the real location fields
    try:
        go(a, B + '/admin/inventory/new'); f = a.locator('form[action="/admin/inventory/save"]')
        fill_if(f, 'Name', 'QA_TEST_ Hub Drill'); fill_if(f, 'AssetTag', f'QA-TEST-{int(time.time())%10000}'); pick(f, 'CategoryId'); a.wait_for_timeout(700); pick(f, 'SubcategoryId'); pick(f, 'Condition'); fill_if(f, 'Description', 'QA_TEST_ inventory item; keep as draft.')
        for k, v in [('DailyPrice', 40), ('WeeklyPrice', 200), ('MonthlyPrice', 600), ('Deposit', 200), ('GraceMinutes', 30), ('LateFeeHourly', 5), ('LateFeeDailyMax', 40), ('ReplacementValue', 800), ('MinDays', 1), ('MaxDays', 30)]: fill_if(f, k, v)
        fill_if(f, 'PickupInstructions', '<p>QA_TEST_ pickup</p>'); fill_if(f, 'RentalTerms', 'QA_TEST_ terms'); pick(f, 'CancellationPolicy'); pick(f, 'Status', 'Draft'); pick(f, 'RentlyLocationId'); pick(f, 'ReturnRentlyLocationId')
        f.locator('input[type=file]').first.set_input_files([{'name': 'QA_TEST_i.png', 'mimeType': 'image/png', 'buffer': P1}])
        click_submit(f, a); iid = re.search(r'/admin/inventory/(\d+)', a.url)
        rec('M06', 'Admin creates a Rently inventory item (Draft)', 'PASS' if re.search(r'saved|created', flash(a), re.I) and not re.search(r'Check the form', flash(a)) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"', shot(a, 'M06-inventory'))
        if iid: created['inventory'].append(iid.group(1))
    except Exception as e: rec('M06', 'Inventory', 'NOT TESTED', traceback.format_exc()[-300:])
    # M10 promotion via page id 0, expired, then refused at checkout
    try:
        go(a, B + '/admin/cms/promotions/0'); f = a.locator('main form[method=post]').first; names = f.evaluate("f=>[...f.querySelectorAll('[name]')].map(e=>e.name)")
        fill_if(f, 'Name', 'QA_TEST_ promo'); fill_if(f, 'Code', 'QATEST10'); pick(f, 'DiscountType', 'Percent'); fill_if(f, 'DiscountValue', '10'); fill_if(f, 'Value', '10'); fill_if(f, 'Percent', '10'); fill_if(f, 'MinAmount', '0')
        for n in names:
            if re.search(r'from|start', n, re.I) and f.locator(f'[name="{n}"]').count(): f.locator(f'[name="{n}"]').fill(day(-10))
            if re.search(r'to|end|until|expire', n, re.I) and f.locator(f'[name="{n}"]').count(): f.locator(f'[name="{n}"]').fill(day(-1))
        pick(f, 'Status', 'Active'); pick(f, 'AppliesTo'); click_submit(f, a)
        rec('M10', 'Admin creates an expired promo QATEST10', 'PASS' if re.search(r'saved|created', flash(a), re.I) and not re.search(r'Check the form', flash(a)) else 'FAIL', f'flash="{flash(a)}" fields={names}'); created['promotions'].append('QATEST10')
        c, pg = login(br, 'sara@rently.test'); go(pg, B + '/item/1041'); pg.fill('#bs', day(90)); pg.locator('#bs').dispatch_event('change'); pg.fill('#be', day(92)); pg.locator('#be').dispatch_event('change'); pg.wait_for_timeout(700); ff = pg.locator('form[action="/checkout/reserve"]'); ff.locator('[name=PromoCode]').fill('QATEST10'); ff.locator('input[name=AcceptTerms]').check(); ff.locator('button[type=submit]').first.click(); pg.wait_for_load_state()
        if '/checkout/' in pg.url: created['bookings'].append(pg.url.split('/')[-1])
        rec('M10b', 'Expired promo refused at checkout', 'PASS' if '/checkout/' not in pg.url and re.search(r'promo|expired|valid', flash(pg), re.I) else 'FAIL', f'url={pg.url.replace(B, "")} flash="{flash(pg)}"')
    except Exception as e: rec('M10', 'Promotion', 'NOT TESTED', traceback.format_exc()[-300:])
    br.close()
json.dump({'results': R, 'created': created}, open(os.path.join(QA, 'raw', 'scenarios8.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
from collections import Counter; print(Counter(r['result'] for r in R)); print('created', created)
