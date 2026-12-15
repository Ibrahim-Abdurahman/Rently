"""Second scenario run on LIVE (sandbox payments only). Re-does the scenarios that crashed or were mis-scored in
scenarios.py using the real form fields, and completes the remaining chains: forged date POSTs, receipts, handover
(both sides), extension approve+pay, issue, damaged return, claim, admin dispute resolution, reviews, cancel outcomes,
owner/admin cancel with reason, promo codes, double pay, favourites scroll, scroll-after-error, CMS XSS via the real
form, upload via the real form, payout request, settings change-and-verify, template/notification counts, send-test.
Output: qa/raw/scenarios2.json + qa/screenshots/scenarios/*.png"""
import datetime as dt, re, json, os, time, traceback
from playwright.sync_api import sync_playwright

B = 'https://rently.x1980.com'
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SS = os.path.join(QA, 'screenshots', 'scenarios'); os.makedirs(SS, exist_ok=True)
R = []; created = {'bookings': [], 'cases': [], 'disputes': [], 'cms_pages': [], 'payout_requests': [], 'reviews': [], 'uploads': [], 'settings_restored': []}
def rec(sid, name, result, evidence='', shot=''):
    R.append({'id': sid, 'name': name, 'result': result, 'evidence': str(evidence)[:700], 'screenshot': shot})
    print(f'{result:10s} {sid} {name} | {str(evidence)[:170]}', flush=True)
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
def login(br, em, path='/account/login', pw='Demo@2026'):
    c = br.new_context(viewport={'width': 1366, 'height': 800}, accept_downloads=True); pg = c.new_page(); pg.set_default_timeout(25000)
    pg.goto(B + path); pg.fill('#em', em); pg.fill('#pw', pw)
    pg.locator(f'form[action="{path}"] button[type=submit]').first.click(); pg.wait_for_load_state()
    return c, pg
def confirm(pg, reason=None):
    pg.wait_for_timeout(500)
    if pg.locator('#rnConfirmGo').is_visible():
        if reason and pg.locator('#rnReason').is_visible(): pg.fill('#rnReason', reason)
        pg.locator('#rnConfirmGo').click()
    pg.wait_for_load_state(); pg.wait_for_timeout(300)
def day(n): return (dt.date.today() + dt.timedelta(days=n)).isoformat()
def set_dates(pg, s, e):
    pg.fill('#bs', s); pg.locator('#bs').dispatch_event('change'); pg.fill('#be', e); pg.locator('#be').dispatch_event('change'); pg.wait_for_timeout(900)
def reserve(pg, item, s, e, promo=None):
    pg.goto(B + item); set_dates(pg, s, e)
    f = pg.locator('form[action="/checkout/reserve"]')
    if promo is not None and f.locator('[name=PromoCode]').count(): f.locator('[name=PromoCode]').fill(promo)
    f.locator('input[name=AcceptTerms]').check()
    f.locator('button[type=submit]').first.click(); pg.wait_for_load_state()
def pay(pg):
    for cb in pg.locator('form[action*="/pay"] input[type=checkbox]').all(): cb.check()
    pg.locator('form[action*="/pay"] button[type=submit]').first.click(); pg.wait_for_load_state()
    if '/sandbox/' in pg.url: pg.locator('form[action*="/sandbox/"] button[type=submit]').first.click(); pg.wait_for_load_state()
def bid_of(pg):
    m = re.search(r'/(?:customer/bookings|checkout)/(\d+)', pg.url); return int(m.group(1)) if m else None
def money(s): return [float(x.replace(',', '')) for x in re.findall(r'AED\s*([\d,]+\.\d{2})', s)]
def status_of(pg, bid, area='customer'):
    pg.goto(B + f'/{area}/bookings/{bid}'); m = main(pg)
    st = re.search(r'(Pending Owner Approval|Pending Payment|Ready for Pickup|Active Rental|Return Due|Returned|Completed|Cancelled|Confirmed|Declined|Expired|Disputed|Under Dispute)', m)
    return (st.group(1) if st else '?'), m
def pick(form, name, prefer=None):
    sel = form.locator(f'select[name="{name}"]')
    if not sel.count(): return None
    opts = sel.locator('option').evaluate_all('o=>o.map(x=>[x.value,x.textContent.trim()])'); v = None
    if prefer:
        for val, t in opts:
            if prefer.lower() in (val + ' ' + t).lower() and val: v = val; break
    if v is None: v = next((val for val, t in opts if val), None)
    if v is not None: sel.select_option(v)
    return v
def fill_if(form, name, value):
    el = form.locator(f'[name="{name}"]')
    if el.count():
        try: el.first.fill(value)
        except Exception: pass
def submit(form, pg, reason=None):
    form.locator('button[type=submit], input[type=submit]').first.click(); confirm(pg, reason)
def form_fields(pg, action_sel):
    return pg.evaluate("sel => { const f=document.querySelector(sel); if(!f) return null; const o={}; new FormData(f).forEach((v,k)=>o[k]=v); return o }", action_sel)

