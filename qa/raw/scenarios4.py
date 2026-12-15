"""Fourth scenario run (continues the two same-day chains BK-261055 / BK-261056 from Active Rental and re-checks promo/favourites/scroll items) on LIVE (sandbox payments only): same-day bookings (2 h notice, 12 h pickup window) so the full
handover -> return -> review and approval -> handover -> issue -> damaged return -> claim -> admin resolution chains can be
executed today; plus re-scored items from run 2 (extension pay, cancel refund amounts, promo HUB50, favourites,
scroll-after-error, payout rule, guest reserve, template count, notifications). Output: qa/raw/scenarios4.json"""
import datetime as dt, re, json, os, time, traceback
from playwright.sync_api import sync_playwright
B = 'https://rently.x1980.com'
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SS = os.path.join(QA, 'screenshots', 'scenarios'); os.makedirs(SS, exist_ok=True)
R = []; created = {'bookings': [], 'cases': [], 'disputes': [], 'reviews': [], 'messages': []}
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
def main(pg): return txt(pg, 'main', 2500)
def body(pg): return pg.locator('body').inner_text()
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
def set_dates(pg, s, e, st=None, et=None):
    pg.fill('#bs', s); pg.locator('#bs').dispatch_event('change'); pg.fill('#be', e); pg.locator('#be').dispatch_event('change')
    if st and pg.locator('select[name=StartTime]').count(): pg.select_option('select[name=StartTime]', st)
    if et and pg.locator('select[name=EndTime]').count(): pg.select_option('select[name=EndTime]', et)
    pg.wait_for_timeout(900)
def reserve(pg, item, s, e, promo=None, st=None, et=None):
    pg.goto(B + item); set_dates(pg, s, e, st, et)
    f = pg.locator('form[action="/checkout/reserve"]')
    if promo is not None and f.locator('[name=PromoCode]').count(): f.locator('[name=PromoCode]').fill(promo)
    f.locator('input[name=AcceptTerms]').check(); f.locator('button[type=submit]').first.click(); pg.wait_for_load_state()
def pay(pg):
    for cb in pg.locator('form[action*="/pay"] input[type=checkbox]').all(): cb.check()
    pg.locator('form[action*="/pay"] button[type=submit]').first.click(); pg.wait_for_load_state()
    if '/sandbox/' in pg.url: pg.locator('form[action*="/sandbox/"] button[type=submit]').first.click(); pg.wait_for_load_state()
def bid_of(pg):
    m = re.search(r'/(?:customer/bookings|checkout)/(\d+)', pg.url); return int(m.group(1)) if m else None
def money(s): return [float(x.replace(',', '')) for x in re.findall(r'AED\s*([\d,]+\.\d{2})', s)]
def status_of(pg, bid, area='customer'):
    pg.goto(B + f'/{area}/bookings/{bid}'); return (pg.locator('main .status').first.inner_text().strip() if pg.locator('main .status').count() else '?'), main(pg)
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
        try: el.first.fill(value, force=True)
        except Exception: pass
def submit(form, pg, reason=None):
    form.locator('button[type=submit], input[type=submit]').first.click(force=True); confirm(pg, reason)
def rate(pg, f, item=5, service=4):
    pg.evaluate("([f,i,s]) => { for (const [n,v] of [['itemRating',i],['serviceRating',s],['rating',i]]) { const r=f.querySelector(`input[name=${n}][value='${v}']`); if(r){r.checked=true; r.dispatchEvent(new Event('change',{bubbles:true}));} const sl=f.querySelector(`select[name=${n}]`); if(sl) sl.value=String(v); } }", [f.element_handle(), item, service])
