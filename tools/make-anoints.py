"""Makes anoints.json: the three liquids that anoint an amulet with each passive skill, for the crafting log.

The data is GGG's own export of the passive tree, https://github.com/grindinggear/poe2-skilltree-export (linked on
https://www.pathofexile.com/developer/docs/data). Run it again after a game update, after make-materials.py:
    python3 -I tools/make-anoints.py <data.json of the export> materials.json anoints.json
Each line is a skill and its recipe, "1 6 8" = Currency/DistilledEmotion1, 6 and 8 in this order, "E1" = Currency/EndgameDistilledEmotion1.
Skills that share a name have more than one recipe.
"""
import json, sys

tree, materials = (json.load(open(f, encoding='utf-8')) for f in sys.argv[1:3])
code = {m['Name'].replace(' ', ''): m['Id'].replace('Currency/', '').replace('EndgameDistilledEmotion', 'E').replace('DistilledEmotion', '')
        for m in materials if m['Group'] == 'Emotions' and 'TimeLost' not in m['Id']}
out = {}
for n in tree['nodes'].values():
    if not n.get('recipe'): continue
    recipe = ' '.join(code[r] for r in n['recipe'])  # stops here when a liquid is new
    old = out.setdefault(n['name'], [])
    if recipe not in old: old.append(recipe)
assert len(out) > 900, 'the export has changed'
with open(sys.argv[3], 'w', encoding='utf-8', newline='\n') as f:
    f.write('{\n' + ',\n'.join(json.dumps(k, ensure_ascii=False) + ': ' + json.dumps(out[k]) for k in sorted(out)) + '\n}\n')
print(len(out), 'skills,', sum(len(v) > 1 for v in out.values()), 'with more than one recipe')
