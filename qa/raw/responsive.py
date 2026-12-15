"""Responsive matrix: every crawled page x every width x browser x language.
Checks horizontal overflow (lists offending elements), tiny tap targets on touch widths, overlapping text, and saves a
screenshot per page/size. Usage: python responsive.py crawl.json out.csv shots_dir [engine=chromium|firefox|webkit] [sizes=all|core] [langs=en,ar]"""
import sys, json, csv, os, re, time
from playwright.sync_api import sync_playwright

B = 'https://rently.x1980.com'
crawl, OUT, SHOTS = json.load(open(sys.argv[1], encoding='utf-8')), sys.argv[2], sys.argv[3]
ENGINE = sys.argv[4] if len(sys.argv) > 4 else 'chromium'
SIZESET = sys.argv[5] if len(sys.argv) > 5 else 'all'
LANGS = (sys.argv[6] if len(sys.argv) > 6 else 'en,ar').split(',')
ALL = [(320, 568), (360, 740), (375, 667), (390, 844), (414, 896), (430, 932), (844, 390), (768, 1024), (820, 1180), (1024, 768), (1024, 1366),
       (1280, 720), (1366, 768), (1440, 900), (1536, 864), (1920, 1080), (2560, 1440)]
CORE = [(320, 568), (390, 844), (844, 390), (768, 1024), (1024, 768), (1366, 768), (1920, 1080), (2560, 1440)]
SIZES = ALL if SIZESET == 'all' else CORE
LOGIN = {'customer': ('sara@rently.test', '/account/login'), 'member': ('fatima@rently.test', '/account/login'), 'admin': ('admin@rently.test', '/admin/login')}
CHECK = r'''(touch) => {
  const de=document.documentElement, W=de.clientWidth;
  const ovf=de.scrollWidth-W;
  const wide=[]; if(ovf>2){ for(const e of document.querySelectorAll('body *')){ const r=e.getBoundingClientRect(); const cs=getComputedStyle(e);
     if(r.width>0 && r.right>W+2 && cs.position!=='fixed' && cs.visibility!=='hidden' && !e.closest('[data-scroll],.table-wrap,.table-responsive,.overflow-auto,.overflow-x-auto,pre,.chips,.scroll-x')) {
       let overflowParent=false; for(let p=e.parentElement;p;p=p.parentElement){const o=getComputedStyle(p).overflowX; if(o==='auto'||o==='scroll'||o==='hidden'){overflowParent=true;break;}}
       if(!overflowParent) wide.push((e.tagName.toLowerCase()+(e.id?'#'+e.id:'')+(e.className&&typeof e.className==='string'?'.'+e.className.trim().split(/\s+/).slice(0,2).join('.'):''))+'@'+Math.round(r.right-W)+'px'); if(wide.length>=5) break; } } }
  const tiny=[]; if(touch){ for(const e of document.querySelectorAll('a[href],button,input[type=submit],input[type=checkbox],input[type=radio],select')){ const r=e.getBoundingClientRect(); const cs=getComputedStyle(e);
     if(r.width>0&&r.height>0&&cs.visibility!=='hidden'&&(r.width<24||r.height<24)&&!e.closest('.pagination,.breadcrumb,nav[aria-label=breadcrumb],.dropdown-menu,.form-check')){ tiny.push((e.textContent||e.getAttribute('aria-label')||e.name||e.tagName).trim().slice(0,20)+'@'+Math.round(r.width)+'x'+Math.round(r.height)); if(tiny.length>=5) break; } } }
  const clipped=[]; for(const e of document.querySelectorAll('h1,h2,h3,.btn,label,td,th,.kpi,.card-title,p')){ if(e.scrollWidth>e.clientWidth+3 && getComputedStyle(e).overflow!=='visible' && getComputedStyle(e).textOverflow!=='ellipsis' && getComputedStyle(e).whiteSpace==='nowrap'){ clipped.push((e.textContent||'').trim().slice(0,25)); if(clipped.length>=4) break; } }
  const sticky=[...document.querySelectorAll('header,.navbar,.topbar,.sidebar,footer')].filter(e=>{const cs=getComputedStyle(e);return (cs.position==='fixed'||cs.position==='sticky')&&e.getBoundingClientRect().height>innerHeight*0.6}).map(e=>e.tagName.toLowerCase());
  return {ovf,wide,tiny,clipped,sticky,h:de.scrollHeight};
}'''
rows = []
done = set()
if os.path.exists(OUT):
    for r in csv.DictReader(open(OUT, encoding='utf-8')): done.add((r['PageID'], r['Width'], r['Browser'], r['Lang']))
