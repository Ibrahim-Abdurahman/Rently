"""Scenario run 6 on LIVE: listing, account, support and admin flows (all data prefixed QA_TEST_).
L: member creates a listing (draft -> submit -> admin approve -> public -> pause -> unpause -> availability block -> edit price -> archive)
A: register QA_TEST_ customer, login, wrong password, forgot password, change password (and back), profile edit (and back), logout, session list
S: guest contact form -> admin contact case -> resolve; customer->owner message thread -> owner reply -> admin moderation view
M: admin staff with custom role -> login as staff -> forbidden module -> disable; admin inventory draft item; admin hub (inactive); admin manual refund (sandbox); category add/remove; promo create/deactivate; audit log entries
Output: qa/raw/scenarios6.json"""
import datetime as dt, re, json, os, time, traceback
from playwright.sync_api import sync_playwright
B = 'https://rently.x1980.com'
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SS = os.path.join(QA, 'screenshots', 'scenarios'); os.makedirs(SS, exist_ok=True)
R = []; created = {'listings': [], 'users': [], 'contact_cases': [], 'messages': [], 'staff': [], 'roles': [], 'inventory': [], 'locations': [], 'refunds': [], 'categories': [], 'promotions': []}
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
    c = br.new_context(viewport={'width': 1366, 'height': 800}, accept_downloads=True); pg = c.new_page(); pg.set_default_timeout(25000)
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
def submit(form, pg, reason=None, name=None):
    btn = form.locator(f'button[name="{name}"]' if name else 'button[type=submit], input[type=submit]').first; btn.click(force=True); confirm(pg, reason)