def handover_chain(sid, bid, renter, owner, owner_area, label):
    """owner side (member or admin) pickup + renter pickup -> Active Rental"""
    owner.goto(B + f'/{owner_area}/bookings/{bid}'); f = owner.locator(f'form[action="/{owner_area}/bookings/{bid}/pickup"]')
    if not f.count(): rec(sid + 'a', f'{label}: owner-side pickup form present', 'FAIL', f'no pickup form; status={owner.locator("main .status").first.inner_text() if owner.locator("main .status").count() else "?"}'); return False
    pick(f, 'idCheck', 'Emirates'); pick(f, 'condition'); fill_if(f, 'accessories', 'QA_TEST_ charger, case'); fill_if(f, 'notes', 'QA_TEST_ handover'); submit(f, owner)
    rec(sid + 'a', f'{label}: owner side confirms handover (ID check + condition + accessories)', 'PASS' if re.search(r'confirmed|recorded|Handover', flash(owner), re.I) and not re.search(r'can only|Confirm that', flash(owner)) else 'FAIL', flash(owner)[:200], shot(owner, f'{sid}a-owner-pickup'))
    st, m = status_of(renter, bid); rec(sid + 'b', f'{label}: status after one-sided pickup (should still wait for renter)', 'INFO', f'status={st}')
    f = renter.locator(f'form[action="/customer/bookings/{bid}/pickup"]')
    if not f.count(): rec(sid + 'c', f'{label}: renter pickup form present', 'FAIL', 'no renter pickup form; ' + m[:200]); return False
    pick(f, 'condition'); fill_if(f, 'notes', 'QA_TEST_ renter collected'); submit(f, renter)
    st, m = status_of(renter, bid); rec(sid + 'c', f'{label}: renter confirms pickup -> Active Rental', 'PASS' if st == 'Active Rental' else 'FAIL', f'flash="{flash(renter)}" status={st}', shot(renter, f'{sid}c-active'))
    return st == 'Active Rental'


