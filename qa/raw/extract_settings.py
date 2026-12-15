"""Parses Rently/Infrastructure/SettingsCatalog.cs into qa/raw/settings.json: page -> sections -> fields."""
import re, io, json, os, sys
src = io.open(sys.argv[1], encoding='utf-8').read()
pages = []
page_re = re.compile(r'new\("([\w-]+)", "([^"]*)", "([^"]*)", "([^"]*)", "([^"]*)", new\[\]\s*\{(.*?)\n        \}(?:, Custom: "([^"]*)")?\),?\n', re.S)
for m in page_re.finditer(src):
    key, group, title, icon, subtitle, body, custom = m.groups()
    sections = []
    for sm in re.finditer(r'new SettingSection\("([^"]*)", "([^"]*)", new\[\]\s*\{(.*?)\n            \}\)', body, re.S):
        fields = []
        for fm in re.finditer(r'new SettingField\("([^"]+)", "([^"]+)", FieldType\.(\w+)(.*?)\),?\n', sm.group(3), re.S):
            rest = fm.group(4)
            opts = re.search(r'new\[\] \{ ([^}]*) \}', rest)
            fields.append({'key': fm.group(1), 'label': fm.group(2), 'type': fm.group(3),
                           'required': 'Required: true' in rest, 'options': [o.strip().strip('"') for o in opts.group(1).split(',')] if opts else None})
        sections.append({'title': sm.group(1), 'description': sm.group(2), 'fields': fields})
    pages.append({'key': key, 'group': group, 'title': title, 'subtitle': subtitle, 'custom': custom, 'sections': sections})
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'settings.json')
json.dump(pages, io.open(out, 'w', encoding='utf-8'), indent=1)
print('pages', len(pages), 'fields', sum(len(f['fields']) for p in pages for f in p['sections']))
for p in pages:
    print(f"{p['group']:12s} {p['key']:14s} {p['title']:26s} custom={p['custom']} fields={sum(len(s['fields']) for s in p['sections'])}: " + '; '.join(s['title'] for s in p['sections']))
