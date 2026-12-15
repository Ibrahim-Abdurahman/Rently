"""Scenario run 7 on LIVE: corrected listing lifecycle (L), support threads (S) and admin flows (M).
Fixes from run 6: listing buttons are name="Submit" value="draft"/"submit"; message-start navigates; each block isolated.
Output: qa/raw/scenarios7.json"""
import datetime as dt, re, json, os, time, traceback
from playwright.sync_api import sync_playwright
B = 'https://rently.x1980.com'
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SS = os.path.join(QA, 'screenshots', 'scenarios'); os.makedirs(SS, exist_ok=True)
R = []; created = {'listings': [], 'messages': [], 'staff': [], 'roles': [], 'inventory': [], 'locations': [], 'refunds': [], 'categories': [], 'promotions': [], 'bookings': []}
PNG = bytes.fromhex('89504e470d0a1a0a0000000d49484452000000010000000108060000001f15c4890000000d4944415478da63f8cfc0000000030001ab1e5f6a0000000049454e44ae426082')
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
def main(pg): return txt(pg, 'main', 2500)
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
        except Exception:
            try: form.page.evaluate("([e,v]) => { e.value = v; e.dispatchEvent(new Event('input',{bubbles:true})); e.dispatchEvent(new Event('change',{bubbles:true})); }", [el.first.element_handle(), str(value)])
            except Exception: pass
def click_submit(form, pg, name=None, value=None, reason=None):
    sel = 'button[type=submit], input[type=submit]'
    if value: sel = f'button[value="{value}"]'
    elif name: sel = f'button[name="{name}"]'
    form.locator(sel).first.click(force=True); confirm(pg, reason)

