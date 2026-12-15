"""Form audit on LIVE. For every POST form found by the crawl (deduplicated by action pattern per role) submit it
(a) EMPTY and (b) with INVALID/boundary values (bad email/phone, negative numbers, 3000-char text with Arabic, emoji
and <script>, past dates, short password). Records: outcome URL, validation messages, built-in ASP.NET message leak,
message visibility at the top after submit, scroll position, and whether the page errored.
LIVE safety rules (each skipped form is recorded as NOT TESTED with the reason):
 - edit forms of existing live records (>=5 fields on a /{id} page, settings pages, profile/bank/security) are not
   blanked or garbage-saved, because a validation gap would damage real data; they are tested on their /new pages
   or on QA_TEST_ records instead. Settings get a separate boundary test with immediate restore (VAT 150, fee -5).
 - state-changing actions (approve/cancel/delete/status/...) without a free-text field are not fired;
   those with a reason/note/details field are submitted EMPTY only (validation must reject).
 - careful creators (refunds, payouts, become-member) are submitted EMPTY only.
Output: qa/raw/forms.json. Usage: python forms.py crawl.json"""
import sys, json, re, os
from playwright.sync_api import sync_playwright
B = 'https://rently.x1980.com'
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
crawl = json.load(open(sys.argv[1], encoding='utf-8'))
LOGIN = {'customer': ('sara@rently.test', '/account/login'), 'member': ('fatima@rently.test', '/account/login'), 'admin': ('admin@rently.test', '/admin/login')}
DESTRUCTIVE = re.compile(r'logout|delete|remove|cancel|approve|decline|reject|resolve|reopen|/pay$|/pay\b|close|revoke|restore|archive|pause|unpause|suspend|reinstate|settle|complete|fail|processing|retry|reconcile|read-all|/read$|feature|primary|/lang|status$|decide|ready|pickup|return|evidence|request-info|/run|/test|send-otp|verify|report|tier|/rate$|adjust|homepage|footer|featured|moderate|invite|enable|disable|block|unblock|publish|hide|sandbox|favourite|reset-password|sessions|/review$|respond|/start$', re.I)
CAREFUL = re.compile(r'refunds/new|payouts|commission|become-member|/claim$|/extend$|/issue$|/message$|/send$|/note$|/reply$', re.I)
RECORD_PAGE = re.compile(r'/\d+$|/admin/settings/|/admin/cms/(homepage|footer|featured|banners|faq)$|/customer/profile|/member/profile|/member/bank|/customer/security|/admin/cms/promotions/\d+|/admin/cms/faq/\d+|/admin/cms/banners/\d+')
BUILTIN = re.compile(r"The .+ field is required|The value '.*' is|must be a number|A value (is required|for the)|is not valid for|field .+ must be")
QA_PAGE = '/admin/cms/pages/11'
LONG = 'QA_TEST_ ' + 'x' * 2990 + ' عربي 🎉 <script>alert(1)</script>'
def pattern(a): return re.sub(r'/\d+', '/{id}', a)
res = []
def rec(**k): res.append(k); print(k['result'], k['role'], k['action'], k['mode'], '|', str(k.get('messages', k.get('reason', '')))[:110], flush=True)
PREP = """([f, mode]) => {
  document.querySelectorAll('details').forEach(d => d.open = true);
  f.setAttribute('novalidate', '');
  const els = [...f.querySelectorAll('input:not([type=hidden]):not([type=submit]):not([type=button]), select, textarea')];
  for (const e of els) {
    ['required','pattern','min','max','minlength','maxlength','step'].forEach(a => e.removeAttribute(a));
    const t = (e.type || e.tagName).toLowerCase(), n = (e.name || '').toLowerCase();
    if (mode === 'empty') {
      if (t === 'checkbox' || t === 'radio') e.checked = false;
      else if (t === 'select-one' || e.tagName === 'SELECT') { const o = [...e.options].find(o => o.value === ''); e.selectedIndex = o ? [...e.options].indexOf(o) : 0; }
      else if (t === 'file') {}
      else e.value = '';
    } else {
      if (t === 'checkbox' || t === 'radio') e.checked = false;
      else if (e.tagName === 'SELECT') { if (e.options.length) e.selectedIndex = e.options.length - 1; }
      else if (t === 'email' || n.includes('mail')) { e.type = 'text'; e.value = 'bad@'; }
      else if (t === 'tel' || n.includes('mobile') || n.includes('phone')) { e.value = '+123'; }
      else if (t === 'number' || /price|amount|deposit|days|hours|percent|rate|fee|value|max|min|qty|count|lat|long/.test(n)) { e.type = 'text'; e.value = '-5'; }
      else if (t === 'date' || t === 'datetime-local' || t === 'time') { e.value = t === 'time' ? '25:99' : '2020-01-01' + (t === 'datetime-local' ? 'T00:00' : ''); }
      else if (t === 'password') e.value = 'short';
      else if (t === 'url') { e.type = 'text'; e.value = 'javascript:alert(1)'; }
      else if (t === 'color') e.value = '#000000';
      else if (t === 'file') {}
      else e.value = %LONG%;
    }
  }
  return els.map(e => (e.name || e.id) + ':' + (e.type || e.tagName).toLowerCase());
}""".replace('%LONG%', json.dumps(LONG))
MSG = """() => { const sel = '.alert, .flash, .notice, .invalid-feedback, .validation-summary-errors, .field-validation-error, .text-danger, [role=alert]';
  const els = [...document.querySelectorAll(sel)].filter(e => e.offsetParent !== null && e.textContent.trim());
  const first = els[0] ? els[0].getBoundingClientRect() : null;
  return { msgs: [...new Set(els.map(e => e.textContent.trim().replace(/\\s+/g, ' ').slice(0, 160)))].slice(0, 8), firstY: first ? Math.round(first.y) : null, scrollY: Math.round(scrollY), body: document.body.innerText.slice(0, 600) }; }"""
