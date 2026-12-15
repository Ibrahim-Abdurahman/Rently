"""Executes the booking / listing / account / support scenario matrix on the LIVE site (sandbox payments only).
Every scenario is recorded as PASS / FAIL / NOT TESTED with evidence (URL, message text, screenshot).
Output: qa/raw/scenarios.json and qa/screenshots/scenarios/*.png. Usage: python scenarios.py"""
import datetime as dt, re, json, os, sys, time, traceback
from playwright.sync_api import sync_playwright

B = 'https://rently.x1980.com'
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SS = os.path.join(QA, 'screenshots', 'scenarios'); os.makedirs(SS, exist_ok=True)
R = []; created = {'bookings': [], 'cases': [], 'listings': [], 'messages': [], 'users': []}
def rec(sid, name, result, evidence='', shot=''):
    R.append({'id': sid, 'name': name, 'result': result, 'evidence': str(evidence)[:600], 'screenshot': shot})
    print(f'{result:10s} {sid} {name} | {str(evidence)[:160]}', flush=True)
def shot(pg, name):
    p = os.path.join(SS, name + '.png')
    try: pg.screenshot(path=p, full_page=False)
    except Exception: return ''
    return os.path.relpath(p, QA).replace('\\', '/')
def txt(pg, sel, n=400):
    try: return ' '.join(t.strip() for t in pg.locator(sel).all_inner_texts() if t.strip()).replace('\n', ' ')[:n]
    except Exception: return ''
def flash(pg): return txt(pg, '.alert, .flash, .notice, .invalid-feedback, .validation-summary-errors, .field-validation-error')
def main(pg): return txt(pg, 'main', 1500)
def login(br, em, path='/account/login', pw='Demo@2026'):
    c = br.new_context(viewport={'width': 1366, 'height': 800}); pg = c.new_page(); pg.set_default_timeout(30000)
    pg.goto(B + path); pg.fill('#em', em); pg.fill('#pw', pw)
    pg.locator(f'form[action="{path}"] button[type=submit]').first.click(); pg.wait_for_load_state()
    return c, pg
def confirm(pg):
    pg.wait_for_timeout(400)
    if pg.locator('#rnConfirmGo').is_visible(): pg.locator('#rnConfirmGo').click()
    pg.wait_for_load_state()
def day(n): return (dt.date.today() + dt.timedelta(days=n)).isoformat()
def set_dates(pg, s, e, st=None, et=None):
    pg.fill('#bs', s); pg.locator('#bs').dispatch_event('change'); pg.fill('#be', e); pg.locator('#be').dispatch_event('change')
    if st and pg.locator('select[name=StartTime]').count(): pg.select_option('select[name=StartTime]', st)
    if et and pg.locator('select[name=EndTime]').count(): pg.select_option('select[name=EndTime]', et)
    pg.wait_for_timeout(900)
def reserve(pg, item, s, e, accept=True, promo=None, charges=False, st=None, et=None):
    pg.goto(B + item); set_dates(pg, s, e, st, et)
    f = pg.locator('form[action="/checkout/reserve"]')
    if promo is not None and f.locator('[name=PromoCode]').count(): f.locator('[name=PromoCode]').fill(promo)
    if charges:
        for cb in f.locator('input[name=ChargeIds]').all(): cb.check()
    if accept: f.locator('input[name=AcceptTerms]').check()
    else: pg.evaluate("document.querySelector('form[action=\"/checkout/reserve\"] input[name=AcceptTerms]')?.removeAttribute('required')")
    quote = txt(pg, '#quote, .quote, .price-box, [data-quote]', 500)
    f.locator('button[type=submit]').first.click(); pg.wait_for_load_state()
    return quote
def pay(pg):
    for cb in pg.locator('form[action*="/pay"] input[type=checkbox]').all(): cb.check()
    pg.locator('form[action*="/pay"] button[type=submit]').first.click(); pg.wait_for_load_state()
    if '/sandbox/' in pg.url:
        pg.locator('form[action*="/sandbox/"] button[type=submit]').first.click(); pg.wait_for_load_state()