with sync_playwright() as p:
    br = p.chromium.launch(channel='chrome')
    ca, a = login(br, 'admin@rently.test', '/admin/login')
    c, pg = login(br, 'sara@rently.test')
    cm, mp = login(br, 'fatima@rently.test')
    guest = br.new_context(viewport={'width': 1366, 'height': 800}); gp = guest.new_page(); gp.set_default_timeout(25000)
    pg.goto(B + '/browse?owner=R'); rently_item = pg.locator('.item-card a.ic-title').first.get_attribute('href') or '/item/1041'
    member_item = '/item/1007'

    # ---------- C01/C02 forged reserve POSTs (past date, end before start) + C03 dates stored for 261042/261043
    try:
        pg.goto(B + member_item); set_dates(pg, day(10), day(12))
        base = form_fields(pg, 'form[action="/checkout/reserve"]') or {}
        def forged(sd, ed):
            d = dict(base); d.update({'StartDate': sd, 'EndDate': ed, 'AcceptTerms': 'true'})
            r = c.request.post(B + '/checkout/reserve', form=d, max_redirects=0); return r.status, r.headers.get('location', '')
        s1 = forged(day(-3), day(-1)); rec('C01', 'Past start date is rejected server-side (forged POST, JS bypassed)', 'PASS' if '/checkout/' not in s1[1] else 'FAIL', f'status={s1[0]} location={s1[1]} fields={list(base)}')
        s2 = forged(day(5), day(3)); rec('C02', 'End date before start date is rejected server-side (forged POST)', 'PASS' if '/checkout/' not in s2[1] else 'FAIL', f'status={s2[0]} location={s2[1]}')
        if s1[1].startswith('/item/'): pg.goto(B + s1[1]); rec('C01m', 'Message shown after past-date rejection', 'PASS' if flash(pg) else 'FAIL', flash(pg)[:200])
        for b in (261042, 261043):
            pg.goto(B + f'/customer/bookings/{b}'); m = main(pg); dates = re.findall(r'\d{1,2} \w{3} 20\d\d(?:, \d\d:\d\d)?', m)
            rec('C03', f'Dates actually stored for reservation BK-{b} (created in run 1 with past / inverted dates typed in the picker)', 'INFO', f'dates on page={dates[:4]} status={status_of(pg, b)[0]}')
    except Exception as e: rec('C01', 'Forged date POSTs', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C04 receipts / QR / statements via authenticated requests (served as downloads)
    for sid, ctx, url in [('C04a', c, '/customer/bookings/261044/receipt'), ('C04b', ca, '/admin/bookings/261044/receipt'), ('C04c', cm, '/member/bookings/261047/receipt'), ('C04d', c, '/customer/bookings/261044/qr'), ('C04e', cm, '/member/earnings/statement'), ('C04f', c, '/customer/bookings/261047/receipt')]:
        try:
            r = ctx.request.get(B + url, max_redirects=0); body = r.body(); ct = r.headers.get('content-type', ''); cd = r.headers.get('content-disposition', '')
            ok = r.status == 200 and len(body) > 500 and not re.search(rb'Something went wrong|An unhandled|Exception', body[:4000])
            peek = body[:4].hex() if 'pdf' in ct or 'octet' in ct or 'image' in ct else re.sub(r'\s+', ' ', re.sub(r'<[^>]+>', ' ', body.decode('utf-8', 'ignore')))[:200]
            rec(sid, f'{url} opens (status/type/size)', 'PASS' if ok else 'FAIL', f'status={r.status} type={ct[:40]} disposition={cd[:60]} bytes={len(body)} peek={peek}')
        except Exception as e: rec(sid, url, 'NOT TESTED', str(e)[:150])

    # ---------- C05 notifications & admin visibility for the paid Rently booking 261044
    try:
        bid = 261044
        pg.goto(B + '/customer/notifications'); rec('C05a', 'Customer in-app notification for BK-261044 (booking.confirmed)', 'PASS' if f'BK-{bid}' in main(pg) else 'FAIL', main(pg)[:250], shot(pg, 'C05a-cust-notifs'))
        a.goto(B + '/admin/notifications/inbox'); rec('C05b', 'Staff inbox alert for the new Rently booking', 'PASS' if f'BK-{bid}' in main(a) else 'FAIL', main(a)[:250])
        a.goto(B + f'/admin/bookings/{bid}'); rec('C05c', 'Booking BK-261044 visible in admin as Confirmed', 'PASS' if 'Confirmed' in main(a) else 'FAIL', main(a)[:200], shot(a, 'C05c-admin-booking'))
        a.goto(B + '/admin/notifications/logs?q=BK-261044'); lg = main(a); rec('C05d', 'Delivery log rows for BK-261044 (email/sms channel state while SMTP/SMS are not configured)', 'PASS' if 'BK-261044' in lg or 'booking.confirmed' in lg else 'FAIL', lg[:400], shot(a, 'C05d-logs'))
    except Exception as e: rec('C05', 'Notifications 261044', 'NOT TESTED', str(e)[:150])

    # ---------- C06-C08 Rently-owned chain: staff pickup + renter pickup -> Active Rental; return both sides; review
    try:
        bid = 261044
        a.goto(B + f'/admin/bookings/{bid}'); f = a.locator(f'form[action="/admin/bookings/{bid}/pickup"]')
        if f.count():
            pick(f, 'condition'); pick(f, 'idCheck', 'Emirates'); fill_if(f, 'accessories', 'QA_TEST_ charger, case'); fill_if(f, 'notes', 'QA_TEST_ staff pickup'); submit(f, a)
            rec('C06a', 'Staff confirms pickup (hub handover)', 'PASS' if re.search(r'confirmed|recorded|Handover', flash(a), re.I) else 'FAIL', flash(a)[:200], shot(a, 'C06a-staff-pickup'))
        else: rec('C06a', 'Staff pickup form on admin booking', 'FAIL', 'no pickup form: ' + main(a)[:200])
        pg.goto(B + f'/customer/bookings/{bid}'); f = pg.locator(f'form[action="/customer/bookings/{bid}/pickup"]')
        if f.count():
            pick(f, 'condition'); fill_if(f, 'notes', 'QA_TEST_ renter pickup'); submit(f, pg)
            st, m = status_of(pg, bid); rec('C06b', 'Renter confirms pickup -> Active Rental (both sides confirmed)', 'PASS' if st == 'Active Rental' else 'FAIL', f'flash="{flash(pg)}" status={st}', shot(pg, 'C06b-active'))
        else: rec('C06b', 'Renter pickup form', 'FAIL', 'no pickup form: ' + main(pg)[:200])
        pg.goto(B + f'/customer/bookings/{bid}'); f = pg.locator(f'form[action="/customer/bookings/{bid}/return"]')
        if f.count(): pick(f, 'condition', 'Good'); fill_if(f, 'notes', 'QA_TEST_ returned fine'); submit(f, pg); rec('C07a', 'Renter marks item returned', 'PASS' if flash(pg) else 'FAIL', flash(pg)[:200])
        else: rec('C07a', 'Renter return form', 'FAIL', 'no return form (status now %s)' % status_of(pg, bid)[0])
        a.goto(B + f'/admin/bookings/{bid}'); f = a.locator(f'form[action="/admin/bookings/{bid}/return"]')
        if f.count():
            pick(f, 'condition', 'Good'); fill_if(f, 'notes', 'QA_TEST_ staff return'); submit(f, a)
            st, m = status_of(pg, bid); rec('C07b', 'Staff confirms return -> Returned / Completed; deposit release scheduled', 'PASS' if st in ('Returned', 'Completed') else 'FAIL', f'flash="{flash(a)}" status={st} deposit text={re.findall(r"[Dd]eposit[^.]{0,80}", m)[:2]}', shot(a, 'C07b-returned'))
        else: rec('C07b', 'Staff return form', 'FAIL', 'no return form: ' + main(a)[:200])
        pg.goto(B + f'/customer/bookings/{bid}'); f = pg.locator(f'form[action="/customer/bookings/{bid}/review"]')
        if f.count():
            pg.evaluate("f => { const r=f.querySelector('input[name=itemRating][value=\"5\"]'); if(r) r.checked=true; const s=f.querySelector('select[name=itemRating]'); if(s) s.value='5'; const r2=f.querySelector('input[name=serviceRating][value=\"4\"]'); if(r2) r2.checked=true; }", f.element_handle())
            fill_if(f, 'headline', 'QA_TEST_ great drill'); fill_if(f, 'body', 'QA_TEST_ review body with more than twenty characters for validation.'); submit(f, pg)
            rec('C08a', 'Renter leaves a review after completion', 'PASS' if re.search(r'Thanks for your review', flash(pg)) else 'FAIL', flash(pg)[:200], shot(pg, 'C08a-review')); created['reviews'].append(bid)
            a.goto(B + '/admin/reviews'); rec('C08b', 'Review appears in admin moderation list', 'PASS' if 'QA_TEST_' in main(a) else 'FAIL', main(a)[:200])
            gp.goto(B + rently_item); rec('C08c', 'Review shown on the public item page', 'PASS' if 'QA_TEST_ great drill' in main(gp) else 'FAIL', 'review text present=%s (may be hidden until moderated)' % ('QA_TEST_' in main(gp)))
        else: rec('C08a', 'Review form after completion', 'FAIL', 'no review form; status=%s' % status_of(pg, bid)[0])
    except Exception as e: rec('C06', 'Rently chain', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C09-C15 member chain on 261047 (Ready for Pickup, extension pending)
    try:
        mb = 261047
        mp.goto(B + '/member/extensions'); f = mp.locator('form[action*="/member/extensions/"][action$="/approve"]').first
        if f.count():
            submit(f, mp); rec('C09a', 'Owner approves the extension request', 'PASS' if re.search(r'approved|Approved', flash(mp) + main(mp)) else 'FAIL', flash(mp)[:200], shot(mp, 'C09a-ext-approve'))
            pg.goto(B + f'/customer/bookings/{mb}'); before = re.findall(r'\d{1,2} \w{3} 20\d\d, \d\d:\d\d', main(pg))
            f2 = pg.locator('form[action*="/customer/extensions/"][action$="/pay"]').first
            if f2.count():
                submit(f2, pg)
                if '/sandbox/' in pg.url: pg.locator('form[action*="/sandbox/"] button[type=submit]').first.click(); pg.wait_for_load_state()
                elif '/pay' in pg.url or '/checkout/' in pg.url: pay(pg)
                after = re.findall(r'\d{1,2} \w{3} 20\d\d, \d\d:\d\d', status_of(pg, mb)[1])
                rec('C09b', 'Customer pays the approved extension (sandbox); end date updated', 'PASS' if before and after and before != after else 'INFO', f'url={pg.url} flash="{flash(pg)}" dates before={before[:3]} after={after[:3]}', shot(pg, 'C09b-ext-paid'))
            else: rec('C09b', 'Pay extension button for customer', 'FAIL', 'no pay form on booking page: ' + main(pg)[:200])
        else: rec('C09a', 'Owner approves extension', 'NOT TESTED', 'no pending extension approve form: ' + main(mp)[:200])
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/pickup"]')
        if f.count():
            pick(f, 'idCheck', 'Emirates'); pick(f, 'condition'); fill_if(f, 'accessories', 'QA_TEST_ 2 cables'); fill_if(f, 'notes', 'QA_TEST_ owner handover'); submit(f, mp)
            rec('C10a', 'Owner confirms handover (ID checked, condition, accessories)', 'PASS' if 'Handover confirmed' in flash(mp) else 'FAIL', flash(mp)[:200], shot(mp, 'C10a-owner-pickup'))
        else: rec('C10a', 'Owner pickup form', 'FAIL', 'no pickup form; ' + main(mp)[:200])
        pg.goto(B + f'/customer/bookings/{mb}'); f = pg.locator(f'form[action="/customer/bookings/{mb}/pickup"]')
        if f.count():
            pick(f, 'condition'); fill_if(f, 'notes', 'QA_TEST_ renter collected'); submit(f, pg)
            st, m = status_of(pg, mb); rec('C10b', 'Renter confirms pickup -> Active Rental', 'PASS' if st == 'Active Rental' else 'FAIL', f'flash="{flash(pg)}" status={st}', shot(pg, 'C10b-active'))
            mp.goto(B + '/member/notifications'); rec('C10c', 'Owner notified of pickup / status change', 'PASS' if f'BK-{mb}' in main(mp) else 'FAIL', main(mp)[:200])
        else: rec('C10b', 'Renter pickup form (member item)', 'FAIL', 'no pickup form; status=%s' % status_of(pg, mb)[0])
        pg.goto(B + f'/customer/bookings/{mb}'); f = pg.locator(f'form[action="/customer/bookings/{mb}/issue"]')
        if f.count():
            pick(f, 'issueType'); pick(f, 'urgency'); fill_if(f, 'description', 'QA_TEST_ one speaker cable is missing, please advise.'); submit(f, pg)
            ref = re.search(r'CS-\d+', flash(pg) + main(pg)); rec('C11', 'Report an issue during rental creates a support case', 'PASS' if ref or re.search(r'support|case', flash(pg), re.I) else 'FAIL', flash(pg)[:200], shot(pg, 'C11-issue'))
            if ref: created['cases'].append(ref.group(0))
            a.goto(B + '/admin/cases'); rec('C11b', 'Case visible to staff', 'PASS' if 'QA_TEST_' in main(a) or (ref and ref.group(0) in main(a)) else 'FAIL', main(a)[:200])
        else: rec('C11', 'Report an issue form', 'FAIL', 'no issue form')
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/return"]')
        if f.count():
            pick(f, 'condition', 'Damaged'); fill_if(f, 'notes', 'QA_TEST_ deep scratch on the front panel, grille bent'); submit(f, mp)
            st, m = status_of(pg, mb); rec('C12', 'Owner records a damaged return -> Returned; prompted to open a claim', 'PASS' if st in ('Returned', 'Completed') and re.search(r'claim', flash(mp), re.I) else 'FAIL', f'flash="{flash(mp)}" status={st}', shot(mp, 'C12-return'))
        else: rec('C12', 'Owner return form', 'FAIL', 'no return form; ' + main(mp)[:200])
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/claim"]')
        if f.count():
            pick(f, 'disputeType'); fill_if(f, 'claimAmount', '150'); fill_if(f, 'description', 'QA_TEST_ front grille bent and panel scratched during rental; repair quote AED 150.'); submit(f, mp)
            rec('C13a', 'Owner opens a damage claim against the deposit', 'PASS' if re.search(r'claim|dispute', flash(mp), re.I) and not re.search(r'error|can.t|cannot', flash(mp), re.I) else 'FAIL', flash(mp)[:200], shot(mp, 'C13a-claim'))
            pg.goto(B + '/customer/notifications'); rec('C13b', 'Renter notified about the claim', 'PASS' if re.search(r'claim|dispute', main(pg), re.I) and f'BK-{mb}' in main(pg) else 'FAIL', main(pg)[:200])
            st, m = status_of(pg, mb); rec('C13c', 'Booking status after claim', 'INFO', f'status={st} deposit text={re.findall(r"[Dd]eposit[^.]{0,80}", m)[:2]}')
        else: rec('C13a', 'Owner claim form after damaged return', 'FAIL', 'no claim form; ' + main(mp)[:200])
        a.goto(B + '/admin/disputes'); link = a.locator('a[href*="/admin/disputes/"]').filter(has_text=re.compile(r'BK-261047|QA_TEST_|Open|New')).first
        href = None
        for l in a.locator('tbody tr').all():
            if 'BK-261047' in l.inner_text():
                h = l.locator('a[href*="/admin/disputes/"]').first
                if h.count(): href = h.get_attribute('href'); break
        if href:
            a.goto(B + href); created['disputes'].append(href); f = a.locator('form[action$="/resolve"]').first
            if f.count():
                dec = pick(f, 'decision', 'partial') or pick(f, 'decision'); fill_if(f, 'deduct', '100'); fill_if(f, 'refund', '0'); fill_if(f, 'reason', 'QA_TEST_ evidence supports partial deduction of AED 100 for the grille.'); submit(f, a)
                rec('C14a', f'Admin resolves the dispute (decision={dec}, deduct 100)', 'PASS' if re.search(r'resolved|Resolved', flash(a) + main(a)) else 'FAIL', flash(a)[:200], shot(a, 'C14a-resolve'))
                pg.goto(B + '/customer/notifications'); mp.goto(B + '/member/notifications')
                rec('C14b', 'Both parties notified of the resolution', 'PASS' if re.search(r'resol|decid|claim|dispute', main(pg), re.I) and re.search(r'resol|decid|claim|dispute', main(mp), re.I) else 'FAIL', f'customer="{main(pg)[:120]}" owner="{main(mp)[:120]}"')
                st, m = status_of(pg, mb); a.goto(B + '/admin/refunds'); rec('C14c', 'Deposit split after resolution (deduction to owner, remainder released)', 'INFO', f'status={st} deposit={re.findall(r"[Dd]eposit[^.]{0,80}", m)[:3]} refunds page has BK-{mb}={f"BK-{mb}" in main(a)}')
            else: rec('C14a', 'Admin resolve form', 'FAIL', 'no resolve form: ' + main(a)[:200])
        else: rec('C14a', 'Admin resolves dispute', 'NOT TESTED', 'dispute for BK-261047 not found in /admin/disputes: ' + main(a)[:200])
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/review"]')
        if f.count():
            mp.evaluate("f => { const r=f.querySelector('input[name=itemRating][value=\"4\"],input[name=rating][value=\"4\"]'); if(r) r.checked=true; const s=f.querySelector('select'); if(s&&!s.value) s.selectedIndex=1; }", f.element_handle())
            fill_if(f, 'headline', 'QA_TEST_ careful renter'); fill_if(f, 'body', 'QA_TEST_ owner review body with more than twenty characters.'); submit(f, mp)
            rec('C15', 'Owner reviews the renter', 'PASS' if re.search(r'review', flash(mp), re.I) and not re.search(r'error|fix|required', flash(mp), re.I) else 'FAIL', flash(mp)[:200])
        else: rec('C15', 'Owner review form', 'INFO', 'no owner->renter review form on booking page (status=%s)' % status_of(pg, mb)[0])
    except Exception as e: rec('C09', 'Member chain', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C16 cancel outcomes recorded in run 1 (261048 >=48h, 261049 <48h)
    for b, label in [(261048, '>=48h before pickup: expect full refund'), (261049, '<48h before pickup: expect 50% rental + deposit')]:
        try:
            st, m = status_of(pg, b); amts = money(m); a.goto(B + f'/admin/bookings/{b}'); am = main(a)
            rec('C16', f'Cancel outcome BK-{b} ({label})', 'INFO', f'status={st} customer amounts={amts[:8]} admin refund text={re.findall(r"[Rr]efund[^.]{0,90}", am)[:3]}', shot(a, f'C16-{b}'))
        except Exception as e: rec('C16', f'Cancel outcome {b}', 'NOT TESTED', str(e)[:150])
    try:
        pg.goto(B + '/customer/refunds'); rows = [r.replace('\n', ' | ')[:140] for r in pg.locator('tbody tr').all_inner_texts() if '2610' in r]
        rec('C16r', 'Customer refunds page rows for today\'s cancellations', 'PASS' if rows else 'FAIL', rows[:6], shot(pg, 'C16r-refunds'))
    except Exception as e: rec('C16r', 'Refunds page', 'NOT TESTED', str(e)[:150])

    # ---------- C17 owner cancel with reason; C18 admin cancel with reason
    try:
        done = False
        for b in (261050, 261051, 261045):
            mp.goto(B + f'/member/bookings/{b}')
            f = mp.locator(f'form[action="/member/bookings/{b}/cancel"]')
            if f.count() and mp.locator('h1').count() and 'not found' not in mp.title().lower():
                submit(f, mp, 'QA_TEST_ owner cancellation test'); st, m = status_of(pg, b)
                rec('C17', f'Owner cancels confirmed BK-{b} with reason -> Cancelled, renter fully refunded', 'PASS' if st == 'Cancelled' and 'full refund' in flash(mp) else 'FAIL', f'flash="{flash(mp)}" status={st} amounts={money(m)[:6]}', shot(mp, f'C17-{b}')); done = True; break
        if not done: rec('C17', 'Owner cancel', 'NOT TESTED', 'no member-owned cancellable booking among 261050/261051/261045')
        done = False
        for b in (261051, 261050, 261045, 261046):
            a.goto(B + f'/admin/bookings/{b}'); f = a.locator(f'form[action="/admin/bookings/{b}/cancel"]')
            if f.count():
                submit(f, a, 'QA_TEST_ admin cancellation for audit test'); st, m = status_of(pg, b)
                pg.goto(B + '/customer/notifications'); n = f'BK-{b}' in main(pg) and re.search(r'cancel', main(pg), re.I)
                rec('C18', f'Admin cancels BK-{b} with reason -> Cancelled + refund + customer notification', 'PASS' if st == 'Cancelled' and n else 'FAIL', f'flash="{flash(a)}" status={st} notified={bool(n)}', shot(a, f'C18-{b}')); done = True; break
        if not done: rec('C18', 'Admin cancel', 'NOT TESTED', 'no cancellable booking found')
    except Exception as e: rec('C17', 'Owner/admin cancel', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C19-C21 promo codes at checkout (reservations are left unpaid and expire)
    for sid, item, code, expect in [('C19', member_item, 'WINTER15', '15%'), ('C20', rently_item, 'HUB50', 'AED 50'), ('C21', member_item, 'HUB50', 'rejected: Rently-owned items only')]:
        try:
            reserve(pg, item, day(30), day(33), promo=code); m = main(pg); amts = money(m); bid = bid_of(pg)
            if '/checkout/' in pg.url:
                created['bookings'].append(bid); disc = re.findall(r'(?:Promo|Discount|' + code + r')[^A-Z]{0,40}AED\s*[\d,.]+', m)
                ok = bool(disc) if sid != 'C21' else False
                rec(sid, f'Promo {code} on {item} (expect {expect})', 'PASS' if ok else 'FAIL', f'url={pg.url} discount lines={disc[:2]} amounts={amts[:8]}', shot(pg, f'{sid}-promo'))
            else:
                rec(sid, f'Promo {code} on {item} (expect {expect})', 'PASS' if sid == 'C21' else 'FAIL', f'stayed on {pg.url} flash="{flash(pg)}"', shot(pg, f'{sid}-promo'))
        except Exception as e: rec(sid, f'Promo {code}', 'NOT TESTED', str(e)[:150])

    # ---------- C22 double-click Pay -> one payment
    try:
        reserve(pg, rently_item, day(40), day(41)); bid = bid_of(pg); created['bookings'].append(bid)
        for cb in pg.locator('form[action*="/pay"] input[type=checkbox]').all(): cb.check()
        btn = pg.locator('form[action*="/pay"] button[type=submit]').first
        dis = pg.evaluate("b => { b.form.addEventListener('submit', () => { window.__dis = b.disabled || b.form.dataset.submitted || b.classList.contains('disabled'); }); return true }", btn.element_handle())
        btn.dblclick(); pg.wait_for_load_state(); pg.wait_for_timeout(500)
        if '/sandbox/' in pg.url: pg.locator('form[action*="/sandbox/"] button[type=submit]').first.dblclick(); pg.wait_for_load_state()
        a.goto(B + f'/admin/payments?q=BK-{bid}'); rows = [r for r in a.locator('tbody tr').all_inner_texts() if f'BK-{bid}' in r]
        st, m = status_of(pg, bid)
        rec('C22', 'Double-click on Pay / sandbox Complete creates one payment only', 'PASS' if len(rows) == 1 else 'FAIL' if len(rows) > 1 else 'INFO', f'payment rows for BK-{bid}: {len(rows)} status={st} rows={[r.replace(chr(10), " | ")[:100] for r in rows[:3]]}', shot(a, 'C22-payments'))
    except Exception as e: rec('C22', 'Double pay', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C23 favourites scroll behaviour, C24 scroll after validation error
    try:
        pg.goto(B + '/customer/favourites'); n0 = pg.locator('form[action$="/remove"]').count()
        if n0:
            pg.evaluate('window.scrollTo(0, 400)'); y0 = pg.evaluate('scrollY'); pg.locator('form[action$="/remove"] button').first.click(); confirm(pg)
            rec('C23a', 'Remove from favourites page: stays on favourites, position kept?', 'INFO', f'url after={pg.url.replace(B, "")} scrollY before={y0} after={pg.evaluate("scrollY")} flash="{flash(pg)}" remaining={pg.locator("form[action$=\'/remove\']").count()} (was {n0})', shot(pg, 'C23a-fav-remove'))
        else: rec('C23a', 'Remove from favourites', 'NOT TESTED', 'no favourites listed')
        pg.goto(B + member_item); pg.evaluate('window.scrollTo(0, 600)'); y0 = pg.evaluate('scrollY'); f = pg.locator('form[action$="/favourite"]').first
        if f.count():
            f.locator('button').first.click(); pg.wait_for_load_state(); pg.wait_for_timeout(400)
            rec('C23b', 'Favourite from the item page: full reload to top?', 'FAIL' if pg.evaluate('scrollY') == 0 and y0 > 0 else 'PASS', f'url after={pg.url.replace(B, "")} scrollY before={y0} after={pg.evaluate("scrollY")} flash="{flash(pg)}"', shot(pg, 'C23b-fav-item'))
            f.locator('button').first.click(); pg.wait_for_load_state()  # toggle back
        else: rec('C23b', 'Favourite on item page', 'NOT TESTED', 'no favourite form')
        for sid, page, who in [('C24a', '/contact', gp), ('C24b', '/member/listings/new', mp), ('C24c', '/account/register', gp)]:
            who.goto(B + page); f = who.locator('form[method=post]').first
            who.evaluate("f => { f.setAttribute('novalidate',''); f.querySelectorAll('[required]').forEach(e=>e.removeAttribute('required')); }", f.element_handle())
            who.evaluate('window.scrollTo(0, document.body.scrollHeight)'); y0 = who.evaluate('scrollY')
            f.locator('button[type=submit]').first.click(); who.wait_for_load_state(); who.wait_for_timeout(400)
            y1 = who.evaluate('scrollY'); al = who.locator('.alert, .validation-summary-errors, .invalid-feedback:visible').first
            box = al.bounding_box() if al.count() else None
            rec(sid, f'After submitting {page} with errors: page position and message visibility', 'PASS' if box and 0 <= box['y'] < 800 else 'FAIL', f'scrollY before={y0} after={y1} first message box={box} msg="{flash(who)[:150]}"', shot(who, f'{sid}-after-error'))
    except Exception as e: rec('C23', 'Favourites/scroll', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C25 CMS XSS through the real editor form (new page, then unpublished)
    try:
        payload = '<p>QA_TEST_MARK</p><img src=x onerror=alert(1)><script>alert(2)</script><a href="javascript:alert(3)">x</a><p onclick="alert(4)">p</p>'
        a.goto(B + '/admin/cms/pages/new'); f = a.locator('form[method=post]').filter(has=a.locator('[name=Title]')).first
        f.locator('[name=Title]').fill('QA_TEST_ XSS page'); f.locator('[name=Slug]').fill('qa-test-xss'); f.locator('[name=Body]').fill(payload); pick(f, 'Status', 'Publish'); submit(f, a)
        pid = re.search(r'/admin/cms/pages/(\d+)', a.url); created['cms_pages'].append(pid.group(1) if pid else a.url)
        r = guest.request.get(B + '/p/qa-test-xss'); html = r.text()
        raw = re.findall(r'<img src=x onerror|<script>alert\(2\)|href="javascript:|onclick="alert', html)
        rec('C25', 'XSS payload saved through the CMS editor is sanitised on the public page', 'FAIL' if raw else 'PASS' if 'QA_TEST_MARK' in html else 'NOT TESTED', f'save url={a.url.replace(B, "")} flash="{flash(a)}" public status={r.status} marker={"QA_TEST_MARK" in html} raw tags={raw}', shot(a, 'C25-cms'))
        if pid:
            a.goto(B + f'/admin/cms/pages/{pid.group(1)}'); f = a.locator('form[method=post]').filter(has=a.locator('[name=Title]')).first
            pick(f, 'Status', 'Draft') or pick(f, 'Status', 'Archived'); submit(f, a); rec('C25r', 'QA_TEST_ CMS page set back to Draft (delete manually)', 'INFO', f'public now={guest.request.get(B + "/p/qa-test-xss").status}')
    except Exception as e: rec('C25', 'CMS XSS', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C26 upload checks through the real verification form
    try:
        for sid, name, mime, data in [('C26a', 'QA_TEST_evil.jpg', 'image/jpeg', b'MZ\x90\x00' + b'\x00' * 300), ('C26b', 'QA_TEST_evil.exe', 'application/octet-stream', b'MZ\x90\x00' + b'\x00' * 300), ('C26c', 'QA_TEST_script.svg', 'image/svg+xml', b'<svg xmlns="http://www.w3.org/2000/svg" onload="alert(1)"></svg>')]:
            pg.goto(B + '/customer/verification'); f = pg.locator('form[action="/customer/verification"]')
            pg.evaluate("f => f.querySelectorAll('input[type=file]').forEach(e=>e.removeAttribute('accept'))", f.element_handle())
            pick(f, 'docType'); fill_if(f, 'expiry', day(400)); f.locator('input[type=file]').set_input_files({'name': name, 'mimeType': mime, 'buffer': data}); submit(f, pg)
            fl = flash(pg); rec(sid, f'Upload {name} is rejected', 'PASS' if re.search(r'JPEG|PNG|PDF|not (a |an )?(allowed|supported|valid)|only|type|image', fl, re.I) and not re.search(r'uploaded|received|submitted', fl, re.I) else 'FAIL', fl[:200], shot(pg, f'{sid}-upload'))
        pg.goto(B + '/customer/verification'); rec('C26d', 'No QA_TEST_ file was stored after rejected uploads', 'PASS' if 'QA_TEST_' not in main(pg) else 'FAIL', main(pg)[:200])
    except Exception as e: rec('C26', 'Upload', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C27 payout request; C28 guest reserve attempt
    try:
        mp.goto(B + '/member/payouts'); f = mp.locator('form[action="/member/payouts/request"]'); bal = re.findall(r'(Available|Pending|On hold)[^A-Z]{0,30}AED\s*[\d,.]+', main(mp))
        if f.count(): fill_if(f, 'note', 'QA_TEST_ payout'); submit(f, mp); rec('C27', 'Member requests a payout', 'PASS' if flash(mp) else 'FAIL', f'balances={bal[:3]} flash="{flash(mp)}"', shot(mp, 'C27-payout')); created['payout_requests'].append(flash(mp)[:80])
        else: rec('C27', 'Payout request form', 'INFO', f'no request form (balances={bal[:3]}): ' + main(mp)[:200])
        a.goto(B + '/admin/payouts'); rec('C27b', 'Payout request visible to finance', 'INFO', main(a)[:250])
    except Exception as e: rec('C27', 'Payout', 'NOT TESTED', str(e)[:150])
    try:
        gp.goto(B + member_item); set_dates(gp, day(50), day(52)); f = gp.locator('form[action="/checkout/reserve"]')
        if f.locator('input[name=AcceptTerms]').count(): f.locator('input[name=AcceptTerms]').check()
        f.locator('button[type=submit]').first.click(); gp.wait_for_load_state()
        rec('C28', 'Guest who submits the reserve form is sent to login with return URL', 'PASS' if '/account/login' in gp.url and 'returnUrl' in gp.url else 'FAIL', f'url={gp.url.replace(B, "")} flash="{flash(gp)}"', shot(gp, 'C28-guest-reserve'))
    except Exception as e: rec('C28', 'Guest reserve', 'NOT TESTED', str(e)[:150])

    # ---------- C29/C30 settings change-and-verify (restored immediately)
    try:
        a.goto(B + '/admin/settings/general'); el = a.locator('[name="site.name"]'); old = el.input_value(); el.fill(old + ' QA_TEST_'); a.locator('form:has([name="site.name"]) button[type=submit]').first.click(); confirm(a)
        t = guest.request.get(B + '/').text(); hit = 'QA_TEST_' in t
        el = a.locator('[name="site.name"]'); el.fill(old); a.locator('form:has([name="site.name"]) button[type=submit]').first.click(); confirm(a); created['settings_restored'].append('site.name')
        rec('C29', 'Changing Website name in settings is reflected on the public site immediately', 'PASS' if hit else 'FAIL', f'flash="{flash(a)}" public html contains marker={hit}; restored to "{old}" ({"QA_TEST_" not in guest.request.get(B + "/").text()})')
    except Exception as e: rec('C29', 'Settings site.name', 'NOT TESTED', str(e)[:150])
    try:
        slug = None
        for pgs in json.load(open(os.path.join(QA, 'raw', 'settings.json'), encoding='utf-8')):
            if any(fld['key'] == 'brand.primaryColor' for s in pgs['sections'] for fld in s['fields']): slug = pgs['key']
        a.goto(B + f'/admin/settings/{slug}'); el = a.locator('[name="brand.primaryColor"]'); old = el.input_value(); el.fill('#123456'); a.locator('form:has([name="brand.primaryColor"]) button[type=submit]').first.click(); confirm(a)
        t = guest.request.get(B + '/').text(); hit = '#123456' in t
        el = a.locator('[name="brand.primaryColor"]'); el.fill(old); a.locator('form:has([name="brand.primaryColor"]) button[type=submit]').first.click(); confirm(a); created['settings_restored'].append('brand.primaryColor')
        rec('C30', 'Changing the brand primary colour is applied to the public CSS variable', 'PASS' if hit else 'FAIL', f'page=/admin/settings/{slug} flash="{flash(a)}" marker in public html={hit}; restored to "{old}"')
    except Exception as e: rec('C30', 'Settings brand colour', 'NOT TESTED', str(e)[:150])

    # ---------- C31 template count, C32 notification preference matrix, C33 send-test email/SMS
    try:
        a.goto(B + '/admin/notifications'); m = main(a); rows = a.locator('tbody tr').count(); pages = a.locator('a[href*="page="]').count()
        totals = re.findall(r'(\d+)\s*(?:templates|results|of \d+)', m); ev = re.findall(r'\b[a-z]+\.[a-z_.]+\b', m)
        rec('C31', 'Notification templates list: rows / pagination / distinct event keys on first page', 'INFO', f'rows on page={rows} pagination links={pages} totals text={totals[:3]} distinct event keys seen={len(set(ev))} filters={[x for x in re.findall(r"[A-Za-z /]+", m[:300])][:6]}', shot(a, 'C31-templates'))
        a.goto(B + '/admin/notifications/templates/1'); ta = a.locator('textarea[name=body]'); rec('C31b', 'Template editor is a plain textarea (no WYSIWYG, no variable picker)', 'FAIL' if ta.count() and not a.locator('.ck-editor, .tox-tinymce, .ql-editor, trix-editor').count() else 'PASS', f'textarea={ta.count()} rich editor={a.locator(".ck-editor, .tox-tinymce, .ql-editor, trix-editor").count()} placeholders text={re.findall(r"\{\{?[a-zA-Z_.]+\}?\}", main(a))[:6]}', shot(a, 'C31b-template-edit'))
        pg.goto(B + '/customer/settings'); cbs = pg.locator('input[type=checkbox]'); names = sorted({(cbs.nth(i).get_attribute('name') or '') for i in range(cbs.count())})
        rec('C32', 'Customer notification preferences: toggles available (channel x event)', 'INFO', f'checkboxes={cbs.count()} names={names[:12]} text={main(pg)[:200]}', shot(pg, 'C32-prefs'))
        for sid, slug, label in [('C33a', 'email', 'SMTP'), ('C33b', 'sms', 'SMS')]:
            a.goto(B + f'/admin/settings/{slug}'); f = a.locator('form').filter(has_text=re.compile(r'Send test', re.I)).first
            if f.count():
                fill_if(f, 'to', 'qa.test@rently.test'); fill_if(f, 'email', 'qa.test@rently.test'); fill_if(f, 'mobile', '+971500000000'); f.locator('button:has-text("Send test")').first.click(); confirm(a)
                rec(sid, f'{label} "Send test" with no credentials configured gives a clear error', 'PASS' if flash(a) and not re.search(r'sent\b', flash(a), re.I) else 'INFO', flash(a)[:200], shot(a, f'{sid}-sendtest'))
            else: rec(sid, f'{label} Send test form', 'NOT TESTED', f'no send-test form on /admin/settings/{slug}: ' + main(a)[:150])
    except Exception as e: rec('C31', 'Templates/prefs/send-test', 'NOT TESTED', traceback.format_exc()[-300:])

    # ---------- C34 no-show / reschedule actions exist?
    try:
        a.goto(B + '/admin/bookings/261047'); m = main(a).lower(); rec('C34', 'No-show / reschedule actions on a booking (admin)', 'FAIL' if not re.search(r'no.show|reschedule|change dates', m) else 'PASS', f'no-show={bool(re.search(r"no.show", m))} reschedule={bool(re.search(r"reschedule|change dates", m))} actions={[b.strip() for b in a.locator("main form button[type=submit]").all_inner_texts()][:12]}')
    except Exception as e: rec('C34', 'No-show/reschedule', 'NOT TESTED', str(e)[:150])
    br.close()
json.dump({'results': R, 'created': created}, open(os.path.join(QA, 'raw', 'scenarios2.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
from collections import Counter; print(Counter(r['result'] for r in R)); print('created', created)
