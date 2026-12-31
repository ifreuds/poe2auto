"""Estimates weights that nobody has published, in gear-library.json. Run it after tools/make-gear-library.py:
    python3 -I tools/fill-weights.py gear-data.json gear-library.json

poe2db writes 1 where it has no number, the library has 0 there. An estimate is written below zero, the app shows it with a "~". Two ways, both only with numbers of this file:
1. The same modifier on another item type, its tier with the same name (the numbers it rolls may differ).
2. A sibling: a modifier of the same group on the same type with the same item levels, such as "Level of all Melee Skills" for "Level of all Trap Skills".
What has neither stays 0, "no data" in the app.
"""
import json, re, sys
from collections import Counter

data, lib = sys.argv[1:3]
G = json.load(open(data, encoding='utf-8'))
text = open(lib, encoding='utf-8').read()
W = json.loads(text)['Weights']
key = lambda m: m['Affix'] + ': ' + m['Text']
low = lambda m: (m['Affix'], m['Text'].lower())
real = {}  # (modifier, name of the tier) -> weights that somebody published
for k in G['Kinds']:
    for i in k['Mods']:
        m = G['Mods'][i]
        for t, w in zip(m['Tiers'], W[k['Id']][key(m)]):
            if w > 0 and t['Name']: real.setdefault((low(m), t['Name']), []).append(w)
common = lambda l: Counter(l).most_common(1)[0][0]

changed = Counter()
for k in G['Kinds']:
    mods, w = [G['Mods'][i] for i in k['Mods']], W[k['Id']]
    before = {a: list(b) for a, b in w.items()}
    for m in mods:
        row = w[key(m)]
        if 0 not in row: continue
        for n, t in enumerate(m['Tiers']):
            if row[n] == 0 and (low(m), t['Name']) in real: row[n] = -common(real[low(m), t['Name']])
        if 0 in row:
            shape = [t['Level'] for t in m['Tiers']]
            twins = [before[key(x)] for x in mods if x is not m and x['Affix'] == m['Affix'] and set(x['Groups']) & set(m['Groups']) and [t['Level'] for t in x['Tiers']] == shape and 0 not in before[key(x)]]
            if twins: row[:] = [r or -abs(common([x[n] for x in twins])) for n, r in enumerate(row)]
        if row != before[key(m)]:
            changed[key(m)] += 1
            print('%-22s %-60s %s -> %s' % (k['Id'], key(m), before[key(m)], row))
print(sum(changed.values()), 'filled,', sum(0 in r for k in W.values() for r in k.values()), 'still without a number')
at = text.index('"Weights": ') + len('"Weights": ')
end = json.JSONDecoder().raw_decode(text, at)[1]
open(lib, 'w', encoding='utf-8', newline='\n').write(text[:at] + json.dumps(W, ensure_ascii=False) + text[end:])
