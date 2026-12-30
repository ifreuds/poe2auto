# Makes trade-stats.json: what every modifier line of an item is called in a search on the trade site.
# Source: RePoE (https://repoe-fork.github.io/poe2/), run again after a game update:  python tools/make-trade-stats.py
# One line per text, as CraftParser.Normalize writes it: "+#% to fire resistance": "3372524247 efdc"
#   numbers = the ids, then the kinds the site knows (e explicit, f fractured, d desecrated, c crafted), then "-" if a lower number is asked for with a minus.
import json, os, re, urllib.request

URL = 'https://repoe-fork.github.io/poe2/stat_translations/stat_descriptions.min.json'
KINDS = {'explicit': 'e', 'fractured': 'f', 'desecrated': 'd', 'crafted': 'c'}
here = os.path.dirname(os.path.abspath(__file__))

def plain(s):  # "[Critical|Critical Hit]" -> "Critical Hit"
    return re.sub(r'\[([^\]|]*)\]', r'\1', re.sub(r'\[[^\]|]*\|([^\]]*)\]', r'\1', s))

def norm(s):  # the same as CraftParser.Normalize
    return re.sub(r'\s+', ' ', re.sub(r'\d+(?:\.\d+)?', '#', s)).strip().lower()

out = {}
data = json.loads(urllib.request.urlopen(URL).read().decode('utf-8'))
for entry in data:
    ids, kinds = [], set()
    for t in entry.get('trade_stats') or []:
        m = re.match(r'(\w+)\.stat_(\d+)$', t['id'])
        if m and t['type'] in KINDS:
            if m.group(2) not in ids: ids.append(m.group(2))
            kinds.add(KINDS[t['type']])
    if not ids: continue
    first = None
    for e in entry['English']:
        text = plain(e['string'])
        for i, f in enumerate(e['format']):
            text = text.replace('{%d}' % i, f if f != 'ignore' else '')
        minus = any('negate' in h for h in e['index_handlers'])
        for line in text.split('\n'):
            if '\n' in text: continue  # two lines of one stat: not something gear has
            old = out.setdefault(norm(line), {'ids': [], 'kinds': set(), 'minus': minus})
            old['ids'] += [i for i in ids if i not in old['ids']]
            old['kinds'] |= kinds

rows = ['%s: "%s %s%s"' % (json.dumps(k, ensure_ascii=False), ' '.join(v['ids']), ''.join(c for c in 'efdc' if c in v['kinds']), '-' if v['minus'] else '') for k, v in sorted(out.items())]
with open(os.path.join(here, '..', 'trade-stats.json'), 'w', encoding='utf-8', newline='\n') as f:
    f.write('{\n' + ',\n'.join(rows) + '\n}\n')

gear = json.load(open(os.path.join(here, '..', 'gear-data.json'), encoding='utf-8'))
lines = {l for m in gear['Mods'] for l in m['Text'].split(' / ')}
print(len(rows), 'texts;', 'gear lines without one:', sorted(l for l in lines if norm(l) not in out))