with sync_playwright() as p:
    br = p.chromium.launch(channel='chrome')
    ca, a = login(br, 'admin@rently.test', '/admin/login'); cm, mp = login(br, 'fatima@rently.test'); c, pg = login(br, 'sara@rently.test')
    guest = br.new_context(viewport={'width': 1366, 'height': 800}); gp = guest.new_page(); gp.set_default_timeout(20000)
    # ===== L: listing lifecycle
    lid = None
    try:
        go(mp, B + '/member/listings/new'); f = mp.locator('form[action="/member/listings/new"]').first
        fill_if(f, 'Name', 'QA_TEST_ Projector'); fill_if(f, 'Brand', 'QA'); fill_if(f, 'Model', 'T1'); pick(f, 'CategoryId'); mp.wait_for_timeout(700); pick(f, 'SubcategoryId'); pick(f, 'Condition')
        fill_if(f, 'Description', 'QA_TEST_ listing created by the audit. Full HD projector with HDMI cable and remote, ideal for movie nights.')
        for k, v in [('DailyPrice', 80), ('WeeklyPrice', 400), ('MonthlyPrice', 1200), ('Deposit', 300), ('ReplacementValue', 1500), ('MinDays', 1), ('MaxDays', 14), ('MinNoticeHours', 2), ('BufferHours', 2), ('GraceMinutes', 30), ('LateFeeHourly', 10), ('LateFeeDailyMax', 80)]: fill_if(f, k, v)
        for k, v in [('PickupFrom', '09:00'), ('PickupTo', '20:00'), ('ReturnFrom', '09:00'), ('ReturnTo', '20:00')]: fill_if(f, k, v)
        pick(f, 'CancellationPolicy'); pick(f, 'MemberLocationId'); fill_if(f, 'PickupInstructions', 'QA_TEST_ call on arrival')
        if f.locator('input[type=file]').count(): f.locator('input[type=file]').first.set_input_files({'name': 'QA_TEST_photo.png', 'mimeType': 'image/png', 'buffer': PNG})
        click_submit(f, mp, value='draft'); m = re.search(r'/member/listings/(\d+)', mp.url); lid = int(m.group(1)) if m else None
        rec('L01', 'Member saves a new listing as draft', 'PASS' if lid and not re.search(r'Check the form', flash(mp)) else 'FAIL', f'url={mp.url.replace(B, "")} flash="{flash(mp)}"', shot(mp, 'L01-draft'))
        if lid: created['listings'].append(lid)
        if lid:
            gp.goto(B + f'/item/{lid}'); rec('L03', 'Draft listing is NOT public', 'PASS' if 'QA_TEST_ Projector' not in body(gp) or 'not found' in gp.title().lower() else 'FAIL', f'title="{gp.title()}"')
            go(mp, B + f'/member/listings/{lid}'); fs = mp.locator(f'form[action="/member/listings/{lid}/submit"]')
            if not fs.count(): go(mp, B + f'/member/listings/{lid}/edit'); fs = mp.locator('form[action="/member/listings/new"], main form[method=post]').first
            if fs.count(): click_submit(fs, mp, value='submit'); rec('L04', 'Member submits the listing for approval', 'PASS' if re.search(r'submitted|review|approval', flash(mp), re.I) else 'FAIL', flash(mp)[:200])
            else: rec('L04', 'Submit for approval', 'FAIL', 'no submit/edit form: ' + str(mp.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))")))
            go(a, B + '/admin/listings?status=Pending'); row = [r for r in a.locator('tbody tr').all() if 'QA_TEST_' in r.inner_text()]
            rec('L05', 'Pending listing in admin approval queue', 'PASS' if row else 'FAIL', row[0].inner_text().replace('\n', ' | ')[:180] if row else main(a)[:200])
            go(a, B + f'/admin/listings/{lid}'); fr = a.locator(f'form[action="/admin/listings/{lid}/reject"]')
            if fr.count():
                click_submit(fr, a, reason='QA_TEST_ please add a clearer photo'); rec('L06', 'Admin rejects with a reason', 'PASS' if re.search(r'reject|declin', flash(a), re.I) else 'FAIL', flash(a)[:200])
                go(mp, B + '/member/notifications'); rec('L06b', 'Member sees the rejection', 'PASS' if re.search(r'reject|changes|declin', body(mp), re.I) and 'QA_TEST' in body(mp) else 'FAIL', re.findall(r'[^\n]*QA_TEST_ Projector[^\n]*', body(mp))[:2])
                go(mp, B + f'/member/listings/{lid}'); fs = mp.locator(f'form[action="/member/listings/{lid}/submit"]')
                if not fs.count(): go(mp, B + f'/member/listings/{lid}/edit'); fs = mp.locator('main form[method=post]').first
                if fs.count(): click_submit(fs, mp, value='submit')
            go(a, B + f'/admin/listings/{lid}'); fa = a.locator(f'form[action="/admin/listings/{lid}/approve"]')
            if fa.count(): click_submit(fa, a); rec('L07', 'Admin approves the (resubmitted) listing', 'PASS' if re.search(r'approved|live|publish', flash(a), re.I) else 'FAIL', flash(a)[:200], shot(a, 'L07-approve'))
            else: rec('L07', 'Admin approve form', 'FAIL', f'no approve form; status={txt(a, "main .status", 40)} flash="{flash(a)}"')
            gp.goto(B + f'/item/{lid}'); rec('L08', 'Approved listing is public and bookable', 'PASS' if 'QA_TEST_ Projector' in body(gp) and gp.locator('form[action="/checkout/reserve"]').count() else 'FAIL', f'title="{gp.title()}" reserve={gp.locator("form[action=\'/checkout/reserve\']").count()}', shot(gp, 'L08-public'))
            gp.goto(B + '/browse?q=QA_TEST_'); rec('L09', 'Listing appears in browse search', 'PASS' if 'QA_TEST_ Projector' in body(gp) else 'FAIL', f'cards={gp.locator(".item-card").count()}')
            go(mp, B + f'/member/listings/{lid}'); fp = mp.locator(f'form[action="/member/listings/{lid}/pause"]')
            if fp.count():
                click_submit(fp, mp); gp.goto(B + f'/item/{lid}'); pub = gp.locator('form[action="/checkout/reserve"] input[name=StartDate]').count()
                rec('L11', 'Pause -> not bookable publicly', 'PASS' if re.search(r'paused', flash(mp), re.I) and (not pub or re.search(r'paused|unavailable|not available', body(gp), re.I)) else 'FAIL', f'flash="{flash(mp)}" public reserve inputs={pub}')
                go(mp, B + f'/member/listings/{lid}'); acts = mp.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))"); fu = [x for x in acts if re.search(r'/(unpause|resume|activate|publish)$', x or '')]
                if fu: click_submit(mp.locator(f'form[action="{fu[0]}"]'), mp); rec('L12', 'Unpause listing', 'PASS' if re.search(r'active|live|resumed|unpaused|visible', flash(mp), re.I) else 'FAIL', flash(mp)[:150])
                else: rec('L12', 'Unpause listing', 'FAIL', f'no unpause form; actions={acts}')
            else: rec('L11', 'Pause form', 'FAIL', 'no pause form')
            go(mp, B + f'/member/listings/{lid}'); acts = mp.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))"); fb = [x for x in acts if re.search(r'/block', x or '')]
            if fb:
                frm = mp.locator(f'form[action="{fb[0]}"]'); names = frm.evaluate("f=>[...f.querySelectorAll('[name]')].map(e=>e.name+':'+(e.type||e.tagName))")
                for n in ['from', 'From', 'start', 'startDate', 'StartDate', 'to', 'To', 'end', 'endDate', 'EndDate']:
                    if frm.locator(f'[name="{n}"]').count(): frm.locator(f'[name="{n}"]').fill(day(5) if re.search('from|start', n, re.I) else day(6))
                fill_if(frm, 'reason', 'QA_TEST_ maintenance'); fill_if(frm, 'note', 'QA_TEST_ maintenance'); pick(frm, 'reason'); click_submit(frm, mp)
                rec('L13', 'Availability block added', 'PASS' if re.search(r'block|saved|added', flash(mp), re.I) and not re.search(r'Check the form|Enter', flash(mp)) else 'FAIL', f'flash="{flash(mp)}" fields={names}', shot(mp, 'L13-block'))
            else: rec('L13', 'Availability block form', 'INFO', f'no block form on listing page; actions={acts}')
            go(mp, B + f'/member/listings/{lid}/edit'); fe = mp.locator('main form[method=post]').first; fill_if(fe, 'DailyPrice', 90); click_submit(fe, mp, value='submit'); gp.goto(B + f'/item/{lid}')
            rec('L14', 'Edit price -> public shows new price', 'PASS' if 'AED 90' in body(gp) else 'FAIL', f'flash="{flash(mp)}" public AED 90={"AED 90" in body(gp)}')
            go(mp, B + f'/member/listings/{lid}'); acts = mp.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))"); fa2 = [x for x in acts if re.search(r'/archive$', x or '')]
            if fa2:
                click_submit(mp.locator(f'form[action="{fa2[0]}"]'), mp, reason='QA_TEST_ archive'); gp.goto(B + f'/item/{lid}')
                rec('L16', 'Archive -> removed from public', 'PASS' if re.search(r'archived', flash(mp), re.I) and ('QA_TEST_ Projector' not in body(gp) or re.search(r'not found|no longer', body(gp), re.I)) else 'FAIL', f'flash="{flash(mp)}" public title={gp.title()}')
            else: rec('L16', 'Archive form', 'INFO', f'no archive form; actions={acts}')
    except Exception as e: rec('L00', 'Listing flow', 'NOT TESTED', traceback.format_exc()[-300:])
    # ===== S: support threads
    try:
        go(pg, B + '/item/1007'); fm = pg.locator('form[action="/customer/messages/start"]').first
        if fm.count():
            fm.evaluate('f=>f.requestSubmit()'); pg.wait_for_load_state(); pg.wait_for_timeout(400)
            fs = pg.locator('form[action$="/send"]').first
            if fs.count():
                fill_if(fs, 'body', 'QA_TEST_ hello, is the system available with 2 mics? My phone is 050 123 4567 and email test@x.com'); click_submit(fs, pg)
                rec('S04', 'Customer sends a message from the item thread (contact masking)', 'PASS' if 'QA_TEST_ hello' in body(pg) else 'FAIL', f'url={pg.url.replace(B, "")} phone masked={"050 123 4567" not in body(pg)} email masked={"test@x.com" not in body(pg)}', shot(pg, 'S04-message'))
                tid = re.search(r'/customer/messages/(\d+)', pg.url); created['messages'].append(tid.group(1) if tid else pg.url)
            go(mp, B + '/member/messages'); rec('S05', 'Owner sees the thread with the message', 'PASS' if 'QA_TEST_ hello' in body(mp) else 'FAIL', re.findall(r'[^\n]*QA_TEST_ hello[^\n]*', body(mp))[:1] or main(mp)[:150])
            l = mp.locator('a[href^="/member/messages/"]').first
            if l.count():
                go(mp, B + l.get_attribute('href')); fs = mp.locator('form[action$="/send"]').first
                if fs.count(): fill_if(fs, 'body', 'QA_TEST_ reply from owner: yes, two mics included.'); click_submit(fs, mp); rec('S06', 'Owner replies in the thread', 'PASS' if 'QA_TEST_ reply from owner' in body(mp) else 'FAIL', flash(mp)[:150])
                go(pg, B + '/customer/notifications'); rec('S07', 'Customer notified of the reply', 'PASS' if re.search(r'message|reply', body(pg), re.I) and 'Fatima' in body(pg) else 'INFO', re.findall(r'[^\n]*(?:essage|Fatima)[^\n]*', body(pg))[:2])
        else: rec('S04', 'Message owner button', 'FAIL', 'no messages/start form on item page')
        go(a, B + '/admin/cases'); l = a.locator('a[href^="/admin/cases/"]').filter(has_text='CS-45007').first
        if l.count():
            go(a, B + l.get_attribute('href')); fr = a.locator('form[action$="/reply"]')
            if fr.count(): fill_if(fr, 'body', 'QA_TEST_ support reply: we have contacted the owner.'); click_submit(fr, a); rec('S10', 'Staff replies to a support case', 'PASS' if 'QA_TEST_ support reply' in body(a) else 'FAIL', flash(a)[:150])
            go(pg, B + '/customer/issues'); rec('S11', 'Customer sees the staff reply', 'PASS' if 'QA_TEST_ support reply' in body(pg) else 'FAIL', re.findall(r'[^\n]*support reply[^\n]*', body(pg))[:1])
            go(a, B + l.get_attribute('href')); fres = a.locator('form[action$="/resolve"]')
            if fres.count(): fill_if(fres, 'resolution', 'QA_TEST_ resolved by audit'); click_submit(fres, a); rec('S12', 'Staff resolves the case', 'PASS' if re.search(r'resolved', flash(a) + body(a), re.I) else 'FAIL', flash(a)[:150])
        else: rec('S10', 'Case CS-45007 in admin', 'NOT TESTED', 'not found in /admin/cases')
    except Exception as e: rec('S00', 'Support flow', 'NOT TESTED', traceback.format_exc()[-300:])
    # ===== M: admin flows
    try:
        for em_, label, finance in [('support@rently.test', 'Support Agent', True), ('content@rently.test', 'Content Editor', True), ('finance@rently.test', 'Finance Manager', False)]:
            try:
                cs, sp = login(br, em_, '/admin/login')
                if '/admin' in sp.url and 'login' not in sp.url:
                    sp.goto(B + '/admin/settings/payment-gateway'); r1 = sp.url.replace(B, ''); t1 = txt(sp, 'h1, .error, main', 80)
                    sp.goto(B + '/admin/payouts'); r2 = sp.url.replace(B, '')
                    sp.goto(B + '/admin/staff'); r3 = sp.url.replace(B, '')
                    blocked = all(re.search(r'403|denied|login|forbidden', x, re.I) for x in (r1, r2, r3)) or '403' in t1 or 'permission' in t1.lower()
                    rec('M05-' + label.split()[0], f'{label}: direct URL to payment settings / payouts / staff', 'PASS' if (blocked != finance) else ('FAIL' if finance else 'PASS'), f'finance_role={not finance}: payment-gateway->{r1}; payouts->{r2}; staff->{r3}; h1="{t1[:60]}"', shot(sp, f'M05-{label.split()[0]}'))
                else: rec('M05-' + label.split()[0], f'{label} login', 'NOT TESTED', f'login failed: {sp.url.replace(B, "")} {flash(sp)}')
                cs.close()
            except Exception as e: rec('M05-' + label.split()[0], f'{label} check', 'NOT TESTED', str(e)[:120])
        go(a, B + '/admin/inventory/new'); f = a.locator('form[action="/admin/inventory/save"]')
        fill_if(f, 'Name', 'QA_TEST_ Hub Drill'); fill_if(f, 'AssetTag', 'QA-TEST-001'); pick(f, 'CategoryId'); a.wait_for_timeout(600); pick(f, 'SubcategoryId'); pick(f, 'Condition'); fill_if(f, 'Description', 'QA_TEST_ inventory item; keep as draft.')
        for k, v in [('DailyPrice', 40), ('WeeklyPrice', 200), ('MonthlyPrice', 600), ('Deposit', 200), ('GraceMinutes', 30), ('LateFeeHourly', 5), ('LateFeeDailyMax', 40), ('ReplacementValue', 800), ('MinDays', 1), ('MaxDays', 30), ('Discount3Days', 0), ('Discount7Days', 0)]: fill_if(f, k, v)
        fill_if(f, 'PickupInstructions', '<p>QA_TEST_ pickup</p>'); fill_if(f, 'RentalTerms', 'QA_TEST_ terms'); fill_if(f, 'ReturnInstructions', 'QA_TEST_ return'); fill_if(f, 'DamageTerms', 'QA_TEST_ damage'); pick(f, 'CancellationPolicy'); pick(f, 'Status', 'Draft'); pick(f, 'LocationId')
        if f.locator('input[type=file]').count(): f.locator('input[type=file]').first.set_input_files({'name': 'QA_TEST_item.png', 'mimeType': 'image/png', 'buffer': PNG})
        click_submit(f, a); iid = re.search(r'/admin/inventory/(\d+)', a.url)
        rec('M06', 'Admin creates a Rently inventory item (Draft)', 'PASS' if re.search(r'saved|created', flash(a), re.I) and not re.search(r'Check the form', flash(a)) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"', shot(a, 'M06-inventory'))
        if iid: created['inventory'].append(iid.group(1)); gp.goto(B + f'/item/{iid.group(1)}'); rec('M06b', 'Draft inventory not public', 'PASS' if 'QA_TEST_ Hub Drill' not in body(gp) else 'FAIL', gp.title())
        go(a, B + '/admin/locations/new'); f = a.locator('form[action="/admin/locations/save"]')
        fill_if(f, 'Code', 'QATEST'); fill_if(f, 'Name', 'QA_TEST_ Hub'); fill_if(f, 'Address', 'QA street 1'); pick(f, 'Emirate'); fill_if(f, 'Latitude', '25.2'); fill_if(f, 'Longitude', '55.3'); fill_if(f, 'Phone', '+97140000000'); fill_if(f, 'Email', 'qa_test_hub@rently.test'); pick(f, 'Status', 'Inactive'); pick(f, 'ManagerStaffId'); click_submit(f, a)
        rec('M07', 'Admin creates a hub location (Inactive)', 'PASS' if re.search(r'saved|created', flash(a), re.I) and not re.search(r'Check the form', flash(a)) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"'); created['locations'].append('QATEST')
        go(a, B + '/admin/categories'); f = a.locator('form[action="/admin/categories/save"]').first
        if f.count():
            names = f.evaluate("f=>[...f.querySelectorAll('[name]')].map(e=>e.name)"); fill_if(f, 'Name', 'QA_TEST_ Category'); fill_if(f, 'name', 'QA_TEST_ Category'); fill_if(f, 'Slug', 'qa-test-category'); fill_if(f, 'slug', 'qa-test-category'); pick(f, 'Icon'); click_submit(f, a)
            rec('M08', 'Admin adds a category', 'PASS' if 'QA_TEST_ Category' in body(a) else 'FAIL', f'flash="{flash(a)}" fields={names}'); created['categories'].append('qa-test-category')
        else: rec('M08', 'Category add form', 'INFO', 'no inline save form on /admin/categories')
        go(a, B + '/admin/refunds/new?bookingId=261054'); f = a.locator('form[action="/admin/refunds/new"]')
        if f.count():
            fill_if(f, 'amount', '99999'); fill_if(f, 'reason', 'QA_TEST_ over-refund must be refused'); click_submit(f, a); rec('M09a', 'Manual refund above amount paid refused', 'PASS' if re.search(r'exceed|maximum|at most|cannot|more than|only refund', flash(a), re.I) else 'FAIL', flash(a)[:200])
            go(a, B + '/admin/refunds/new?bookingId=261054'); f = a.locator('form[action="/admin/refunds/new"]'); fill_if(f, 'amount', '10'); fill_if(f, 'reason', 'QA_TEST_ goodwill partial refund'); click_submit(f, a)
            rec('M09b', 'Manual partial refund AED 10 recorded (sandbox)', 'PASS' if re.search(r'refund', flash(a), re.I) and not re.search(r'Check|cannot|exceed', flash(a), re.I) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"', shot(a, 'M09b-refund')); created['refunds'].append('BK-261054 AED 10')
            go(pg, B + '/customer/refunds'); rec('M09c', 'Customer sees the manual refund row', 'PASS' if 'BK-261054' in body(pg) else 'FAIL', re.findall(r'[^\n]*BK-261054[^\n]*', body(pg))[:1])
        else: rec('M09a', 'Manual refund form', 'FAIL', 'no form at /admin/refunds/new?bookingId=261054: ' + main(a)[:150])
        go(a, B + '/admin/cms/promotions/new'); f = a.locator('main form[method=post]').first
        if f.count():
            names = f.evaluate("f=>[...f.querySelectorAll('[name]')].map(e=>e.name)")
            fill_if(f, 'Name', 'QA_TEST_ promo'); fill_if(f, 'Code', 'QATEST10'); pick(f, 'DiscountType', 'Percent'); fill_if(f, 'DiscountValue', '10'); fill_if(f, 'Value', '10'); fill_if(f, 'MinAmount', '0')
            for n in names:
                if re.search(r'from|start', n, re.I) and f.locator(f'[name="{n}"]').count(): f.locator(f'[name="{n}"]').fill(day(-10))
                if re.search(r'to|end|until|expire', n, re.I) and f.locator(f'[name="{n}"]').count(): f.locator(f'[name="{n}"]').fill(day(-1))
            pick(f, 'Status', 'Active'); pick(f, 'AppliesTo'); click_submit(f, a)
            rec('M10', 'Admin creates an expired promo QATEST10', 'PASS' if re.search(r'saved|created', flash(a), re.I) else 'FAIL', f'flash="{flash(a)}" fields={names}'); created['promotions'].append('QATEST10')
            go(pg, B + '/item/1041'); pg.fill('#bs', day(90)); pg.locator('#bs').dispatch_event('change'); pg.fill('#be', day(92)); pg.locator('#be').dispatch_event('change'); pg.wait_for_timeout(700); ff = pg.locator('form[action="/checkout/reserve"]'); ff.locator('[name=PromoCode]').fill('QATEST10'); ff.locator('input[name=AcceptTerms]').check(); ff.locator('button[type=submit]').first.click(); pg.wait_for_load_state()
            if '/checkout/' in pg.url: created['bookings'].append(pg.url.split('/')[-1])
            rec('M10b', 'Expired promo refused at checkout', 'PASS' if '/checkout/' not in pg.url and re.search(r'promo|expired|valid', flash(pg), re.I) else 'FAIL', f'url={pg.url.replace(B, "")} flash="{flash(pg)}"')
        else: rec('M10', 'Promotion form', 'NOT TESTED', 'no form at /admin/cms/promotions/new')
        r = ca.request.get(B + '/admin/bookings?export=csv'); rec('M12', 'Bookings CSV export downloads', 'PASS' if r.status == 200 and ('csv' in r.headers.get('content-type', '') or 'attachment' in r.headers.get('content-disposition', '')) else 'FAIL', f'status={r.status} type={r.headers.get("content-type", "")[:40]} bytes={len(r.body())} has BK-261055={b"BK-261055" in r.body()}')
        r = ca.request.get(B + '/admin/audit?export=csv'); rec('M12b', 'Audit log CSV export downloads', 'PASS' if r.status == 200 and ('csv' in r.headers.get('content-type', '') or 'attachment' in r.headers.get('content-disposition', '')) else 'FAIL', f'status={r.status} type={r.headers.get("content-type", "")[:40]} bytes={len(r.body())}')
    except Exception as e: rec('M00', 'Admin flows', 'NOT TESTED', traceback.format_exc()[-300:])
    br.close()
json.dump({'results': R, 'created': created}, open(os.path.join(QA, 'raw', 'scenarios7.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
from collections import Counter; print(Counter(r['result'] for r in R)); print('created', created)