with sync_playwright() as p:
    br = p.chromium.launch(channel='chrome')
    ca, a = login(br, 'admin@rently.test', '/admin/login'); c, pg = login(br, 'sara@rently.test'); cm, mp = login(br, 'fatima@rently.test')
    guest = br.new_context(viewport={'width': 1366, 'height': 800}); gp = guest.new_page(); gp.set_default_timeout(25000)
    rb, mb = 261055, 261056
    for sid, b, exp, label in [('D01', rb, 'Active Rental', 'Rently same-day booking after pay + both-side pickup'), ('E01', mb, 'Active Rental', 'Member same-day booking after approve + both-side pickup')]:
        st, m = status_of(pg, b); rec(sid + 'x', f'Re-read status BK-{b}: {label}', 'PASS' if st == exp else 'FAIL', f'status badge="{st}" timeline={re.findall(r"(Pending Payment|Confirmed|Pending Owner Approval|Ready for Pickup|Active Rental)[^\n]{0,60}", m)[:6]}')
    # ---------- D continued: return both sides, review, deposit
    try:
        pg.goto(B + f'/customer/bookings/{rb}'); f = pg.locator(f'form[action="/customer/bookings/{rb}/return"]')
        if f.count(): pick(f, 'condition', 'Good'); fill_if(f, 'notes', 'QA_TEST_ returned fine'); submit(f, pg); rec('D04a', 'Renter marks the item as returned', 'PASS' if flash(pg) and not re.search(r'can only', flash(pg)) else 'FAIL', flash(pg)[:200])
        else: rec('D04a', 'Renter return form', 'FAIL', 'no return form during Active Rental: ' + main(pg)[:200])
        st, m = status_of(pg, rb); rec('D04x', 'Status after renter-only return confirmation', 'INFO', f'status={st}')
        a.goto(B + f'/admin/bookings/{rb}'); f = a.locator(f'form[action="/admin/bookings/{rb}/return"]')
        if f.count():
            pick(f, 'condition', 'Good'); fill_if(f, 'notes', 'QA_TEST_ staff return'); submit(f, a); st, m = status_of(pg, rb)
            rec('D04b', 'Staff confirms return -> Returned; deposit scheduled for release after claim window', 'PASS' if st in ('Returned', 'Completed') else 'FAIL', f'flash="{flash(a)}" status={st} deposit={re.findall(r"[Dd]eposit[^.]{0,90}", m)[:2]}', shot(a, 'D04b-returned'))
        else: rec('D04b', 'Staff return form', 'FAIL', 'no return form: ' + main(a)[:200])
        pg.goto(B + f'/customer/bookings/{rb}'); f = pg.locator(f'form[action="/customer/bookings/{rb}/review"]')
        if f.count():
            rate(pg, f); fill_if(f, 'headline', 'QA_TEST_ great scooter'); fill_if(f, 'body', 'QA_TEST_ review body with more than twenty characters for validation.'); submit(f, pg)
            rec('D05a', 'Renter leaves a review after return', 'PASS' if re.search(r'Thanks for your review', flash(pg)) else 'FAIL', flash(pg)[:200], shot(pg, 'D05a-review')); created['reviews'].append(rb)
            a.goto(B + '/admin/reviews'); rec('D05b', 'Review appears in admin moderation list', 'PASS' if 'QA_TEST_' in body(a) else 'FAIL', re.findall(r'[^\n]*QA_TEST_[^\n]*', body(a))[:2])
            gp.goto(B + '/item/1041'); rec('D05c', 'Review visible on the public item page', 'PASS' if 'QA_TEST_ great scooter' in body(gp) else 'INFO', f'shown={"QA_TEST_ great scooter" in body(gp)} (may require moderation)')
            pg.goto(B + f'/customer/bookings/{rb}'); f2 = pg.locator(f'form[action="/customer/bookings/{rb}/review"]'); rec('D05d', 'Second review on the same booking is not offered', 'PASS' if not f2.count() else 'FAIL', f'review form still shown={f2.count()}')
        else: rec('D05a', 'Review form after return', 'FAIL', f'no review form; status={status_of(pg, rb)[0]}')
        pg.goto(B + f'/customer/bookings/{rb}'); m = main(pg); rec('D06', 'Deposit state after return (customer view)', 'INFO', re.findall(r'[Dd]eposit[^.]{0,100}', m)[:3])
        a.goto(B + f'/admin/bookings/{rb}'); rec('D06b', 'Admin booking timeline for the completed chain', 'INFO', re.findall(r'(Pending Payment|Confirmed|Active Rental|Returned|Completed) – [^\n]{0,60}', main(a))[:8], shot(a, 'D06b-admin-timeline'))
    except Exception as e: rec('D04', 'Rently chain continued', 'NOT TESTED', traceback.format_exc()[-300:])
    # ---------- E continued: issue, extension, damaged return, claim, evidence, resolve, reviews
    try:
        pg.goto(B + f'/customer/bookings/{mb}'); f = pg.locator(f'form[action="/customer/bookings/{mb}/issue"]')
        if f.count():
            pick(f, 'issueType'); pick(f, 'urgency'); fill_if(f, 'description', 'QA_TEST_ one speaker cable is missing, please advise.'); submit(f, pg)
            ref = re.search(r'CS-\d+', flash(pg) + body(pg)); rec('E07', 'Report an issue during the rental creates a support case', 'PASS' if ref or re.search(r'support|case|received', flash(pg), re.I) else 'FAIL', flash(pg)[:200], shot(pg, 'E07-issue'))
            if ref: created['cases'].append(ref.group(0))
            a.goto(B + '/admin/cases'); rec('E07b', 'Case visible to staff with the booking reference', 'PASS' if f'BK-{mb}' in body(a) or 'QA_TEST_' in body(a) else 'FAIL', re.findall(r'[^\n]*(?:QA_TEST_|BK-%d)[^\n]*' % mb, body(a))[:2])
        else: rec('E07', 'Report an issue form', 'FAIL', 'no issue form on active rental')
        pg.goto(B + f'/customer/bookings/{mb}'); f = pg.locator(f'form[action="/customer/bookings/{mb}/extend"]')
        if f.count():
            fill_if(f, 'newEnd', (dt.date.today() + dt.timedelta(days=2)).isoformat() + 'T10:00'); fill_if(f, 'message', 'QA_TEST_ one more day please'); submit(f, pg)
            rec('E08', 'Extension request during an active rental', 'PASS' if re.search(r'Extension requested', flash(pg)) else 'FAIL', flash(pg)[:200])
            mp.goto(B + f'/member/bookings/{mb}'); f2 = mp.locator('form[action*="/member/extensions/"][action$="/approve"]').first
            if not f2.count(): mp.goto(B + '/member/extensions'); f2 = mp.locator('form[action*="/member/extensions/"][action$="/approve"]').first
            if f2.count():
                submit(f2, mp); rec('E08b', 'Owner approves the extension', 'PASS' if re.search(r'approved', flash(mp), re.I) else 'FAIL', flash(mp)[:200])
                pg.goto(B + f'/customer/bookings/{mb}'); before = re.findall(r'\d{1,2} \w{3} 20\d\d, \d\d:\d\d', main(pg))[:2]; f3 = pg.locator('form[action*="/customer/extensions/"][action$="/pay"]').first
                if f3.count():
                    submit(f3, pg)
                    if '/sandbox/' in pg.url: pg.locator('form[action*="/sandbox/"] button[type=submit]').first.click(); pg.wait_for_load_state()
                    elif 'pay' in pg.url: pay(pg)
                    st, m = status_of(pg, mb); after = re.findall(r'\d{1,2} \w{3} 20\d\d, \d\d:\d\d', m)[:2]
                    rec('E08c', 'Customer pays the extension (sandbox) -> return date updated', 'PASS' if before != after else 'FAIL', f'flash="{flash(pg)}" before={before} after={after} status={st}', shot(pg, 'E08c-ext-paid'))
                else: rec('E08c', 'Pay extension form for the customer', 'FAIL', 'no pay form after approval: ' + main(pg)[:200])
            else: rec('E08b', 'Owner approve-extension form', 'INFO', 'approve form not on booking page or /member/extensions; extensions page text: ' + main(mp)[:200])
        else: rec('E08', 'Extension form on active rental', 'FAIL', 'no extend form')
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/return"]')
        if f.count():
            pick(f, 'condition', 'Damaged'); fill_if(f, 'notes', 'QA_TEST_ x'); submit(f, mp); rec('E09a', 'Damaged return with a too-short description is rejected', 'PASS' if re.search(r'at least 10', flash(mp)) else 'FAIL', flash(mp)[:200])
            mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/return"]'); pick(f, 'condition', 'Damaged'); fill_if(f, 'notes', 'QA_TEST_ deep scratch on the front panel, grille bent'); submit(f, mp)
            st, m = status_of(pg, mb); rec('E09b', 'Owner records a damaged return -> Returned; prompted to open a claim', 'PASS' if st in ('Returned', 'Completed') and re.search(r'claim', flash(mp), re.I) else 'FAIL', f'flash="{flash(mp)}" status={st}', shot(mp, 'E09b-return'))
        else: rec('E09a', 'Owner return form', 'FAIL', 'no return form; status=%s' % status_of(pg, mb)[0])
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/claim"]')
        if f.count():
            pick(f, 'disputeType'); fill_if(f, 'claimAmount', '99999'); fill_if(f, 'description', 'QA_TEST_ amount above deposit should be rejected by validation.'); submit(f, mp)
            rec('E10a', 'Claim above the deposit amount is rejected', 'PASS' if re.search(r'deposit|maximum|at most|exceed|between', flash(mp), re.I) else 'FAIL', flash(mp)[:200])
            mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/claim"]'); pick(f, 'disputeType'); fill_if(f, 'claimAmount', '150'); fill_if(f, 'description', 'QA_TEST_ front grille bent and panel scratched during rental; repair quote AED 150.'); submit(f, mp)
            rec('E10b', 'Owner opens a damage claim against the deposit', 'PASS' if re.search(r'claim|dispute', flash(mp), re.I) and not re.search(r'error|can.t|cannot|at least|between', flash(mp), re.I) else 'FAIL', flash(mp)[:200], shot(mp, 'E10b-claim'))
            pg.goto(B + '/customer/notifications'); rec('E10c', 'Renter notified about the claim', 'PASS' if re.search(r'claim|dispute', body(pg), re.I) and f'BK-{mb}' in body(pg) else 'FAIL', re.findall(r'[^\n]*BK-%d[^\n]*' % mb, body(pg))[:3])
            st, m = status_of(pg, mb); rec('E10d', 'Booking / deposit state while the claim is open', 'INFO', f'status={st} deposit={re.findall(r"[Dd]eposit[^.]{0,90}", m)[:2]}')
            pg.goto(B + '/customer/claims'); f = pg.locator('form[action*="/customer/claims/"][action$="/evidence"]').first
            if not f.count():
                l = pg.locator('a[href*="/customer/claims/"]').first
                if l.count(): pg.goto(B + l.get_attribute('href')); f = pg.locator('form[action*="/evidence"]').first
            if f.count():
                if f.locator('textarea, input[type=text]').count(): f.locator('textarea, input[type=text]').first.fill('QA_TEST_ renter response: the grille was already bent at pickup, see my pickup note.')
                if f.locator('input[type=file]').count(): f.locator('input[type=file]').set_input_files({'name': 'QA_TEST_evidence.png', 'mimeType': 'image/png', 'buffer': bytes.fromhex('89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000d4944415478da63f8cfc0000000030001ab1e5f6a0000000049454e44ae426082')})
                submit(f, pg); rec('E10e', 'Renter adds evidence / response to the claim', 'PASS' if flash(pg) and not re.search(r'error|wrong', flash(pg), re.I) else 'FAIL', flash(pg)[:200], shot(pg, 'E10e-evidence'))
            else: rec('E10e', 'Renter evidence form on /customer/claims', 'FAIL', 'no evidence form: ' + main(pg)[:200])
            a.goto(B + '/admin/disputes'); href = None
            for row in a.locator('tbody tr').all():
                if f'BK-{mb}' in row.inner_text():
                    h = row.locator('a[href*="/admin/disputes/"]').first
                    if h.count(): href = h.get_attribute('href'); break
            if href:
                a.goto(B + href); created['disputes'].append(href); f = a.locator('form[action$="/review"]').first
                if f.count(): submit(f, a); rec('E11a', 'Admin marks the dispute Under review', 'PASS' if flash(a) else 'INFO', flash(a)[:150])
                f = a.locator('form[action$="/resolve"]').first
                if f.count():
                    opts = f.locator('select[name=decision] option').evaluate_all('o=>o.map(x=>x.value+"="+x.textContent.trim())')
                    dec = pick(f, 'decision', 'partial') or pick(f, 'decision'); fill_if(f, 'deduct', '100'); fill_if(f, 'refund', '0'); fill_if(f, 'reason', 'QA_TEST_ evidence supports a partial deduction of AED 100 for the grille.'); submit(f, a)
                    rec('E11b', f'Admin resolves the dispute (options={opts}; chosen={dec}, deduct AED 100)', 'PASS' if re.search(r'resolved|Resolved|decision', flash(a) + main(a)) and not re.search(r'error|invalid', flash(a), re.I) else 'FAIL', flash(a)[:200], shot(a, 'E11b-resolve'))
                    pg.goto(B + '/customer/notifications'); mp.goto(B + '/member/notifications')
                    rec('E11c', 'Both parties notified of the resolution', 'PASS' if re.search(r'resol|decid', body(pg), re.I) and re.search(r'resol|decid', body(mp), re.I) else 'FAIL', f'customer={re.findall(r"[^\n]*(?:resol|decid)[^\n]*", body(pg), re.I)[:1]} owner={re.findall(r"[^\n]*(?:resol|decid)[^\n]*", body(mp), re.I)[:1]}')
                    st, m = status_of(pg, mb); a.goto(B + f'/admin/bookings/{mb}'); am = main(a)
                    rec('E11d', 'Deposit split after resolution (AED 100 to owner, remainder released to renter)', 'PASS' if re.search(r'100\.00', am) and re.search(r'1,400\.00', am) else 'INFO', f'status={st} customer deposit={re.findall(r"[Dd]eposit[^.]{0,90}", m)[:3]} admin={re.findall(r"(?:[Dd]educt|[Rr]elease|[Rr]efund)[^.]{0,80}", am)[:4]}', shot(a, 'E11d-after-resolve'))
                    mp.goto(B + '/member/earnings'); rec('E11e', 'Deduction appears in owner earnings', 'PASS' if re.search(r'claim|deposit|deduction', body(mp), re.I) and '100.00' in body(mp) else 'INFO', re.findall(r'[^\n]*(?:laim|eduction|eposit)[^\n]*', body(mp))[:3])
                else: rec('E11b', 'Admin resolve form', 'FAIL', 'no resolve form: ' + main(a)[:200])
            else: rec('E11a', 'Dispute listed in admin', 'FAIL', f'BK-{mb} not found in /admin/disputes: ' + main(a)[:200])
        else: rec('E10a', 'Owner claim form after damaged return', 'FAIL', f'no claim form; status={status_of(pg, mb)[0]}')
        mp.goto(B + f'/member/bookings/{mb}'); f = mp.locator(f'form[action="/member/bookings/{mb}/review"]')
        if f.count():
            rate(mp, f, 4, None); fill_if(f, 'headline', 'QA_TEST_ careful renter'); fill_if(f, 'body', 'QA_TEST_ owner review body with more than twenty characters.'); submit(f, mp)
            rec('E12a', 'Owner reviews the renter', 'PASS' if re.search(r'review', flash(mp), re.I) and not re.search(r'error|fix|required|choose', flash(mp), re.I) else 'FAIL', flash(mp)[:200])
        else: rec('E12a', 'Owner -> renter review form', 'INFO', 'no owner review form on the booking page')
        pg.goto(B + f'/customer/bookings/{mb}'); f = pg.locator(f'form[action="/customer/bookings/{mb}/review"]')
        if f.count():
            rate(pg, f, 4, 5); fill_if(f, 'headline', 'QA_TEST_ loud and clear'); fill_if(f, 'body', 'QA_TEST_ renter review of a member item, more than twenty characters.'); submit(f, pg)
            rec('E12b', 'Renter reviews the member item after a disputed return', 'PASS' if re.search(r'Thanks for your review', flash(pg)) else 'FAIL', flash(pg)[:200]); created['reviews'].append(mb)
            mp.goto(B + '/member/reviews'); f = mp.locator('form[action*="/member/reviews/"][action$="/respond"]').first
            if f.count(): f.locator('textarea, input[type=text]').first.fill('QA_TEST_ thank you, glad it worked.'); submit(f, mp); rec('E12c', 'Owner responds to a review', 'PASS' if flash(mp) and not re.search(r'error', flash(mp), re.I) else 'FAIL', flash(mp)[:150])
            else: rec('E12c', 'Owner respond-to-review form', 'INFO', 'no respond form on /member/reviews')
        else: rec('E12b', 'Renter review form', 'FAIL', 'no review form; status=%s' % status_of(pg, mb)[0])
    except Exception as e: rec('E07', 'Member chain continued', 'NOT TESTED', traceback.format_exc()[-300:])
    # ---------- re-checks
    try:
        pg.goto(B + '/checkout/261057'); m = main(pg); rec('F04x', 'HUB50 entered at checkout for BK-261057: is the code acknowledged anywhere on the checkout page?', 'FAIL' if 'HUB50' not in m and not re.search(r'promo', m, re.I) else 'INFO', f'mentions promo={bool(re.search(r"promo|HUB50", m, re.I))} text={re.findall(r"[^.]*(?:promo|HUB50)[^.]*", m, re.I)[:2]} amounts={money(m)[:7]}', shot(pg, 'F04x-checkout'))
        a.goto(B + '/admin/cms/promotions'); hd = a.locator('thead').inner_text().replace('\n', ' | '); row = [r.replace('\n', ' | ') for r in a.locator('tbody tr').all_inner_texts() if 'HUB50' in r]; rec('F04y', 'HUB50 promotion definition (admin)', 'INFO', f'headers={hd} row={row[:1]}')
        l = a.locator('a[href*="/admin/cms/promotions/"]').filter(has_text=re.compile('HUB50|hub launch', re.I)).first
        if not l.count():
            for r in a.locator('tbody tr').all():
                if 'HUB50' in r.inner_text(): l = r.locator('a').first; break
        if l.count(): a.goto(B + l.get_attribute('href')); rec('F04z', 'HUB50 rules (min spend / max uses / used)', 'INFO', a.evaluate("[...document.querySelectorAll('main form [name]')].filter(e=>e.type!=='hidden').map(e=>e.name+'='+(e.type==='checkbox'?e.checked:e.value)).join('; ')")[:500])
        pg.goto(B + '/customer/favourites'); n0 = pg.locator('form[action$="/remove"]').count()
        if n0:
            el = pg.evaluate("(() => { const b=document.querySelector('form[action$=\"/remove\"] button'); const r=b.getBoundingClientRect(); const t=document.elementFromPoint(r.x+r.width/2, r.y+r.height/2); return {button: b.outerHTML.slice(0,80), topmost: t.tagName+' '+(t.getAttribute('href')||'')+' class='+t.className.slice(0,60), isButtonOrChild: b===t||b.contains(t)} })()")
            rec('F06x', 'Favourites page: the Remove button is covered by the card link (click opens the item instead)', 'FAIL' if not el['isButtonOrChild'] else 'PASS', el, shot(pg, 'F06x-fav-remove-overlay'))
            pg.locator('form[action$="/remove"]').first.evaluate('f => f.requestSubmit()'); pg.wait_for_load_state(); rec('F06y', 'Remove via form submit works and returns to favourites', 'PASS' if '/customer/favourites' in pg.url and pg.locator('form[action$="/remove"]').count() == n0 - 1 else 'FAIL', f'url={pg.url.replace(B, "")} remaining={pg.locator("form[action$=\'/remove\']").count()} (was {n0}) flash="{flash(pg)}"')
        else: rec('F06x', 'Favourites remove overlay', 'NOT TESTED', 'no favourites')
        for sid, page, who, sel in [('F07a', '/contact', gp, 'form[action="/contact"]'), ('F07d', '/customer/profile', pg, 'form[action="/customer/profile"]')]:
            who.goto(B + page); f = who.locator(sel).first
            if not f.count(): rec(sid, f'scroll-after-error {page}', 'NOT TESTED', 'form not found: ' + sel); continue
            who.evaluate("f => { f.setAttribute('novalidate',''); f.querySelectorAll('[required]').forEach(e=>e.removeAttribute('required')); f.querySelectorAll('input[type=email]').forEach(e=>e.value='bad@'); f.querySelectorAll('input[type=text]').forEach(e=>e.value=''); }", f.element_handle())
            who.evaluate('window.scrollTo(0, document.body.scrollHeight)'); y0 = who.evaluate('scrollY'); f.locator('button[type=submit]').first.click(force=True); who.wait_for_load_state(); who.wait_for_timeout(400)
            y1 = who.evaluate('scrollY'); box = who.evaluate("(() => { const e=[...document.querySelectorAll('.alert, .validation-summary-errors, .invalid-feedback, .text-danger')].find(x=>x.offsetParent!==null && x.textContent.trim()); if(!e) return null; const r=e.getBoundingClientRect(); return {y: Math.round(r.y), h: Math.round(r.height), cls: e.className.slice(0,40), txt: e.textContent.trim().slice(0,80)} })()")
            rec(sid, f'After submitting {page} with errors: message position in viewport (0-800) and scroll', 'PASS' if box and 0 <= box['y'] < 800 else 'FAIL', f'scrollY before={y0} after={y1} first visible message={box} msg="{flash(who)[:150]}"', shot(who, f'{sid}-after-error'))
        pg.goto(B + '/customer/settings'); names = pg.locator('input[type=checkbox]').evaluate_all('l=>l.map(e=>e.name)'); rec('F11', 'Customer notification preference matrix (channel:event toggles)', 'INFO', f'count={len(names)} channels={sorted({n.split(":")[0] for n in names if ":" in n})} events={sorted({n.split(":")[1] for n in names if ":" in n})}')
    except Exception as e: rec('F04x', 're-checks', 'NOT TESTED', traceback.format_exc()[-300:])
    br.close()
json.dump({'results': R, 'created': created}, open(os.path.join(QA, 'raw', 'scenarios4.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
from collections import Counter; print(Counter(r['result'] for r in R)); print('created', created)