with sync_playwright() as p:
    br = p.chromium.launch(channel='chrome')
    ca, a = login(br, 'admin@rently.test', '/admin/login'); c, pg = login(br, 'sara@rently.test'); cm, mp = login(br, 'fatima@rently.test')
    guest = br.new_context(viewport={'width': 1366, 'height': 800}); gp = guest.new_page(); gp.set_default_timeout(25000)
    # ================= L: listing flow (member)
    lid = None
    try:
        go(mp, B + '/member/listings/new'); f = mp.locator('form[action="/member/listings/new"], main form[method=post]').first
        fill_if(f, 'Name', 'QA_TEST_ Projector'); fill_if(f, 'Brand', 'QA'); fill_if(f, 'Model', 'T1'); cat = pick(f, 'CategoryId'); mp.wait_for_timeout(600); pick(f, 'SubcategoryId'); pick(f, 'Condition')
        fill_if(f, 'Description', 'QA_TEST_ listing created by the audit. Full HD projector with HDMI cable and remote, ideal for movie nights.')
        for k, v in [('DailyPrice', 80), ('WeeklyPrice', 400), ('MonthlyPrice', 1200), ('Deposit', 300), ('ReplacementValue', 1500), ('MinDays', 1), ('MaxDays', 14), ('MinNoticeHours', 2), ('BufferHours', 2), ('GraceMinutes', 30), ('LateFeeHourly', 10), ('LateFeeDailyMax', 80)]: fill_if(f, k, v)
        for k, v in [('PickupFrom', '09:00'), ('PickupTo', '20:00'), ('ReturnFrom', '09:00'), ('ReturnTo', '20:00')]: fill_if(f, k, v)
        pick(f, 'CancellationPolicy'); pick(f, 'MemberLocationId'); fill_if(f, 'PickupInstructions', 'QA_TEST_ call on arrival')
        if f.locator('input[type=file]').count(): f.locator('input[type=file]').first.set_input_files({'name': 'QA_TEST_photo.png', 'mimeType': 'image/png', 'buffer': PNG})
        submit(f, mp, name='draft'); m = re.search(r'/member/listings/(\d+)', mp.url); lid = int(m.group(1)) if m else None
        rec('L01', 'Member saves a new listing as draft', 'PASS' if lid and not re.search(r'Check the form', flash(mp)) else 'FAIL', f'url={mp.url.replace(B, "")} flash="{flash(mp)}"', shot(mp, 'L01-draft'))
        if lid: created['listings'].append(lid)
        if not lid:
            go(mp, B + '/member/listings'); l = mp.locator('a[href^="/member/listings/"]').filter(has_text='QA_TEST_').first
            if l.count(): lid = int(re.search(r'(\d+)', l.get_attribute('href')).group(1)); created['listings'].append(lid)
        if lid:
            go(mp, B + f'/member/listings/{lid}'); st = txt(mp, 'main .status', 40); forms = mp.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))")
            rec('L02', 'Draft listing page: status and available actions', 'INFO', f'status={st} forms={forms}')
            gp.goto(B + f'/item/{lid}'); rec('L03', 'Draft listing is NOT visible to the public', 'PASS' if gp.locator('body').inner_text().find('QA_TEST_ Projector') < 0 or 'not found' in gp.title().lower() else 'FAIL', f'status title="{gp.title()}"')
            fs = mp.locator(f'form[action="/member/listings/{lid}/submit"]')
            if not fs.count(): go(mp, B + f'/member/listings/{lid}/edit'); fs = mp.locator('main form[method=post]').first; fill_if(fs, 'Name', 'QA_TEST_ Projector')
            if fs.count():
                if fs.locator('button[name=submit]').count(): submit(fs, mp, name='submit')
                else: submit(fs, mp)
                rec('L04', 'Member submits the listing for approval', 'PASS' if re.search(r'submitted|review|approval', flash(mp), re.I) else 'FAIL', flash(mp)[:200], shot(mp, 'L04-submit'))
            else: rec('L04', 'Submit for approval', 'FAIL', 'no submit/edit form: ' + main(mp)[:200])
            go(a, B + '/admin/listings?status=Pending'); row = [r for r in a.locator('tbody tr').all() if 'QA_TEST_' in r.inner_text()]
            rec('L05', 'Pending listing visible in admin approval queue', 'PASS' if row else 'FAIL', row[0].inner_text().replace('\n', ' | ')[:200] if row else main(a)[:200])
            go(a, B + f'/admin/listings/{lid}'); fr = a.locator(f'form[action="/admin/listings/{lid}/reject"]'); fa = a.locator(f'form[action="/admin/listings/{lid}/approve"]')
            if fr.count(): submit(fr, a, 'QA_TEST_ please add a clearer photo'); rec('L06', 'Admin rejects with a reason -> member notified', 'PASS' if re.search(r'reject', flash(a), re.I) else 'FAIL', flash(a)[:200])
            go(mp, B + '/member/notifications'); rec('L06b', 'Member sees the rejection reason', 'PASS' if 'QA_TEST_ please add' in body(mp) or re.search(r'reject|changes', body(mp), re.I) else 'FAIL', re.findall(r'[^\n]*(?:QA_TEST_ Projector|reject)[^\n]*', body(mp))[:2])
            go(mp, B + f'/member/listings/{lid}'); fs = mp.locator(f'form[action="/member/listings/{lid}/submit"]')
            if not fs.count(): go(mp, B + f'/member/listings/{lid}/edit'); fs = mp.locator('main form[method=post]').first
            if fs.count():
                if fs.locator('button[name=submit]').count(): submit(fs, mp, name='submit')
                else: submit(fs, mp)
            go(a, B + f'/admin/listings/{lid}'); fa = a.locator(f'form[action="/admin/listings/{lid}/approve"]')
            if fa.count(): submit(fa, a); rec('L07', 'Admin approves the resubmitted listing', 'PASS' if re.search(r'approved|live|published', flash(a), re.I) else 'FAIL', flash(a)[:200], shot(a, 'L07-approve'))
            else: rec('L07', 'Admin approve form', 'FAIL', f'no approve form; admin page status={txt(a, "main .status", 40)} flash="{flash(a)}"')
            gp.goto(B + f'/item/{lid}'); rec('L08', 'Approved listing is public and bookable', 'PASS' if 'QA_TEST_ Projector' in body(gp) and gp.locator('form[action="/checkout/reserve"]').count() else 'FAIL', f'title="{gp.title()}" reserve form={gp.locator("form[action=\'/checkout/reserve\']").count()}', shot(gp, 'L08-public'))
            gp.goto(B + '/browse?q=QA_TEST_'); rec('L09', 'Listing appears in browse search', 'PASS' if 'QA_TEST_ Projector' in body(gp) else 'FAIL', f'cards={gp.locator(".item-card").count()}')
            go(mp, B + '/member/notifications'); rec('L10', 'Member notified of approval', 'PASS' if re.search(r'approved|live', body(mp), re.I) and 'QA_TEST_' in body(mp) else 'FAIL', re.findall(r'[^\n]*QA_TEST_[^\n]*', body(mp))[:2])
            go(mp, B + f'/member/listings/{lid}'); fp = mp.locator(f'form[action="/member/listings/{lid}/pause"]')
            if fp.count():
                submit(fp, mp); gp.goto(B + f'/item/{lid}'); paused_public = gp.locator('form[action="/checkout/reserve"] input[name=StartDate]').count()
                rec('L11', 'Pause listing -> not bookable publicly', 'PASS' if re.search(r'paused', flash(mp), re.I) and (not paused_public or re.search(r'paused|unavailable|not available', body(gp), re.I)) else 'FAIL', f'flash="{flash(mp)}" public reserve inputs={paused_public} public text={re.findall(r"[^.]*(?:paused|unavailable)[^.]*", body(gp), re.I)[:1]}')
                go(mp, B + f'/member/listings/{lid}'); fu = mp.locator(f'form[action="/member/listings/{lid}/unpause"], form[action="/member/listings/{lid}/resume"], form[action="/member/listings/{lid}/activate"]').first
                if fu.count(): submit(fu, mp); rec('L12', 'Unpause listing', 'PASS' if re.search(r'active|live|resumed|unpaused', flash(mp), re.I) else 'FAIL', flash(mp)[:150])
                else: rec('L12', 'Unpause listing', 'FAIL', 'no unpause form: ' + str(mp.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))")))
            else: rec('L11', 'Pause listing form', 'FAIL', 'no pause form')
            go(mp, B + f'/member/listings/{lid}'); fb = mp.locator(f'form[action="/member/listings/{lid}/blocks"]')
            if fb.count():
                fill_if(fb, 'from', day(5)); fill_if(fb, 'From', day(5)); fill_if(fb, 'start', day(5)); fill_if(fb, 'to', day(6)); fill_if(fb, 'To', day(6)); fill_if(fb, 'end', day(6)); fill_if(fb, 'reason', 'QA_TEST_ maintenance'); fill_if(fb, 'note', 'QA_TEST_ maintenance'); pick(fb, 'reason'); submit(fb, mp)
                rec('L13', 'Availability block added (dates unavailable)', 'PASS' if re.search(r'block', flash(mp), re.I) and not re.search(r'Check the form|Enter', flash(mp)) else 'FAIL', f'flash="{flash(mp)}" fields={fb.evaluate("f=>[...f.querySelectorAll(\'[name]\')].map(e=>e.name)") if fb.count() else []}')
                gp.goto(B + f'/item/{lid}'); gp.fill('#bs', day(5)); gp.locator('#bs').dispatch_event('change'); gp.fill('#be', day(6)); gp.locator('#be').dispatch_event('change'); gp.wait_for_timeout(900)
                rec('L13b', 'Blocked dates refused on the public item page', 'PASS' if re.search(r'not available|unavailable|blocked|no longer', body(gp), re.I) else 'INFO', re.findall(r'[^.]*(?:available|blocked)[^.]*', txt(gp, '.book-box, aside, form[action="/checkout/reserve"]', 600), re.I)[:2])
            else: rec('L13', 'Availability block form', 'FAIL', 'no blocks form on listing page')
            go(mp, B + f'/member/listings/{lid}/edit'); fe = mp.locator('main form[method=post]').first; fill_if(fe, 'DailyPrice', 90); submit(fe, mp); gp.goto(B + f'/item/{lid}')
            rec('L14', 'Edit price -> public page shows the new price', 'PASS' if 'AED 90' in body(gp) else 'FAIL', f'flash="{flash(mp)}" public has AED 90={"AED 90" in body(gp)}')
            go(a, B + f'/admin/listings/{lid}'); ff = a.locator(f'form[action="/admin/listings/{lid}/feature"]')
            if ff.count(): submit(ff, a); gp.goto(B + '/'); rec('L15', 'Admin features the listing -> shown on homepage', 'PASS' if 'QA_TEST_ Projector' in body(gp) else 'INFO', f'flash="{flash(a)}" on homepage={"QA_TEST_ Projector" in body(gp)}'); submit(a.locator(f'form[action="/admin/listings/{lid}/feature"]'), a)
            go(mp, B + f'/member/listings/{lid}'); fa2 = mp.locator(f'form[action="/member/listings/{lid}/archive"]')
            if fa2.count(): submit(fa2, mp); gp.goto(B + f'/item/{lid}'); rec('L16', 'Archive listing -> removed from public', 'PASS' if re.search(r'archived', flash(mp), re.I) and ('QA_TEST_ Projector' not in body(gp) or re.search(r'not found|no longer', body(gp), re.I)) else 'FAIL', f'flash="{flash(mp)}" public status={gp.title()}')
            else: rec('L16', 'Archive listing form', 'FAIL', 'no archive form')
    except Exception as e: rec('L00', 'Listing flow', 'NOT TESTED', traceback.format_exc()[-300:])
    # ================= A: account flow
    try:
        em = f'qa_test_{int(time.time())}@rently.test'; ctx = br.new_context(viewport={'width': 1366, 'height': 800}); np_ = ctx.new_page(); np_.set_default_timeout(25000)
        np_.goto(B + '/account/register'); f = np_.locator('form[action="/account/register"], main form[method=post]').first
        fill_if(f, 'FullName', 'QA_TEST_ User'); fill_if(f, 'Email', em); fill_if(f, 'Mobile', '+971501234567'); fill_if(f, 'Country', 'United Arab Emirates'); pick(f, 'Emirate'); fill_if(f, 'Password', 'Qa_Test#2026'); fill_if(f, 'ConfirmPassword', 'Qa_Test#2026')
        for cb in f.locator('input[type=checkbox]').all(): cb.check(force=True)
        submit(f, np_); rec('A01', 'Register a new customer (QA_TEST_)', 'PASS' if re.search(r'/customer|/account/verify|welcome', np_.url) or re.search(r'created|welcome|verify', flash(np_) + main(np_), re.I) else 'FAIL', f'url={np_.url.replace(B, "")} flash="{flash(np_)}"', shot(np_, 'A01-register')); created['users'].append(em)
        rec('A01b', 'Email verification step after registration', 'INFO', f'url={np_.url.replace(B, "")} text={re.findall(r"[^.]*(?:verif|confirm your email)[^.]*", main(np_), re.I)[:2]}')
        go(a, B + '/admin/notifications/logs'); rec('A01c', 'Welcome / verification email queued in delivery log', 'PASS' if em in body(a) or re.search(r'account\.(created|welcome|verify)', body(a)) else 'FAIL', re.findall(r'[^\n]*(?:account\.|welcome|verif)[^\n]*', body(a), re.I)[:2])
        np_.goto(B + '/account/register'); f = np_.locator('form[action="/account/register"], main form[method=post]').first
        fill_if(f, 'FullName', 'QA_TEST_ Dup'); fill_if(f, 'Email', 'sara@rently.test'); fill_if(f, 'Mobile', '+971501234568'); fill_if(f, 'Country', 'UAE'); pick(f, 'Emirate'); fill_if(f, 'Password', 'Qa_Test#2026'); fill_if(f, 'ConfirmPassword', 'Qa_Test#2026')
        for cb in f.locator('input[type=checkbox]').all(): cb.check(force=True)
        submit(f, np_); rec('A02', 'Duplicate email registration is refused with a message', 'PASS' if '/account/register' in np_.url and flash(np_) else 'FAIL', f'url={np_.url.replace(B, "")} flash="{flash(np_)}"')
        np_.goto(B + '/account/register'); f = np_.locator('form[action="/account/register"], main form[method=post]').first
        fill_if(f, 'FullName', 'QA_TEST_ Weak'); fill_if(f, 'Email', 'qa_test_weak@rently.test'); fill_if(f, 'Mobile', '+971501234569'); pick(f, 'Emirate'); fill_if(f, 'Password', '123'); fill_if(f, 'ConfirmPassword', '124')
        for cb in f.locator('input[type=checkbox]').all(): cb.check(force=True)
        f.page.evaluate("f => { f.setAttribute('novalidate',''); f.querySelectorAll('[required],[minlength],[pattern]').forEach(e=>{e.removeAttribute('required');e.removeAttribute('minlength');e.removeAttribute('pattern')}) }", f.element_handle()); submit(f, np_)
        rec('A03', 'Weak password / mismatch refused server-side', 'PASS' if '/account/register' in np_.url and re.search(r'password', flash(np_), re.I) else 'FAIL', flash(np_)[:200])
        ctx.close(); ctx = br.new_context(viewport={'width': 1366, 'height': 800}); np_ = ctx.new_page(); np_.set_default_timeout(25000)
        np_.goto(B + '/account/login'); np_.fill('#em', em); np_.fill('#pw', 'wrong-pass'); np_.locator('form[action="/account/login"] button[type=submit]').first.click(); np_.wait_for_load_state()
        rec('A04', 'Login with wrong password shows a generic error', 'PASS' if '/account/login' in np_.url and flash(np_) else 'FAIL', flash(np_)[:200])
        np_.goto(B + '/account/login'); np_.fill('#em', em); np_.fill('#pw', 'Qa_Test#2026'); np_.locator('form[action="/account/login"] button[type=submit]').first.click(); np_.wait_for_load_state()
        rec('A05', 'Login with the new account', 'PASS' if '/customer' in np_.url else 'FAIL', f'url={np_.url.replace(B, "")} flash="{flash(np_)}"')
        np_.goto(B + '/customer/security'); f = np_.locator('form[action="/customer/security/password"]')
        fill_if(f, 'currentPassword', 'Qa_Test#2026'); fill_if(f, 'newPassword', 'Qa_Test#2027'); fill_if(f, 'confirmPassword', 'Qa_Test#2027'); submit(f, np_)
        rec('A06', 'Change password', 'PASS' if re.search(r'password', flash(np_), re.I) and not re.search(r'wrong|incorrect|Check', flash(np_), re.I) else 'FAIL', flash(np_)[:200])
        np_.goto(B + '/customer/security'); f = np_.locator('form[action="/customer/security/password"]'); fill_if(f, 'currentPassword', 'nope'); fill_if(f, 'newPassword', 'Qa_Test#2028'); fill_if(f, 'confirmPassword', 'Qa_Test#2028'); submit(f, np_)
        rec('A06b', 'Change password with wrong current password is refused', 'PASS' if re.search(r'current|incorrect|wrong|match', flash(np_), re.I) else 'FAIL', flash(np_)[:200])
        np_.goto(B + '/customer/security'); sess = np_.locator('form[action*="/sessions/"][action$="/revoke"]').count(); rec('A07', 'Active sessions listed with sign-out buttons', 'PASS' if sess else 'FAIL', f'session rows={sess}')
        np_.goto(B + '/customer/profile'); f = np_.locator('form[action="/customer/profile"]'); fill_if(f, 'fullName', 'QA_TEST_ User Edited'); submit(f, np_); np_.goto(B + '/customer/profile')
        rec('A08', 'Edit profile name -> saved and shown', 'PASS' if np_.locator('[name=fullName]').input_value() == 'QA_TEST_ User Edited' else 'FAIL', f'value={np_.locator("[name=fullName]").input_value()} flash="{flash(np_)}"')
        np_.goto(B + '/customer/profile'); f = np_.locator('form[action="/customer/profile"]'); fill_if(f, 'email', 'bad@'); f.page.evaluate("f => { f.setAttribute('novalidate',''); f.querySelectorAll('input[type=email]').forEach(e=>e.type='text') }", f.element_handle()); submit(f, np_)
        rec('A08b', 'Profile: invalid email refused', 'PASS' if re.search(r'valid email|email', flash(np_), re.I) else 'FAIL', flash(np_)[:200])
        np_.goto(B + '/customer/profile'); f = np_.locator('form[action="/customer/profile"]'); f.locator('input[type=file]').first.set_input_files({'name': 'QA_TEST_avatar.png', 'mimeType': 'image/png', 'buffer': PNG}); submit(f, np_)
        rec('A08c', 'Profile photo upload (1x1 PNG)', 'PASS' if flash(np_) and not re.search(r'Check|Upload a', flash(np_)) else 'INFO', flash(np_)[:200])
        np_.goto(B + '/account/forgot-password'); f = np_.locator('main form[method=post]').first; fill_if(f, 'email', em); submit(f, np_); rec('A09', 'Forgot password accepted (neutral message); email queued?', 'PASS' if flash(np_) else 'FAIL', flash(np_)[:200])
        go(a, B + '/admin/notifications/logs'); rec('A09b', 'Password-reset email in delivery log (SMTP unconfigured -> Failed/Queued)', 'PASS' if re.search(r'password|reset', body(a), re.I) and em in body(a) else 'INFO', re.findall(r'[^\n]*(?:reset|password)[^\n]*', body(a), re.I)[:2])
        np_.goto(B + '/account/reset-password?token=QA_TEST_invalid'); rec('A10', 'Reset link with invalid token is refused', 'PASS' if re.search(r'invalid|expired|not valid', body(np_), re.I) or '/account/login' in np_.url or '/forgot' in np_.url else 'FAIL', f'url={np_.url.replace(B, "")} text={main(np_)[:150]}')
        np_.goto(B + '/customer'); np_.locator('form[action="/account/logout"] button').first.click(); np_.wait_for_load_state(); np_.goto(B + '/customer/profile')
        rec('A11', 'Logout -> protected page redirects to login', 'PASS' if '/account/login' in np_.url else 'FAIL', f'url={np_.url.replace(B, "")}')
        go(a, B + '/admin/users?q=QA_TEST_'); rec('A12', 'New user visible in admin Users with status', 'PASS' if 'QA_TEST_' in body(a) else 'FAIL', re.findall(r'[^\n]*QA_TEST_[^\n]*', body(a))[:2])
        l = a.locator('a[href^="/admin/users/"]').filter(has_text='QA_TEST_').first
        if l.count():
            go(a, B + l.get_attribute('href')); uid = l.get_attribute('href'); f = a.locator(f'form[action="{uid}/status"]')
            if f.count():
                pick(f, 'status', 'Suspend'); submit(f, a, 'QA_TEST_ suspension test'); rec('A13', 'Admin suspends the user', 'PASS' if re.search(r'updated|suspend', flash(a), re.I) else 'FAIL', flash(a)[:150])
                np_.goto(B + '/account/login'); np_.fill('#em', em); np_.fill('#pw', 'Qa_Test#2027'); np_.locator('form[action="/account/login"] button[type=submit]').first.click(); np_.wait_for_load_state()
                rec('A13b', 'Suspended user cannot log in (message shown)', 'PASS' if '/account/login' in np_.url and flash(np_) else 'FAIL', f'url={np_.url.replace(B, "")} flash="{flash(np_)}"')
                go(a, B + uid); f = a.locator(f'form[action="{uid}/status"]'); pick(f, 'status', 'Active'); submit(f, a, 'QA_TEST_ reactivated'); rec('A13c', 'Admin reactivates the user', 'INFO', flash(a)[:120])
            fn = a.locator(f'form[action="{uid}/note"]')
            if fn.count(): fill_if(fn, 'note', 'QA_TEST_ internal note'); submit(fn, a); rec('A14', 'Admin adds an internal note to the user', 'PASS' if 'QA_TEST_ internal note' in body(a) else 'FAIL', flash(a)[:120])
        ctx.close()
    except Exception as e: rec('A00', 'Account flow', 'NOT TESTED', traceback.format_exc()[-300:])
    # ================= S: support flows
    try:
        gp.goto(B + '/contact'); f = gp.locator('form[action="/contact"]'); fill_if(f, 'Name', 'QA_TEST_ Visitor'); fill_if(f, 'Email', 'qa_test_visitor@rently.test'); fill_if(f, 'Mobile', '+971501234570'); pick(f, 'Topic'); fill_if(f, 'Body', 'QA_TEST_ contact form message from the audit, please ignore.'); submit(f, gp)
        rec('S01', 'Guest sends the contact form', 'PASS' if re.search(r'thanks|received|sent', flash(gp) + main(gp), re.I) else 'FAIL', f'url={gp.url.replace(B, "")} flash="{flash(gp)}"', shot(gp, 'S01-contact'))
        go(a, B + '/admin/cases/contact'); row = [r.inner_text().replace('\n', ' | ')[:160] for r in a.locator('tbody tr').all() if 'QA_TEST_' in r.inner_text()]
        rec('S02', 'Contact message appears in admin Contact inbox', 'PASS' if row else 'FAIL', row[:1] or main(a)[:200]); created['contact_cases'].append(row[0][:40] if row else None)
        l = a.locator('tbody tr').filter(has_text='QA_TEST_').locator('a').first
        if l.count():
            go(a, B + l.get_attribute('href')); fr = a.locator('form[action*="/status"]').first
            if fr.count(): submit(fr, a); rec('S03', 'Admin marks the contact message resolved', 'PASS' if re.search(r'resolved|updated', flash(a) + body(a), re.I) else 'FAIL', flash(a)[:150])
            else: rec('S03', 'Resolve contact message', 'INFO', 'no status form on detail: ' + str(a.evaluate("[...document.querySelectorAll('main form')].map(f=>f.getAttribute('action'))")))
        go(a, B + '/admin/notifications/inbox'); rec('S02b', 'Staff alert for the new contact message', 'PASS' if re.search(r'contact|message', body(a), re.I) and 'QA_TEST_' in body(a) else 'INFO', re.findall(r'[^\n]*(?:ontact|QA_TEST_)[^\n]*', body(a))[:2])
        go(pg, B + '/item/1007'); fm = pg.locator('form[action="/customer/messages/start"]').first
        if fm.count():
            submit(fm, pg); fs = pg.locator('form[action$="/send"]').first
            if fs.count(): fill_if(fs, 'body', 'QA_TEST_ hello, is the system available with 2 mics? My phone is 050 123 4567 and email test@x.com'); submit(fs, pg)
            rec('S04', 'Customer starts a thread from the item page and sends a message (contact details masked?)', 'PASS' if 'QA_TEST_ hello' in body(pg) else 'FAIL', f'url={pg.url.replace(B, "")} masked phone={"050 123 4567" not in body(pg)} masked email={"test@x.com" not in body(pg)} flash="{flash(pg)}"', shot(pg, 'S04-message'))
            tid = re.search(r'/customer/messages/(\d+)', pg.url); created['messages'].append(tid.group(1) if tid else pg.url)
            go(mp, B + '/member/messages'); rec('S05', 'Owner sees the new message with unread marker', 'PASS' if 'QA_TEST_ hello' in body(mp) else 'FAIL', re.findall(r'[^\n]*QA_TEST_ hello[^\n]*', body(mp))[:1])
            l = mp.locator('a[href^="/member/messages/"]').filter(has_text='QA_TEST_ hello').first
            if not l.count(): l = mp.locator('a[href^="/member/messages/"]').first
            if l.count():
                go(mp, B + l.get_attribute('href')); fs = mp.locator('form[action$="/send"]').first
                if fs.count(): fill_if(fs, 'body', 'QA_TEST_ reply from owner: yes, two mics included.'); submit(fs, mp); rec('S06', 'Owner replies in the thread', 'PASS' if 'QA_TEST_ reply from owner' in body(mp) else 'FAIL', flash(mp)[:150])
                go(pg, B + '/customer/notifications'); rec('S07', 'Customer notified of the reply (message.new)', 'PASS' if re.search(r'message|reply', body(pg), re.I) and 'Fatima' in body(pg) else 'INFO', re.findall(r'[^\n]*(?:essage|reply)[^\n]*', body(pg))[:2])
                fr = mp.locator('form[action*="/report/"]').first
                if fr.count(): submit(fr, mp, 'QA_TEST_ report test'); rec('S08', 'Report a message (owner) -> admin moderation', 'PASS' if flash(mp) else 'FAIL', flash(mp)[:150])
            go(a, B + '/admin/messages'); rec('S09', 'Admin can see/moderate message threads (incl. reported)', 'PASS' if 'QA_TEST_' in body(a) else 'INFO', re.findall(r'[^\n]*QA_TEST_[^\n]*', body(a))[:2])
        else: rec('S04', 'Message owner button on item page', 'FAIL', 'no messages/start form')
        go(a, B + '/admin/cases'); l = a.locator('a[href^="/admin/cases/"]').filter(has_text='CS-45007').first
        if l.count():
            go(a, B + l.get_attribute('href')); fr = a.locator('form[action$="/reply"]'); fill_if(fr, 'body', 'QA_TEST_ support reply: we have contacted the owner.'); submit(fr, a)
            rec('S10', 'Staff replies to a support case', 'PASS' if 'QA_TEST_ support reply' in body(a) else 'FAIL', flash(a)[:150])
            go(pg, B + '/customer/issues'); rec('S11', 'Customer sees the staff reply under Claims and issues', 'PASS' if 'QA_TEST_ support reply' in body(pg) else 'FAIL', re.findall(r'[^\n]*support reply[^\n]*', body(pg))[:1])
            go(a, B + l.get_attribute('href')); fres = a.locator('form[action$="/resolve"]'); fill_if(fres, 'resolution', 'QA_TEST_ resolved by audit'); submit(fres, a); rec('S12', 'Staff resolves the case; customer notified', 'PASS' if re.search(r'resolved', flash(a) + body(a), re.I) else 'FAIL', flash(a)[:150])
            go(pg, B + '/customer/notifications'); rec('S12b', 'Customer notification for case resolved', 'PASS' if 'CS-45007' in body(pg) and re.search(r'resolved|closed', body(pg), re.I) else 'INFO', re.findall(r'[^\n]*CS-45007[^\n]*', body(pg))[:2])
        else: rec('S10', 'Case CS-45007 in admin', 'NOT TESTED', 'not found')
    except Exception as e: rec('S00', 'Support flow', 'NOT TESTED', traceback.format_exc()[-300:])
    # ================= M: admin flows
    try:
        go(a, B + '/admin/roles/new'); f = a.locator('form[action="/admin/roles/save"]'); fill_if(f, 'name', 'QA_TEST_ Support Only'); fill_if(f, 'description', 'QA_TEST_ role: support module only')
        a.evaluate("f => { [...f.querySelectorAll('input[name=perm]')].forEach(c => { c.checked = /cases|support|dashboard/i.test(c.value) && /view|read/i.test(c.value); }); }", f.element_handle()); submit(f, a)
        rec('M01', 'Create a custom role with limited permissions', 'PASS' if re.search(r'saved|created', flash(a), re.I) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"'); created['roles'].append('QA_TEST_ Support Only')
        go(a, B + '/admin/staff/new'); f = a.locator('form[action="/admin/staff/new"]'); sem = f'qa_test_staff_{int(time.time())}@rently.test'
        fill_if(f, 'FullName', 'QA_TEST_ Staff'); fill_if(f, 'Email', sem); fill_if(f, 'Mobile', '+971501234571'); fill_if(f, 'JobTitle', 'QA'); pick(f, 'RoleId', 'QA_TEST_'); pick(f, 'LocationId'); submit(f, a)
        rec('M02', 'Create staff account with the custom role (invitation)', 'PASS' if re.search(r'created|invit|sent', flash(a), re.I) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"', shot(a, 'M02-staff')); created['staff'].append(sem)
        go(a, B + '/admin/notifications/logs'); rec('M02b', 'Staff invitation email in delivery log', 'PASS' if sem in body(a) else 'INFO', re.findall(r'[^\n]*(?:invit|staff)[^\n]*', body(a), re.I)[:2])
        go(a, B + '/admin/staff'); l = a.locator('a[href^="/admin/staff/"]').filter(has_text='QA_TEST_').first
        if l.count():
            go(a, B + l.get_attribute('href')); sid_ = l.get_attribute('href'); fd = a.locator(f'form[action="{sid_}/disable"]')
            if fd.count(): submit(fd, a, 'QA_TEST_ disable'); rec('M03', 'Disable staff account', 'PASS' if re.search(r'disabled', flash(a), re.I) else 'FAIL', flash(a)[:120])
            go(a, B + '/admin/audit?q=QA_TEST_'); rec('M04', 'Audit log records role/staff changes', 'PASS' if 'QA_TEST_' in body(a) else 'FAIL', re.findall(r'[^\n]*QA_TEST_[^\n]*', body(a))[:3])
        # permission check: log in as a seeded limited staff (support agent) and open a finance page
        for em_, label in [('support@rently.test', 'Support Agent'), ('content@rently.test', 'Content Editor')]:
            try:
                cs, sp = login(br, em_, '/admin/login')
                if '/admin' in sp.url and 'login' not in sp.url:
                    sp.goto(B + '/admin/settings/payment-gateway'); r1 = sp.url.replace(B, ''); t1 = txt(sp, 'h1', 60); sp.goto(B + '/admin/payouts'); r2 = sp.url.replace(B, ''); sp.goto(B + '/admin/users'); r3 = sp.url.replace(B, '')
                    rec('M05', f'{label} direct URL to payment settings / payouts / users is blocked', 'PASS' if all('403' in x or 'denied' in x or 'login' in x for x in (r1, r2)) or 'denied' in t1.lower() or '403' in t1 else 'FAIL', f'payment-gateway -> {r1} ({t1}); payouts -> {r2}; users -> {r3}', shot(sp, f'M05-{label.replace(" ", "")}'))
                else: rec('M05', f'{label} login', 'NOT TESTED', f'login failed for seeded {em_}: {sp.url.replace(B, "")} {flash(sp)}')
                cs.close()
            except Exception as e: rec('M05', f'{label} permission check', 'NOT TESTED', str(e)[:120])
        go(a, B + '/admin/inventory/new'); f = a.locator('form[action="/admin/inventory/save"]'); fill_if(f, 'Name', 'QA_TEST_ Hub Drill'); fill_if(f, 'AssetTag', 'QA-TEST-001'); pick(f, 'CategoryId'); a.wait_for_timeout(500); pick(f, 'SubcategoryId'); pick(f, 'Condition'); fill_if(f, 'Description', 'QA_TEST_ inventory item created by the audit; keep as draft.')
        for k, v in [('DailyPrice', 40), ('WeeklyPrice', 200), ('MonthlyPrice', 600), ('Deposit', 200), ('GraceMinutes', 30), ('LateFeeHourly', 5), ('LateFeeDailyMax', 40), ('ReplacementValue', 800), ('MinDays', 1), ('MaxDays', 30)]: fill_if(f, k, v)
        fill_if(f, 'PickupInstructions', '<p>QA_TEST_ pickup</p>'); fill_if(f, 'RentalTerms', 'QA_TEST_ terms'); pick(f, 'CancellationPolicy'); pick(f, 'Status', 'Draft'); pick(f, 'LocationId')
        if f.locator('input[type=file]').count(): f.locator('input[type=file]').first.set_input_files({'name': 'QA_TEST_item.png', 'mimeType': 'image/png', 'buffer': PNG})
        submit(f, a); iid = re.search(r'/admin/inventory/(\d+)', a.url)
        rec('M06', 'Admin creates a Rently-owned inventory item (Draft)', 'PASS' if re.search(r'saved|created', flash(a), re.I) and not re.search(r'Check the form', flash(a)) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"', shot(a, 'M06-inventory'))
        if iid: created['inventory'].append(iid.group(1)); gp.goto(B + f'/item/{iid.group(1)}'); rec('M06b', 'Draft inventory item not public', 'PASS' if 'QA_TEST_ Hub Drill' not in body(gp) else 'FAIL', gp.title())
        go(a, B + '/admin/inventory?q=QA_TEST_'); rec('M06c', 'Item listed in admin inventory with asset tag', 'PASS' if 'QA-TEST-001' in body(a) or 'QA_TEST_ Hub Drill' in body(a) else 'FAIL', re.findall(r'[^\n]*QA[_-]TEST[^\n]*', body(a))[:2])
        go(a, B + '/admin/locations/new'); f = a.locator('form[action="/admin/locations/save"]'); fill_if(f, 'Code', 'QATEST'); fill_if(f, 'Name', 'QA_TEST_ Hub'); fill_if(f, 'Address', 'QA street 1'); pick(f, 'Emirate'); fill_if(f, 'Latitude', '25.2'); fill_if(f, 'Longitude', '55.3'); fill_if(f, 'Phone', '+97140000000'); fill_if(f, 'Email', 'qa_test_hub@rently.test'); pick(f, 'Status', 'Inactive'); submit(f, a)
        rec('M07', 'Admin creates a hub location (Inactive)', 'PASS' if re.search(r'saved|created', flash(a), re.I) and not re.search(r'Check the form', flash(a)) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"'); created['locations'].append('QATEST')
        gp.goto(B + '/'); rec('M07b', 'Inactive hub not offered on the public site', 'PASS' if 'QA_TEST_ Hub' not in body(gp) else 'FAIL', '')
        go(a, B + '/admin/categories'); f = a.locator('form[action="/admin/categories/save"]').first
        if f.count(): fill_if(f, 'Name', 'QA_TEST_ Category'); fill_if(f, 'name', 'QA_TEST_ Category'); fill_if(f, 'Slug', 'qa-test-category'); fill_if(f, 'slug', 'qa-test-category'); submit(f, a); rec('M08', 'Admin adds a category', 'PASS' if 'QA_TEST_ Category' in body(a) else 'FAIL', f'flash="{flash(a)}" fields={f.evaluate("f=>[...f.querySelectorAll(\'[name]\')].map(e=>e.name)") if f.count() else []}'); created['categories'].append('qa-test-category')
        gp.goto(B + '/categories'); rec('M08b', 'New category visible on the public categories page', 'PASS' if 'QA_TEST_ Category' in body(gp) else 'INFO', f'shown={"QA_TEST_ Category" in body(gp)}')
        go(a, B + '/admin/refunds/new?bookingId=261054'); f = a.locator('form[action="/admin/refunds/new"]')
        if f.count():
            fill_if(f, 'amount', '99999'); fill_if(f, 'reason', 'QA_TEST_ over-refund must be refused'); submit(f, a); rec('M09a', 'Manual refund above the amount paid is refused', 'PASS' if re.search(r'exceed|maximum|at most|cannot|more than', flash(a), re.I) else 'FAIL', flash(a)[:200])
            go(a, B + '/admin/refunds/new?bookingId=261054'); f = a.locator('form[action="/admin/refunds/new"]'); fill_if(f, 'amount', '10'); fill_if(f, 'reason', 'QA_TEST_ goodwill partial refund'); submit(f, a)
            rec('M09b', 'Manual partial refund AED 10 recorded (sandbox) + customer notified', 'PASS' if re.search(r'refund', flash(a), re.I) and not re.search(r'Check|cannot', flash(a), re.I) else 'FAIL', f'url={a.url.replace(B, "")} flash="{flash(a)}"', shot(a, 'M09b-refund')); created['refunds'].append('BK-261054 AED 10')
            go(pg, B + '/customer/refunds'); rec('M09c', 'Customer sees the refund row', 'PASS' if 'BK-261054' in body(pg) and '10.00' in body(pg) else 'FAIL', re.findall(r'[^\n]*BK-261054[^\n]*', body(pg))[:2])
            go(pg, B + '/customer/notifications'); rec('M09d', 'refund notification to customer', 'PASS' if re.search(r'refund', body(pg), re.I) and 'BK-261054' in body(pg) else 'INFO', re.findall(r'[^\n]*(?:efund)[^\n]*', body(pg))[:2])
        else: rec('M09a', 'Manual refund form', 'FAIL', 'no form at /admin/refunds/new?bookingId=261054: ' + main(a)[:150])
        go(a, B + '/admin/cms/promotions/new'); f = a.locator('main form[method=post]').first
        if f.count():
            fill_if(f, 'Name', 'QA_TEST_ promo'); fill_if(f, 'Code', 'QATEST10'); pick(f, 'DiscountType', 'Percent'); fill_if(f, 'DiscountValue', '10'); fill_if(f, 'MinAmount', '0'); fill_if(f, 'ValidFrom', day(-1)); fill_if(f, 'ValidTo', day(-1)); fill_if(f, 'StartsOn', day(-1)); fill_if(f, 'EndsOn', day(-1)); pick(f, 'Status', 'Active'); pick(f, 'AppliesTo'); submit(f, a)
            rec('M10', 'Admin creates an (already expired) promo QATEST10', 'PASS' if re.search(r'saved|created', flash(a), re.I) else 'FAIL', f'flash="{flash(a)}" fields={f.evaluate("f=>[...f.querySelectorAll(\'[name]\')].map(e=>e.name+\'=\'+e.value)") if f.count() else []}'[:400]); created['promotions'].append('QATEST10')
            go(pg, B + '/item/1041'); pg.fill('#bs', day(90)); pg.locator('#bs').dispatch_event('change'); pg.fill('#be', day(92)); pg.locator('#be').dispatch_event('change'); pg.wait_for_timeout(600); ff = pg.locator('form[action="/checkout/reserve"]'); ff.locator('[name=PromoCode]').fill('QATEST10'); ff.locator('input[name=AcceptTerms]').check(); ff.locator('button[type=submit]').first.click(); pg.wait_for_load_state()
            rec('M10b', 'Expired promo code refused at checkout', 'PASS' if '/checkout/' not in pg.url and re.search(r'promo|expired|valid', flash(pg), re.I) else 'FAIL', f'url={pg.url.replace(B, "")} flash="{flash(pg)}"')
            if '/checkout/' in pg.url: created.setdefault('bookings', []).append(pg.url.split('/')[-1])
        else: rec('M10', 'Promotion form', 'NOT TESTED', 'no form at /admin/cms/promotions/new')
        go(a, B + '/admin/reports'); rec('M11', 'Reports page lists today\'s QA bookings (revenue/bookings report)', 'INFO', f'links={a.evaluate("[...document.querySelectorAll(chr(109)+chr(97)+chr(105)+chr(110)+chr(32)+chr(97))].map(a=>a.textContent.trim()).slice(0,12)") if False else [t for t in a.locator("main a").all_inner_texts()][:12]}')
        r = ca.request.get(B + '/admin/bookings?export=csv'); rec('M12', 'Bookings CSV export downloads', 'PASS' if r.status == 200 and ('csv' in r.headers.get('content-type', '') or 'attachment' in r.headers.get('content-disposition', '')) else 'FAIL', f'status={r.status} type={r.headers.get("content-type", "")[:40]} bytes={len(r.body())} has BK-261055={b"BK-261055" in r.body()}')
    except Exception as e: rec('M00', 'Admin flows', 'NOT TESTED', traceback.format_exc()[-300:])
    br.close()
json.dump({'results': R, 'created': created}, open(os.path.join(QA, 'raw', 'scenarios6.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
from collections import Counter; print(Counter(r['result'] for r in R)); print('created', created)
