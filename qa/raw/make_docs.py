"""Writes qa/settings-inventory.md, qa/hardcoded-values.md and qa/flows.md (route part) from code scans."""
import json, io, os, re, subprocess, sys
from collections import defaultdict
QA = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ROOT = os.path.dirname(QA)
APP = os.path.join(ROOT, 'Rently')

# ---------- settings inventory
pages = json.load(io.open(os.path.join(QA, 'raw', 'settings.json'), encoding='utf-8'))
out = ['# Settings inventory (what exists today)', '',
       'Source: `Rently/Infrastructure/SettingsCatalog.cs` (single catalog; values stored in `dbo.SystemSettings`, secrets encrypted, edited at `/admin/settings/{page}`).',
       f'Pages: {len(pages)}. Fields: {sum(len(s["fields"]) for p in pages for s in p["sections"])}. Also present: `/admin/settings/account` (staff profile/password/sessions) and `/admin/settings/backup` (database backup) as custom pages, and `/admin/settings/system` (system information).', '',
       '| Page (group) | URL | Section | Field key | Label | Type | Options / notes |', '|---|---|---|---|---|---|---|']
for p in pages:
    for s in p['sections']:
        for f in s['fields']:
            opts = ', '.join(f['options']) if f['options'] else ''
            out.append(f"| {p['title']} ({p['group']}) | /admin/settings/{p['key']} | {s['title']} | `{f['key']}` | {f['label']} | {f['type']}{' *' if f['required'] else ''} | {opts} |")
out += ['', '## Integrations present in code', '',
        '| Integration | In code | Configurable in admin | Notes |', '|---|---|---|---|',
        '| Stripe Checkout | yes (`Services/PaymentService.cs`, webhook `/payments/webhook/stripe`) | yes: `/admin/settings/payment-gateway` (mode Sandbox/Test/Live, secret key, webhook secret, "Test connection") | Only gateway. Publishable key not needed (hosted Checkout). |',
        '| SMTP email | yes (`SmtpEmailSender`) | yes: `/admin/settings/email` (host, port, SSL, user, password, from, "Send test") | Not configured on live: all email delivery rows are Skipped. |',
        '| SMS | yes (`HttpSmsSender`, generic JSON POST + bearer key) | yes: `/admin/settings/sms` (endpoint, key, sender ID, daily limit, "Send test") | No named provider (Twilio etc.). Not configured on live. |',
        '| WhatsApp | no | no | missing |',
        '| Push / FCM | no | no | missing (no PWA/app) |',
        '| Google Maps / location | no | n/a | pickup areas are text + emirate list |',
        '| Social login | no | no | missing |',
        '| reCAPTCHA / bot protection | no | no | rate limiting on auth/write/webhook only |',
        '| Analytics (GA/GTM) | no | no | missing |',
        '| File storage | local disk (`App_Data/uploads`) | path in appsettings (`Rently:UploadsPath`) | magic-byte validation JPEG/PNG/WEBP/PDF |',
        '| Database backup | yes (`/admin/settings/backup`) | yes | writes .bak to `Rently:BackupPath` |']
io.open(os.path.join(QA, 'settings-inventory.md'), 'w', encoding='utf-8').write('\n'.join(out) + '\n')

# ---------- hardcoded values
def grep(pattern, include, exclude_dirs=('obj', 'bin', 'vendor', 'rently-assets')):
    hits = []
    for d, dirs, fs in os.walk(APP):
        dirs[:] = [x for x in dirs if x not in exclude_dirs]
        for f in fs:
            if not f.endswith(include) or f == 'rently.html': continue
            p = os.path.join(d, f)
            try: lines = io.open(p, encoding='utf-8', errors='ignore').read().split('\n')
            except Exception: continue
            for i, l in enumerate(lines, 1):
                if re.search(pattern, l): hits.append((os.path.relpath(p, ROOT).replace(os.sep, '/'), i, l.strip()[:110]))
    return hits
H = ['# Hardcoded values that should be configurable', '',
     'Legend: **Setting exists** = already in `/admin/settings`; **Partly** = a setting exists but the value is also hardcoded elsewhere; **Missing** = no setting.', '',
     '| # | Value | Where (file:line, first occurrences) | Occurrences | Status | Should move to |', '|---|---|---|---|---|---|']
rows = []
def add(name, hits, status, target, show=4):
    where = '<br>'.join(f'`{f}:{n}`' for f, n, _ in hits[:show]) or '-'
    rows.append((name, where, len(hits), status, target))