with sync_playwright() as p:
    br = p.chromium.launch(channel='chrome')
    for role, pages in crawl.items():
        ctx = br.new_context(viewport={'width': 1366, 'height': 800}); pg = ctx.new_page(); pg.set_default_timeout(30000)
        if role in LOGIN:
            e, l = LOGIN[role]; pg.goto(B + l); pg.fill('#em', e); pg.fill('#pw', 'Demo@2026'); pg.locator(f'form[action="{l}"] button[type=submit]').first.click(); pg.wait_for_load_state()
            print(role, 'login ->', pg.url, flush=True)
        seen = set()
        # prefer /new pages and the QA_TEST_ CMS page for shared save actions
        ordered = sorted(pages, key=lambda x: (0 if x['path'].endswith('/new') or x['path'] == QA_PAGE else 1))
        for page in ordered:
            if page.get('status') != 200: continue
            for f in page.get('forms', []):
                if f['method'] != 'post': continue
                key = pattern(f['action'])
                if key in seen or key in ('/lang', '/account/logout', '/admin/logout', '/admin/search') or (role != 'public' and key in ('/account/login', '/admin/login', '/account/register', '/account/forgot-password', '/admin/forgot-password')): continue
                seen.add(key)
                fields = [x for x in f['fields'] if not x.endswith(':hidden')]
                textish = [x for x in fields if re.search(r':(text|textarea|email|tel|number|password|url|search)$', x)]
                record_page = bool(RECORD_PAGE.search(page['path'])) and page['path'] != QA_PAGE
                if not fields and not DESTRUCTIVE.search(key):
                    rec(role=role, page=page['path'], action=key, mode='-', result='NOT TESTED', reason='button-only form (no inputs) – covered by scenario runs'); continue
                if DESTRUCTIVE.search(key) and not textish:
                    rec(role=role, page=page['path'], action=key, mode='-', result='NOT TESTED', reason='state-changing action without free-text input – not fired on LIVE; covered by scenario runs where safe'); continue
                if record_page and len(fields) >= 4:
                    rec(role=role, page=page['path'], action=key, mode='-', result='NOT TESTED', reason='edit form of an existing live record – empty/garbage save not attempted on LIVE (needs staging DB)'); continue
                modes = ['empty'] if (DESTRUCTIVE.search(key) or CAREFUL.search(key)) else ['empty', 'invalid']
                for mode in modes:
                    try:
                        pg.goto(B + page['path'], wait_until='load')
                        form = pg.locator(f'form[action="{f["action"]}"]').first
                        if not form.count() and f['action'] == page['path'].split('?')[0]: form = pg.locator('form[method=post]:not([action]), form[method=POST]:not([action])').first
                        if not form.count(): rec(role=role, page=page['path'], action=key, mode=mode, result='NOT TESTED', reason='form not found on reload (url now %s)' % pg.url.replace(B, '')); break
                        names = pg.evaluate(PREP, [form.element_handle(), mode])
                        pg.evaluate('window.scrollTo(0, document.body.scrollHeight)')
                        y0 = pg.evaluate('scrollY')
                        pg.evaluate('f => f.requestSubmit ? f.requestSubmit() : f.submit()', form.element_handle())
                        pg.wait_for_load_state(); pg.wait_for_timeout(500)
                        if pg.locator('#rnConfirmGo').is_visible(): pg.locator('#rnConfirmGo').click(); pg.wait_for_load_state(); pg.wait_for_timeout(300)
                        info = pg.evaluate(MSG)
                        msgs = info['msgs']; leak = [m for m in msgs if BUILTIN.search(m)]
                        err = bool(re.search(r'Error 500|Something went wrong|An unhandled|Page not found|Error 404|Error 400', info['body']))
                        changed = pg.url.split('?')[0].rstrip('/') != (B + page['path']).split('?')[0].rstrip('/')
                        accepted = bool(re.search(r'saved|created|sent|submitted|added|updated|published|posted|requested|Thanks', ' '.join(msgs), re.I)) and not re.search(r'Check the form|Enter|Choose|required|valid|at least|too long|must', ' '.join(msgs), re.I)
                        if err: result = 'FAIL'
                        elif leak: result = 'FAIL'
                        elif accepted and mode in ('empty', 'invalid'): result = 'FAIL'
                        elif msgs: result = 'PASS'
                        else: result = 'INFO' if changed else 'FAIL'
                        rec(role=role, page=page['path'], action=key, mode=mode, result=result, url=pg.url.replace(B, ''), fields=names[:20], messages=msgs, builtin=leak, first_message_y=info['firstY'], scroll_before=y0, scrollY=info['scrollY'], page_error=err, accepted=accepted)
                    except Exception as ex:
                        rec(role=role, page=page['path'], action=key, mode=mode, result='NOT TESTED', reason=str(ex).split('\n')[0][:140])
        # settings boundary test (admin only) with immediate restore
        if role == 'admin':
            try:
                pg.goto(B + '/admin/settings/pricing'); vat = pg.locator('[name="pricing.vatRate"]'); fee = pg.locator('[name="pricing.serviceFee"]')
                old = (vat.input_value(), fee.input_value())
                pg.evaluate("() => document.querySelectorAll('[name=\"pricing.vatRate\"],[name=\"pricing.serviceFee\"]').forEach(e => { ['min','max','step','required'].forEach(a => e.removeAttribute(a)); e.type = 'text'; })")
                vat.fill('150'); fee.fill('-5'); pg.locator('form:has([name="pricing.vatRate"]) button[type=submit]').first.click(); pg.wait_for_load_state(); pg.wait_for_timeout(400)
                if pg.locator('#rnConfirmGo').is_visible(): pg.locator('#rnConfirmGo').click(); pg.wait_for_load_state()
                info = pg.evaluate(MSG); now = (pg.locator('[name="pricing.vatRate"]').input_value(), pg.locator('[name="pricing.serviceFee"]').input_value())
                saved_bad = now != old and not re.search(r'between|valid|Check the form|must', ' '.join(info['msgs']), re.I)
                if now != old:
                    pg.locator('[name="pricing.vatRate"]').fill(old[0]); pg.locator('[name="pricing.serviceFee"]').fill(old[1]); pg.locator('form:has([name="pricing.vatRate"]) button[type=submit]').first.click(); pg.wait_for_load_state()
                rec(role=role, page='/admin/settings/pricing', action='/admin/settings/pricing', mode='boundary (VAT 150, fee -5)', result='FAIL' if saved_bad else 'PASS', messages=info['msgs'], values_after_submit=now, restored_to=old)
            except Exception as ex:
                rec(role=role, page='/admin/settings/pricing', action='/admin/settings/pricing', mode='boundary', result='NOT TESTED', reason=str(ex)[:140])
        ctx.close()
    br.close()
json.dump(res, open(os.path.join(QA, 'raw', 'forms.json'), 'w', encoding='utf-8'), indent=1, ensure_ascii=False)
from collections import Counter; print(Counter(r['result'] for r in res), 'forms', len({(r['role'], r['action']) for r in res}))