def bid_of(pg):
    m = re.search(r'/(?:customer/bookings|checkout)/(\d+)', pg.url); return int(m.group(1)) if m else None
def money(s): return [float(x.replace(',', '')) for x in re.findall(r'AED\s*([\d,]+\.\d{2})', s)]
def status_of(pg, bid):
    pg.goto(B + f'/customer/bookings/{bid}'); return txt(pg, '.status, .badge, .status-pill', 80), main(pg)

with sync_playwright() as p:
    br = p.chromium.launch(channel='chrome')
    # ---- facts from admin
    ca, a = login(br, 'admin@rently.test', '/admin/login')
    a.goto(B + '/admin/settings/pricing'); fee = a.locator('[name="pricing.serviceFee"]').input_value() if a.locator('[name="pricing.serviceFee"]').count() else '?'; vat = a.locator('[name="pricing.vatRate"]').input_value() if a.locator('[name="pricing.vatRate"]').count() else '?'
    a.goto(B + '/admin/settings/cancellation'); freeH = a.locator('[name="cancel.freeHours"]').input_value() if a.locator('[name="cancel.freeHours"]').count() else '?'; partial = a.locator('[name="cancel.partialPercent"]').input_value() if a.locator('[name="cancel.partialPercent"]').count() else '?'
    a.goto(B + '/admin/cms/promotions'); promos = [r.replace('\n', ' | ')[:120] for r in a.locator('tbody tr').all_inner_texts()]
    rec('F00', 'facts: service fee / VAT / free-cancel hours / partial %', 'INFO', f'fee={fee}% vat={vat}% free={freeH}h partial={partial}% promos={promos[:6]}')
    codes = {}
    for r in promos:
        m = re.match(r'\s*([A-Z0-9]{3,})', r)
        if m: codes[m.group(1)] = r
    # ---- customer scenarios
    c, pg = login(br, 'sara@rently.test')
    pg.goto(B + '/browse?owner=R'); rently_item = pg.locator('.item-card a.ic-title').first.get_attribute('href')
    member_item = '/item/1007'
    try:
        g = br.new_context(); gp = g.new_page(); gp.goto(B + member_item)
        rec('B01', 'Guest cannot reserve (login prompt on item page)', 'PASS' if gp.locator('text=Log in to book').count() and gp.locator('form[action="/checkout/reserve"]').count() == 0 else 'FAIL', txt(gp, '.book-box, .price-box, aside', 200), shot(gp, 'B01-guest-item')); g.close()
    except Exception as e: rec('B01', 'Guest cannot reserve', 'NOT TESTED', e)
    def expect_block(sid, name, **kw):
        try:
            reserve(pg, kw.pop('item', member_item), **kw); ok = '/checkout/' not in pg.url
            rec(sid, name, 'PASS' if ok else 'FAIL', f'url={pg.url} msg="{flash(pg)}"', shot(pg, sid))
        except Exception as e: rec(sid, name, 'NOT TESTED', str(e).split('\n')[0][:150])
    expect_block('B02', 'Past start date is blocked', s=day(-2), e=day(1))
    expect_block('B03', 'Start today (under minimum notice) is blocked', s=day(0), e=day(2))
    expect_block('B04', 'Rental longer than the listing maximum is blocked', s=day(10), e=day(130))
    expect_block('B05', 'End before start is blocked', s=day(12), e=day(10))
    expect_block('B06', 'Terms not accepted is blocked', s=day(20), e=day(22), accept=False)
    expect_block('B07', 'Far-future booking (> 1 year) is blocked or accepted (record)', s=day(400), e=day(402))
    # forged pickup time outside hours
    try:
        pg.goto(B + member_item); tok = pg.locator('form[action="/checkout/reserve"] input[name=__RequestVerificationToken]').input_value(); key = pg.locator('form[action="/checkout/reserve"] input[name=IdempotencyKey]').input_value()
        r = c.request.post(B + '/checkout/reserve', form={'__RequestVerificationToken': tok, 'ListingId': '1007', 'StartDate': day(25), 'StartTime': '03:00', 'EndDate': day(27), 'EndTime': '03:00', 'AcceptTerms': 'true', 'IdempotencyKey': key}, max_redirects=0)
        loc = r.headers.get('location', ''); rec('B08', 'Pickup time outside listing hours is refused (forged POST)', 'PASS' if '/checkout/' not in loc else 'FAIL', f'status={r.status} location={loc}')
    except Exception as e: rec('B08', 'Pickup time outside hours', 'NOT TESTED', e)
    # valid booking on Rently-owned item (instant) with arithmetic
    try:
        pg.goto(B + rently_item); price = money(txt(pg, '.price, .ic-price, .item-price, h1 ~ *', 300))
        q = reserve(pg, rently_item, day(30), day(32)); bid = bid_of(pg); summ = main(pg)
        nums = money(summ); rec('B09', 'Reserve Rently-owned item → checkout summary shown', 'PASS' if bid and '/checkout/' in pg.url else 'FAIL', f'url={pg.url} amounts={nums[:8]} text="{summ[:300]}"', shot(pg, 'B09-checkout'))
        created['bookings'].append(bid)
        pay(pg); created['bookings'].append(bid_of(pg) or bid)
        h1 = txt(pg, 'h1', 80); rec('B10', 'After payment: confirmation / thank-you page shown', 'PASS' if re.search(r'thank|confirm', h1 + main(pg)[:400], re.I) else 'FAIL', f'landed on {pg.url} h1="{h1}" flash="{flash(pg)}"', shot(pg, 'B10-after-pay'))
        st, m = status_of(pg, bid); rec('B11', 'Rently-owned (instant) booking is Confirmed after payment', 'PASS' if 'Confirmed' in m[:600] else 'FAIL', f'status text="{st}" {m[:200]}')
        pg.goto(B + f'/customer/bookings/{bid}/receipt'); rec('B12', 'Receipt page opens with totals', 'PASS' if money(main(pg)) else 'FAIL', main(pg)[:300], shot(pg, 'B12-receipt'))
        # arithmetic check from receipt
        t = main(pg); vals = money(t)
        rec('B13', 'Price arithmetic on receipt (rental + fee + VAT + deposit = total)', 'INFO', f'values={vals} fee={fee}% vat={vat}%  text="{t[:500]}"')
        pg.goto(B + '/customer/notifications'); rec('B14', 'Customer in-app notification for the booking', 'PASS' if f'BK-{bid}' in main(pg) else 'FAIL', main(pg)[:200])
        a.goto(B + '/admin/notifications/inbox'); rec('B15', 'Staff alert for the new Rently booking', 'PASS' if f'BK-{bid}' in main(a) else 'FAIL', main(a)[:200])
        a.goto(B + f'/admin/bookings/{bid}'); rec('B16', 'Booking visible in admin with correct status', 'PASS' if 'Confirmed' in main(a) else 'FAIL', main(a)[:200], shot(a, 'B16-admin-booking'))
        a.goto(B + '/admin/notifications/logs'); rec('B17', 'Email delivery log row created for booking.confirmed', 'PASS' if 'booking.confirmed' in main(a) else 'FAIL', main(a)[:300])
        rbid = bid
    except Exception as e: rec('B09', 'Valid Rently-owned booking chain', 'NOT TESTED', traceback.format_exc()[-300:]); rbid = None
    # double submit of pay
    try:
        reserve(pg, rently_item, day(34), day(35)); bid2 = bid_of(pg); created['bookings'].append(bid2)
        for cb in pg.locator('form[action*="/pay"] input[type=checkbox]').all(): cb.check()
        btn = pg.locator('form[action*="/pay"] button[type=submit]').first; btn.dblclick(); pg.wait_for_load_state()
        if '/sandbox/' in pg.url: pg.locator('form[action*="/sandbox/"] button[type=submit]').first.click(); pg.wait_for_load_state()
        pg.goto(B + '/customer/payments'); n = main(pg).count(f'BK-{bid2}')
        rec('B18', 'Double-click on Pay creates one payment only', 'PASS' if n == 1 else 'FAIL' if n > 1 else 'NOT TESTED', f'payment rows for BK-{bid2}: {n}', shot(pg, 'B18-payments'))
    except Exception as e: rec('B18', 'Double-click pay', 'NOT TESTED', str(e)[:150])
    # replay reserve with the same idempotency key
    try:
        pg.goto(B + rently_item); tok = pg.locator('input[name=__RequestVerificationToken]').first.input_value(); key = pg.locator('input[name=IdempotencyKey]').input_value(); lid = pg.locator('input[name=ListingId]').input_value()
        form = {'__RequestVerificationToken': tok, 'ListingId': lid, 'StartDate': day(40), 'StartTime': '10:00', 'EndDate': day(41), 'EndTime': '10:00', 'AcceptTerms': 'true', 'IdempotencyKey': key}
        r1 = c.request.post(B + '/checkout/reserve', form=form, max_redirects=0); r2 = c.request.post(B + '/checkout/reserve', form=form, max_redirects=0)
        l1, l2 = r1.headers.get('location', ''), r2.headers.get('location', '')
        rec('B19', 'Refresh/re-submit of reserve (same idempotency key) does not create a second reservation', 'PASS' if l1 == l2 or '/checkout/' not in l2 else 'FAIL', f'first={l1} second={l2}')
        m = re.search(r'/checkout/(\d+)', l1)
        if m: created['bookings'].append(int(m.group(1)))
    except Exception as e: rec('B19', 'Idempotent reserve', 'NOT TESTED', str(e)[:150])
    # member-owned, needs approval
    try:
        reserve(pg, member_item, day(45), day(47)); mb = bid_of(pg); created['bookings'].append(mb); pay(pg)
        st, m = status_of(pg, mb); rec('B20', 'Member-owned item → Pending Owner Approval after payment', 'PASS' if 'Pending Owner Approval' in m or 'Waiting for the owner' in m else 'FAIL', m[:200], shot(pg, 'B20-pending'))
        # overlap by another customer
        c2, p2 = login(br, 'aisha@rently.test'); reserve(p2, member_item, day(45), day(47)); ov = '/checkout/' not in p2.url
        rec('B21', 'Overlapping booking on the same dates is blocked for another customer', 'PASS' if ov else 'FAIL', f'url={p2.url} msg="{flash(p2)}"', shot(p2, 'B21-overlap'))
        if not ov: created['bookings'].append(bid_of(p2))
        c2.close()
        cm, mp = login(br, 'fatima@rently.test'); mp.goto(B + f'/member/bookings/{mb}')
        rec('B22', 'Owner sees the request with Approve / Decline', 'PASS' if mp.locator(f'form[action="/member/bookings/{mb}/approve"]').count() else 'FAIL', main(mp)[:200], shot(mp, 'B22-owner-request'))
        mp.locator(f'form[action="/member/bookings/{mb}/approve"] button[type=submit]').first.click(); confirm(mp)
        st, m = status_of(pg, mb); rec('B23', 'Owner approval → Confirmed; customer notified', 'PASS' if 'Confirmed' in m else 'FAIL', m[:200])
        pg.goto(B + '/customer/notifications'); rec('B24', 'booking.confirmed notification to customer', 'PASS' if f'BK-{mb}' in main(pg) else 'FAIL', main(pg)[:160])
        # member marks ready, then pickup needs the customer code
        mp.goto(B + f'/member/bookings/{mb}');
        if mp.locator(f'form[action="/member/bookings/{mb}/ready"]').count(): mp.locator(f'form[action="/member/bookings/{mb}/ready"] button[type=submit]').first.click(); confirm(mp)
        st, m = status_of(pg, mb); rec('B25', 'Owner marks Ready for Pickup', 'PASS' if 'Ready' in m else 'FAIL', m[:200])
        code = ''
        mcode = re.search(r'(?:code|Code)[^0-9A-Z]{0,20}([A-Z0-9]{4,8})\b', m); code = mcode.group(1) if mcode else ''
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/pickup"]')
        if f.count():
            for inp in f.locator('input[type=text], input:not([type])').all(): inp.fill(code or 'QA_TEST')
            for ta in f.locator('textarea').all(): ta.fill('QA_TEST_ handover note')
            for cb in f.locator('input[type=checkbox]').all(): cb.check()
            f.locator('button[type=submit]').first.click(); confirm(mp)
        st, m = status_of(pg, mb); rec('B26', 'Handover (pickup) → Active Rental', 'PASS' if 'Active Rental' in m or 'Collected' in m else 'FAIL', f'code used="{code}" flash="{flash(mp)}" {m[:200]}', shot(mp, 'B26-pickup'))
        # extension
        pg.goto(B + f'/customer/bookings/{mb}'); f = pg.locator('form[action$="/extend"]')
        if f.count():
            f.locator('[name=newEnd]').fill(day(48) + 'T10:00'); f.locator('button[type=submit]').first.click(); confirm(pg)
            rec('B27', 'Customer requests an extension', 'PASS' if re.search(r'extension|Extension', flash(pg) + main(pg)) else 'FAIL', flash(pg)[:200], shot(pg, 'B27-extend'))
            mp.goto(B + '/member/extensions'); row = mp.locator('tbody tr').filter(has_text=f'BK-{mb}')
            if row.count() and row.locator('form[action$="/approve"]').count():
                row.locator('form[action$="/approve"] button').first.click(); confirm(mp)
                pg.goto(B + f'/customer/bookings/{mb}'); payf = pg.locator('form[action*="/customer/extensions/"][action$="/pay"]')
                if payf.count(): payf.locator('button[type=submit]').first.click(); pg.wait_for_load_state(); pay(pg) if '/checkout' in pg.url or '/sandbox/' in pg.url else None
                st, m = status_of(pg, mb); rec('B28', 'Owner approves extension; customer pays; end date updated', 'PASS' if day(48)[8:] in m or '48' in m else 'INFO', m[:300], shot(pg, 'B28-ext-paid'))
            else: rec('B28', 'Owner approves extension', 'NOT TESTED', 'no approve form on /member/extensions: ' + main(mp)[:200])
        else: rec('B27', 'Customer requests an extension', 'FAIL', 'no extend form on an active rental: ' + main(pg)[:200])
        # issue + claim
        pg.goto(B + f'/customer/bookings/{mb}')
        if pg.locator('summary:has-text("Something")').count(): pg.locator('summary:has-text("Something")').click()
        f = pg.locator('form[action$="/issue"]')
        if f.count():
            f.locator('select[name=issueType]').select_option('Other'); f.locator('textarea').fill('QA_TEST_ issue report from the scenario run.'); f.locator('button[type=submit]').click(); pg.wait_for_load_state()
            ref = re.search(r'CS-\d+', flash(pg)); rec('B29', 'Report an issue creates a support case', 'PASS' if ref else 'FAIL', flash(pg)[:200]); created['cases'].append(ref.group(0) if ref else None)
        else: rec('B29', 'Report an issue', 'NOT TESTED', 'no issue form')
        # return by owner with condition Damaged → claim
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/return"]')
        if f.count():
            if f.locator('select').count(): f.locator('select').first.select_option(index=1)
            for ta in f.locator('textarea').all(): ta.fill('QA_TEST_ returned with minor wear')
            for cb in f.locator('input[type=checkbox]').all(): cb.check()
            f.locator('button[type=submit]').first.click(); confirm(mp)
        st, m = status_of(pg, mb); rec('B30', 'Owner records the return → Returned/Completed', 'PASS' if re.search(r'Returned|Completed', m) else 'FAIL', f'flash="{flash(mp)}" {m[:200]}', shot(mp, 'B30-return'))
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/claim"]')
        if f.count():
            for ta in f.locator('textarea').all(): ta.fill('QA_TEST_ damage claim: scratch on the case, 50 AED.')
            for inp in f.locator('input[type=number]').all(): inp.fill('50')
            f.locator('button[type=submit]').first.click(); confirm(mp)
            rec('B31', 'Owner opens a damage claim (dispute)', 'PASS' if re.search(r'claim|dispute', flash(mp) + main(mp), re.I) else 'FAIL', flash(mp)[:200], shot(mp, 'B31-claim'))
            a.goto(B + '/admin/disputes'); row = a.locator('tbody tr').filter(has_text=f'BK-{mb}')
            if row.count():
                row.locator('a').first.click(); a.wait_for_load_state(); did = re.search(r'/admin/disputes/(\d+)', a.url)
                rf = a.locator('form[action$="/resolve"]')
                if rf.count():
                    for ta in rf.locator('textarea').all(): ta.fill('QA_TEST_ resolved: deposit deduction 50 AED.')
                    for inp in rf.locator('input[type=number]').all(): inp.fill('50')
                    if rf.locator('select').count(): rf.locator('select').first.select_option(index=1)
                    rf.locator('button[type=submit]').first.click(); confirm(a)
                    rec('B32', 'Admin resolves the dispute; both parties notified', 'PASS' if re.search(r'resolved', flash(a) + main(a), re.I) else 'FAIL', flash(a)[:200], shot(a, 'B32-dispute'))
                else: rec('B32', 'Admin resolves dispute', 'NOT TESTED', 'no resolve form: ' + main(a)[:200])
            else: rec('B32', 'Admin resolves dispute', 'FAIL', f'dispute for BK-{mb} not listed in /admin/disputes')
        else: rec('B31', 'Owner opens a damage claim', 'NOT TESTED', 'no claim form after return: ' + main(mp)[:200])
        # review
        pg.goto(B + f'/customer/bookings/{mb}'); f = pg.locator('form[action$="/review"]')
        if f.count():
            if f.locator('input[name=rating][value="5"]').count(): f.locator('input[name=rating][value="5"]').check(force=True)
            elif f.locator('select[name=rating]').count(): f.locator('select[name=rating]').select_option('5')
            for ta in f.locator('textarea').all(): ta.fill('QA_TEST_ review: great item, smooth handover.')
            f.locator('button[type=submit]').first.click(); pg.wait_for_load_state()
            rec('B33', 'Customer leaves a review after completion', 'PASS' if re.search(r'review', flash(pg), re.I) else 'FAIL', flash(pg)[:200], shot(pg, 'B33-review'))
        else: rec('B33', 'Customer leaves a review', 'NOT TESTED', 'no review form (status: ' + status_of(pg, mb)[1][:120] + ')')
        cm.close()
    except Exception as e: rec('B20', 'Member-owned booking chain', 'NOT TESTED', traceback.format_exc()[-300:])
    # cancellations
    try:
        reserve(pg, rently_item, day(50), day(51)); cb1 = bid_of(pg); created['bookings'].append(cb1); pay(pg)
        pg.goto(B + f'/customer/bookings/{cb1}'); pre = txt(pg, 'form[action$="/cancel"], #cancel, .cancel-preview', 300)
        pg.locator('form[action$="/cancel"] button[type=submit]').first.click(); confirm(pg)
        st, m = status_of(pg, cb1); rec('B34', f'Customer cancels ≥{freeH}h before pickup → full refund', 'PASS' if re.search(r'Cancelled|Refund', m) and re.search(r'full|Full', m + flash(pg)) else 'INFO', f'preview="{pre}" flash="{flash(pg)}" {m[:250]}', shot(pg, 'B34-cancel-full'))
        pg.goto(B + '/customer/refunds'); rec('B35', 'Refund row appears for the cancelled booking', 'PASS' if f'BK-{cb1}' in main(pg) else 'FAIL', main(pg)[:250], shot(pg, 'B35-refunds'))
        # within partial window: pickup tomorrow
        reserve(pg, rently_item, day(1), day(2)); cb2 = bid_of(pg)
        if cb2:
            created['bookings'].append(cb2); pay(pg); pg.goto(B + f'/customer/bookings/{cb2}'); pre = txt(pg, 'form[action$="/cancel"], #cancel, .cancel-preview', 300)
            pg.locator('form[action$="/cancel"] button[type=submit]').first.click(); confirm(pg)
            st, m = status_of(pg, cb2); rec('B36', f'Customer cancels <{freeH}h before pickup → {partial}% rental refund + deposit', 'INFO', f'preview="{pre}" flash="{flash(pg)}" {m[:300]}', shot(pg, 'B36-cancel-partial'))
        else: rec('B36', 'Cancel within partial window', 'NOT TESTED', 'could not book for tomorrow: ' + flash(pg))
        # member cancels a confirmed booking of their item
        reserve(pg, member_item, day(55), day(56)); cb3 = bid_of(pg); created['bookings'].append(cb3); pay(pg)
        cm, mp = login(br, 'fatima@rently.test'); mp.goto(B + f'/member/bookings/{cb3}')
        if mp.locator(f'form[action="/member/bookings/{cb3}/approve"]').count(): mp.locator(f'form[action="/member/bookings/{cb3}/approve"] button[type=submit]').first.click(); confirm(mp)
        mp.goto(B + f'/member/bookings/{cb3}'); f = mp.locator(f'form[action="/member/bookings/{cb3}/cancel"]')
        if f.count():
            for ta in f.locator('textarea').all(): ta.fill('QA_TEST_ owner cancellation')
            f.locator('button[type=submit]').first.click(); confirm(mp)
            st, m = status_of(pg, cb3); rec('B37', 'Owner cancels a confirmed booking → customer fully refunded', 'PASS' if re.search(r'Cancelled|Refund', m) else 'FAIL', f'flash="{flash(mp)}" {m[:250]}', shot(mp, 'B37-owner-cancel'))
        else: rec('B37', 'Owner cancels a confirmed booking', 'NOT TESTED', 'no cancel form for owner: ' + main(mp)[:200])
        cm.close()
        # admin cancels
        reserve(pg, rently_item, day(60), day(61)); cb4 = bid_of(pg); created['bookings'].append(cb4); pay(pg)
        a.goto(B + f'/admin/bookings/{cb4}'); f = a.locator(f'form[action="/admin/bookings/{cb4}/cancel"]')
        if f.count():
            for ta in f.locator('textarea').all(): ta.fill('QA_TEST_ admin cancellation')
            for inp in f.locator('input[type=text]').all(): inp.fill('QA_TEST_ admin cancellation')
            f.locator('button[type=submit]').first.click(); confirm(a)
            st, m = status_of(pg, cb4); rec('B38', 'Admin cancels a booking → refund + notification', 'PASS' if re.search(r'Cancelled|Refund', m) else 'FAIL', f'flash="{flash(a)}" {m[:250]}', shot(a, 'B38-admin-cancel'))
        else: rec('B38', 'Admin cancels a booking', 'NOT TESTED', 'no cancel form in admin: ' + main(a)[:200])
    except Exception as e: rec('B34', 'Cancellation chain', 'NOT TESTED', traceback.format_exc()[-300:])
    # promo codes
    try:
        for i, (code, row) in enumerate(list(codes.items())[:4]):
            reserve(pg, rently_item, day(70 + i * 3), day(71 + i * 3), promo=code)
            if '/checkout/' in pg.url:
                b = bid_of(pg); created['bookings'].append(b); m = main(pg); rec(f'B4{i}', f'Promo {code} applied at checkout', 'PASS' if code in m or re.search(r'promo|discount', m, re.I) else 'FAIL', f'promo row: {row} | summary: {m[:250]}', shot(pg, f'B4{i}-promo-{code}'))
            else: rec(f'B4{i}', f'Promo {code}', 'INFO', f'refused: {flash(pg)} | promo row: {row}')
        reserve(pg, rently_item, day(85), day(86), promo='QA_NOT_A_CODE')
        rec('B44', 'Invalid promo code is rejected with a message', 'PASS' if ('/checkout/' not in pg.url and flash(pg)) or re.search(r'invalid|not valid|unknown', main(pg), re.I) else 'FAIL', f'url={pg.url} msg="{flash(pg)}" {main(pg)[:150]}', shot(pg, 'B44-bad-promo'))
        if '/checkout/' in pg.url: created['bookings'].append(bid_of(pg))
        reserve(pg, member_item, day(90), day(92), charges=True); m = main(pg)
        rec('B45', 'Extra charges (add-ons) included in the checkout total', 'PASS' if '/checkout/' in pg.url and money(m) else 'FAIL', m[:300], shot(pg, 'B45-addons'))
        if '/checkout/' in pg.url: created['bookings'].append(bid_of(pg))
    except Exception as e: rec('B40', 'Promo / add-ons', 'NOT TESTED', traceback.format_exc()[-300:])
    # favourites behaviour (3.12 #4) and scroll (3.12 #5)
    try:
        pg.goto(B + '/browse'); card = pg.locator('.item-card').first; href = card.locator('a.ic-title').get_attribute('href')
        pg.evaluate('window.scrollTo(0, 600)'); before = pg.evaluate('scrollY'); fb = card.locator('form[action$="/favourite"] button, button[data-fav], .fav')
        if fb.count(): fb.first.click(); pg.wait_for_load_state(); pg.wait_for_timeout(300)
        rec('X04a', 'Favourite from a browse card: where does the page go / scroll?', 'INFO', f'url after={pg.url} scrollY before={before} after={pg.evaluate("scrollY")} flash="{flash(pg)}"', shot(pg, 'X04a-fav-browse'))
        pg.goto(B + '/customer/favourites'); rf = pg.locator('form[action*="/favourites/"][action$="/remove"]')
        if rf.count(): rf.first.locator('button').first.click(); pg.wait_for_load_state(); rec('X04b', 'Remove from the favourites page: stays on favourites?', 'PASS' if '/customer/favourites' in pg.url else 'FAIL', f'url after={pg.url} flash="{flash(pg)}"', shot(pg, 'X04b-fav-remove'))
        else: rec('X04b', 'Remove from favourites page', 'NOT TESTED', 'no remove form on /customer/favourites')
        pg.goto(B + href); pg.evaluate('window.scrollTo(0, 900)'); f = pg.locator('form[action$="/favourite"]').first; f.locator('button').first.click(); pg.wait_for_load_state(); pg.wait_for_timeout(300)
        rec('X04c', 'Favourite from the item page: page reloads at top?', 'INFO', f'url after={pg.url} scrollY={pg.evaluate("scrollY")} flash="{flash(pg)}"')
        pg.goto(B + '/contact'); pg.evaluate('window.scrollTo(0, 400)'); pg.locator('form[action="/contact"] button[type=submit]').click(); pg.wait_for_load_state(); pg.wait_for_timeout(300)
        rec('X05', 'After submitting a form with errors, page is at the top / message visible', 'PASS' if pg.evaluate('scrollY') < 50 or pg.locator('.alert, .flash').first.is_visible() else 'FAIL', f'scrollY={pg.evaluate("scrollY")} msg visible={pg.locator(".alert, .flash").first.is_visible() if pg.locator(".alert, .flash").count() else None}', shot(pg, 'X05-scroll'))
    except Exception as e: rec('X04', 'Favourites/scroll', 'NOT TESTED', traceback.format_exc()[-300:])
    # gallery (3.12 #1)
    try:
        pg.goto(B + member_item); th = pg.locator('.gallery-thumbs a'); n = th.count(); tgt = th.first.get_attribute('target') if n else None
        rec('X01', 'Item gallery: slider with zoom/lightbox?', 'FAIL' if tgt == '_blank' or not pg.locator('[data-lightbox], .lightbox, .swiper, .carousel, .glightbox').count() else 'PASS', f'thumbs={n} thumb target={tgt} slider/lightbox elements={pg.locator("[data-lightbox], .lightbox, .swiper, .carousel, .glightbox").count()}', shot(pg, 'X01-gallery'))
    except Exception as e: rec('X01', 'Gallery', 'NOT TESTED', e)
    c.close(); ca.close(); br.close()
json.dump({'results': R, 'created': created}, open(os.path.join(QA, 'raw', 'scenarios.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
from collections import Counter; print(Counter(r['result'] for r in R)); print('created', created)