add('Theme colours (hex) in CSS: `--rn-forest #0B4A3F`, `--rn-emerald #0E8A68`, `--rn-gold #D9A21B`, backgrounds, text, borders', grep(r'#[0-9a-fA-F]{6}\b', ('.css',)), 'Partly (only `brand.primaryColor` is a setting; it is injected as `--rn-brand-custom` but the palette, buttons, links, status colours are fixed in CSS)', 'Branding > Theme colours (primary, secondary, accent, background, surface, text, muted, link, border, success/warning/error, button colours, radius)')
add('Logo / favicon / mark image paths `/images/logo/*.png`', grep(r'/images/logo/', ('.cshtml', '.cs')), 'Missing (no upload; files shipped in wwwroot)', 'Branding > Logo (light/dark), favicon, OG image upload')
add('Fonts: `Outfit` (self-hosted) and base font size in CSS', grep(r"font-family:\s*['\"]?Outfit|--rn-font", ('.css',)), 'Missing', 'Branding > Fonts')
add('Currency: catalog only offers `AED`; `AED` literal in NotificationsController, Domain.cs, site.js, member listing form', grep(r'"AED"|\'AED\'|\bAED\b', ('.cs', '.cshtml', '.js')), 'Partly (setting `currency.code` exists with one option)', 'Currency & tax module (multi-currency, symbol position, decimals)')
add('VAT default 5% in code (`SettingKeys.VatRate, 5`) and refund approval suffix "AED"', grep(r'VatRate, 5|Suffix: "AED"', ('.cs',)), 'Setting exists (`pricing.vatRate`) – default only', 'Tax engine per country (name, rate, inclusive/exclusive, TRN)')
add('Emirates list `SettingsCatalog.Emirates` used directly in admin filters/validation', grep(r'SettingsCatalog\.Emirates', ('.cs',)), 'Partly (public site uses the `locations.emirates` setting; admin filters use the constant)', 'Locations table (admin-managed) used everywhere')
add('Time zone and date format options limited to `Asia/Dubai`, 3 date formats, 2 time formats', grep(r'"Asia/Dubai"', ('.cs',)), 'Setting exists (single option)', 'General > Timezone list')
add('Listing condition / cancellation policy / return condition option lists', grep(r'Policies = \{|Conditions = \{|ReturnConditions = \{', ('.cs',)), 'Missing', 'Business rules > dropdown option lists')
add('Booking statuses, issue types, contact topics (fixed lists)', grep(r'HandoverIssueTypes|IssueTypes =|Topics = \{', ('.cs',)), 'Missing (acceptable for statuses; issue types/topics could be lists)', 'Business rules')
add('Email subject/body text outside templates (verification, reset) – rendered from DB templates', grep(r'QueueEmailAsync\("', ('.cs',)), 'Setting exists (templates in DB)', '-')
add('Password rules defaults (min 10, upper/lower, number)', grep(r'PwMinLength, 10', ('.cs',)), 'Setting exists', '-')
add('Rate limits (auth 10/min, write 60/min, webhook 300/min)', grep(r'PermitLimit = \d+', ('.cs',)), 'Missing (code constants)', 'Security settings (optional)')
add('Session lifetime 30 days, no sliding expiration', grep(r'ExpireTimeSpan = TimeSpan', ('.cs',)), 'Partly (`security.sessionHours` setting exists – verify it is applied)', 'Security')
add('Landing page `wwwroot/rently.html` (marketing page): all text, images, prices hardcoded in HTML', [('Rently/wwwroot/rently.html', 1, '')], 'Missing (static export)', 'Out of scope for the app; CMS if needed')
add('Social links / WhatsApp / map location in footer', grep(r'whatsapp|instagram|facebook|twitter|linkedin', ('.cshtml',)), 'Missing (none shown)', 'General > Social links')
for i, (n, w, c, s, t) in enumerate(rows, 1):
    H.append(f'| {i} | {n} | {w} | {c} | {s} | {t} |')
H += ['', 'Not hardcoded (already settings or DB): site name, tagline, support email/phone, legal name, TRN, address, email footer, service fee, VAT rate, commission, deposits, cancellation windows, late fees, payout rules, SMTP, SMS, Stripe keys, maintenance mode, SEO defaults, CMS pages, FAQ, banners, categories, promotions, notification templates.']
io.open(os.path.join(QA, 'hardcoded-values.md'), 'w', encoding='utf-8').write('\n'.join(H) + '\n')

# ---------- routes grouped (for flows.md and page inventory)
routes = json.load(io.open(os.path.join(QA, 'raw', 'routes.json'), encoding='utf-8'))
posts = defaultdict(list)
for r in routes:
    if r['verb'] == 'Post': posts[r['area']].append(r['route'])
R = ['## Appendix: every POST action by area (from controllers)', '']
for a in ['Public', 'Customer', 'Member', 'Admin']:
    R.append(f'**{a}** ({len(posts[a])}): ' + ', '.join(f'`{x}`' for x in sorted(set(posts[a]))))
    R.append('')
io.open(os.path.join(QA, 'raw', 'post-routes.md'), 'w', encoding='utf-8').write('\n'.join(R))
print('settings-inventory.md, hardcoded-values.md, raw/post-routes.md written;', len(rows), 'hardcoded rows')
