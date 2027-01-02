"""Adds the game's own tags ("Life", "Attack", ...) to the modifiers in gear-data.json and gear-library.json.

Tags are game data from RePoE. Get mods.min.json from https://repoe-fork.github.io/poe2/, then run this after
make-gear-data.py or make-gear-library.py:
    python3 -I tools/add-tags.py mods.min.json gear-data.json gear-library.json
"""
import json, re, sys
from collections import Counter

# tag in the game data, name in the app, in the order they are shown
SHOWN = [('life', 'Life'), ('mana', 'Mana'), ('armour', 'Armour'), ('evasion', 'Evasion'), ('energy_shield', 'Energy Shield'), ('runic_ward', 'Runic Ward'), ('block', 'Block'),
         ('attribute', 'Attribute'), ('damage', 'Damage'), ('physical', 'Physical'), ('elemental', 'Elemental'), ('fire', 'Fire'), ('cold', 'Cold'), ('lightning', 'Lightning'), ('chaos', 'Chaos'),
         ('resistance', 'Resistance'), ('attack', 'Attack'), ('caster', 'Caster'), ('minion', 'Minion'), ('gem', 'Gem'), ('speed', 'Speed'), ('critical', 'Critical'), ('ailment', 'Ailment'), ('curse', 'Curse'), ('aura', 'Aura')]
clean = lambda t: re.sub(r'\[(?:[^\]|]*\|)?([^\]]*)\]', r'\1', t or '').replace('\u2014', '-').replace('\u2013', '-').replace('\n', ' / ')
template = lambda t: re.sub(r'\d+(\.\d+)?', '#', re.sub(r'\(-?[\d.]+--?[\d.]+\)', '#', t))
key = lambda t: ' / '.join(sorted(template(t).lower().replace('+', '').split(' / ')))

mods = json.load(open(sys.argv[1], encoding='utf-8'))
exact, loose = {}, {}
for m in mods.values():
    if not m.get('text'): continue
    t, tags = clean(m['text']), tuple(n for g, n in SHOWN if g in m.get('implicit_tags', []))
    if m['domain'] == 'item' and m['generation_type'] in ('prefix', 'suffix'):
        exact.setdefault((m['generation_type'], tuple(m['groups']), template(t)), Counter())[tags] += 1
    loose.setdefault(key(t), Counter())[tags] += 1


def save(path, data, lists):
    line = lambda l: '[\n' + ',\n'.join(json.dumps(x, ensure_ascii=False) for x in l) + '\n]'
    parts = ['%s: %s' % (json.dumps(k), line(v) if k in lists else json.dumps(v, ensure_ascii=False)) for k, v in data.items()]
    open(path, 'w', encoding='utf-8', newline='\n').write('{\n' + ',\n'.join(parts) + '\n}\n')


gear = json.load(open(sys.argv[2], encoding='utf-8'))
for m in gear['Mods']:
    c = exact.get((m['Affix'], tuple(m['Groups']), m['Text']))
    if c is None: raise SystemExit('not in the game data: ' + m['Text'])
    if len(c) > 1: print('several tag lists, the most common one counts:', m['Text'], dict(c))
    m['Tags'] = list(c.most_common(1)[0][0])
save(sys.argv[2], gear, ('Kinds', 'Mods', 'Bases'))

lib = json.load(open(sys.argv[3], encoding='utf-8'))
none = Counter()
for e in lib['Extras']:
    c = loose.get(key(e['Text']))
    e.pop('Tags', None)
    tags = [] if c is None else list(max(c, key=lambda t: (c[t], len(t))))
    if tags: e['Tags'] = tags
    if c is None: none[lib['Sections'][e['Section']]['Name']] += 1
save(sys.argv[3], lib, ('Extras',))
total = Counter(lib['Sections'][e['Section']]['Name'] for e in lib['Extras'])
print('without a match in the game data:', {n: '%d of %d' % (k, total[n]) for n, k in none.items()})
