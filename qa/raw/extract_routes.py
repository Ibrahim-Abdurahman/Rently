"""Builds qa/raw/routes.json from every controller: area, verb, route, action, file, attributes."""
import re, os, io, json, sys
from collections import Counter
root = sys.argv[1]
routes = []
for d, _, fs in os.walk(root):
    nd = d.replace(os.sep, '/')
    if '/obj' in nd or '/bin' in nd:
        continue
    for f in fs:
        if not f.endswith('.cs'):
            continue
        p = os.path.join(d, f)
        s = io.open(p, encoding='utf-8').read()
        rel = os.path.relpath(p, '.').replace(os.sep, '/')
        area = 'Admin' if '/Areas/Admin/' in rel else 'Customer' if '/Areas/Customer/' in rel else 'Member' if '/Areas/Member/' in rel else 'Public'
        # class-level route prefixes, in order of appearance, with the class name
        classes = [(m.start(), m.group(1), m.group(2)) for m in re.finditer(r'\[Route\("([^"]*)"\)\](?:\s*\[[^\]]*\])*\s*public (?:sealed |abstract )*(?:partial )?class (\w+)', s)]
        cls_only = [(m.start(), None, m.group(1)) for m in re.finditer(r'public (?:sealed |abstract )*(?:partial )?class (\w+)\s*:\s*\w*Controller', s)]
        marks = sorted(classes + [c for c in cls_only if not any(abs(c[0] - k[0]) < 400 for k in classes)])
        for m in re.finditer(r'((?:\[[^\]]*\]\s*)+)public (?:async )?(?:Task<)?[\w<>\.\?]+>?\s+(\w+)\(', s):
            attrs, name = m.group(1), m.group(2)
            hm = re.search(r'\[Http(Get|Post|Put|Delete)(?:\("([^"]*)"\))?', attrs)
            if not hm:
                continue
            verb, path = hm.group(1), hm.group(2) or ''
            prefix, cls = '', ''
            for pos, pre, cn in marks:
                if pos < m.start():
                    prefix, cls = (pre or ''), cn
            full = path if path.startswith('/') else ('/' + prefix.strip('/') + ('/' + path if path else '')) if prefix else '/' + path
            full = re.sub(r'\{(\w+)(?::[^}]+)?\??\}', r'{\1}', full).replace('//', '/') or '/'
            flags = ' '.join(x for x in re.findall(r'\[(\w+)', attrs) if x not in ('HttpGet', 'HttpPost', 'HttpPut', 'HttpDelete'))
            routes.append({'area': area, 'verb': verb, 'route': full, 'action': name, 'controller': cls, 'file': rel, 'attrs': flags})
routes.sort(key=lambda r: (r['area'], r['route'], r['verb']))
json.dump(routes, io.open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'routes.json'), 'w', encoding='utf-8'), indent=1)
gets = [r for r in routes if r['verb'] == 'Get']
print('routes', len(routes), 'GET', len(gets), 'POST', len([r for r in routes if r['verb'] == 'Post']))
print(Counter(r['area'] for r in gets))