f = open(OUT, 'a', newline='', encoding='utf-8'); w = csv.writer(f)
if not done: w.writerow(['PageID', 'Role', 'Page', 'Width', 'Height', 'Browser', 'Lang', 'Result', 'Issue', 'Screenshot'])
with sync_playwright() as p:
    launcher = {'chromium': p.chromium, 'firefox': p.firefox, 'webkit': p.webkit}[ENGINE]
    br = launcher.launch(channel='chrome') if ENGINE == 'chromium' else launcher.launch()
    for role, pages in crawl.items():
        paths = [x['path'] for x in pages if x.get('status') == 200 and 'html' in str(x.get('title', 'html')) or (x.get('status') == 200 and 'ct' not in x)]
        paths = [x['path'] for x in pages if x.get('status') == 200 and 'ct' not in x]
        for lang in LANGS:
            if lang == 'ar' and role == 'admin': continue  # admin is English only by design
            ctx = br.new_context(viewport={'width': 1366, 'height': 768}, locale='ar' if lang == 'ar' else 'en-GB')
            ctx.add_cookies([{'name': 'rently.lang', 'value': lang, 'url': B}])
            pg = ctx.new_page(); pg.set_default_timeout(45000)
            if role in LOGIN:
                e, l = LOGIN[role]; pg.goto(B + l); pg.fill('#em', e); pg.fill('#pw', 'Demo@2026')
                pg.locator(f'form[action="{l}"] button[type=submit]').first.click(); pg.wait_for_load_state()
                ctx.add_cookies([{'name': 'rently.lang', 'value': lang, 'url': B}])
            for i, path in enumerate(paths):
                pid = f'{role[0].upper()}{i + 1:03d}'
                for (W, H) in SIZES:
                    if (pid, str(W), ENGINE, lang) in done: continue
                    touch = W <= 1024
                    pg.set_viewport_size({'width': W, 'height': H})
                    try:
                        pg.goto(B + path, wait_until='load')
                        pg.wait_for_timeout(250)
                        r = pg.evaluate(CHECK, touch)
                    except Exception as ex:
                        w.writerow([pid, role, path, W, H, ENGINE, lang, 'NOT TESTED', 'load error: ' + str(ex).split('\n')[0][:100], '']); f.flush(); continue
                    issues = []
                    if r['ovf'] > 2: issues.append(f"horizontal overflow {r['ovf']}px: " + ', '.join(r['wide'][:3]))
                    if r['tiny']: issues.append('tiny tap targets: ' + ', '.join(r['tiny'][:3]))
                    if r['clipped']: issues.append('clipped text: ' + ', '.join(r['clipped'][:3]))
                    if r['sticky']: issues.append('fixed element covers >60% of screen: ' + ','.join(r['sticky']))
                    shot = ''
                    if issues or (W, H) in [(390, 844), (768, 1024), (1366, 768), (2560, 1440)]:
                        d = os.path.join(SHOTS, pid); os.makedirs(d, exist_ok=True)
                        shot = os.path.join(d, f'{role}-{W}x{H}-{ENGINE}{"-rtl" if lang == "ar" else ""}.png').replace('\\', '/')
                        try: pg.screenshot(path=shot, full_page=False)
                        except Exception: shot = ''
                    w.writerow([pid, role, path, W, H, ENGINE, lang, 'FAIL' if issues else 'PASS', ' | '.join(issues), shot]); f.flush()
            ctx.close()
            print(role, lang, ENGINE, len(paths), 'pages done', flush=True)
    br.close()
f.close()
