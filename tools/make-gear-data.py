"""Makes gear-data.json: every gear type with its bases and its prefixes and suffixes.

Only game data from RePoE is used (https://repoe-fork.github.io/poe2/), no weights and no poe2db data.
Get base_items.min.json, mods.min.json and item_classes.min.json from there, then:
    python3 -I tools/make-gear-data.py <folder with the three files> gear-data.json [old jewel-mods.json to compare]
"""
import json, os, re, sys
from collections import Counter, OrderedDict

src, out = sys.argv[1], sys.argv[2]


def load(name):
    for n in (name + '.min.json', name + '.json'):
        if os.path.exists(os.path.join(src, n)):
            return json.load(open(os.path.join(src, n), encoding='utf-8'))
    raise SystemExit('missing ' + name)


bases, mods, classes = load('base_items'), load('mods'), load('item_classes')

# RePoE class, name on the page, group on the page
TYPES = [
    ('Amulet', 'Amulet', 'Jewellery'), ('Ring', 'Ring', 'Jewellery'), ('Belt', 'Belt', 'Jewellery'),
    ('Helmet', 'Helmet', 'Armour'), ('Body Armour', 'Body armour', 'Armour'), ('Gloves', 'Gloves', 'Armour'), ('Boots', 'Boots', 'Armour'),
    ('TowerShield', 'Tower shield', 'Off-hand'), ('Targe', 'Targe', 'Off-hand'), ('CrestShield', 'Crest shield', 'Off-hand'),
    ('Buckler', 'Buckler', 'Off-hand'), ('Focus', 'Focus', 'Off-hand'), ('Quiver', 'Quiver', 'Off-hand'),
    ('One Hand Mace', 'One-hand mace', 'One-handed'), ('One Hand Sword', 'One-hand sword', 'One-handed'), ('One Hand Axe', 'One-hand axe', 'One-handed'),
    ('Spear', 'Spear', 'One-handed'), ('Dagger', 'Dagger', 'One-handed'), ('Claw', 'Claw', 'One-handed'), ('Flail', 'Flail', 'One-handed'),
    ('Wand', 'Wand', 'One-handed'), ('Sceptre', 'Sceptre', 'One-handed'), ('TrapTool', 'Trap', 'Two-handed'),
    ('Two Hand Mace', 'Two-hand mace', 'Two-handed'), ('Two Hand Sword', 'Two-hand sword', 'Two-handed'), ('Two Hand Axe', 'Two-hand axe', 'Two-handed'),
    ('Warstaff', 'Quarterstaff', 'Two-handed'), ('Bow', 'Bow', 'Two-handed'), ('Crossbow', 'Crossbow', 'Two-handed'), ('Staff', 'Staff', 'Two-handed'), ('Talisman', 'Talisman', 'Two-handed'),
]
ATTR = OrderedDict([('str_armour', 'Str'), ('dex_armour', 'Dex'), ('int_armour', 'Int'), ('str_dex_armour', 'Str Dex'), ('str_int_armour', 'Str Int'), ('dex_int_armour', 'Dex Int'), ('str_dex_int_armour', 'Str Dex Int')])
ELEMENT = OrderedDict([(e + '_implicit_skill', e.capitalize()) for e in ('fire', 'cold', 'lightning', 'physical', 'chaos')])  # wands and staves that take spells of one kind only
SKIP = ('Energy Blade', 'Golden Blade')  # made by a skill, or not a real item. Armour and shields without an attribute are left out too.
SPLIT = ('Helmet', 'Body Armour', 'Gloves', 'Boots')  # one kind per attribute

clean = lambda t: re.sub(r'\[(?:[^\]|]*\|)?([^\]]*)\]', r'\1', t or '').replace('\u2014', '-').replace('\u2013', '-').replace('\n', ' / ')
template = lambda t: re.sub(r'\d+(\.\d+)?', '#', re.sub(r'\(-?[\d.]+--?[\d.]+\)', '#', t))
pool_of = [(i, m) for i, m in mods.items() if m['domain'] == 'item' and m['generation_type'] in ('prefix', 'suffix')]


def pool(tags):
    r = []
    for i, m in pool_of:  # the first tag that fits decides
        w = next((w['weight'] for w in m['spawn_weights'] if w['tag'] in tags), 0)
        if w > 0:
            r.append(i)
    return tuple(r)


def families(ids):
    fam = OrderedDict()
    for i in ids:
        m = mods[i]
        t = clean(m['text'])
        fam.setdefault((m['generation_type'], tuple(m['groups']), template(t)), []).append(dict(Name=m['name'], Level=m['required_level'], Text=t))
    r = []
    for (affix, group, text), tiers in fam.items():
        tiers.sort(key=lambda x: -x['Level'])
        r.append(dict(Affix=affix, Text=text, Groups=list(group), Tiers=tiers))
    return r


def stats(p):
    r = []
    one = lambda v: str(v['min']) if v['min'] == v['max'] else '%s-%s' % (v['min'], v['max'])
    for key, name in (('armour', 'Armour'), ('evasion', 'Evasion'), ('energy_shield', 'Energy Shield'), ('ward', 'Runic Ward')):
        if p.get(key):
            r.append('%s %s' % (name, one(p[key])))
    if p.get('block'): r.append('Block %s%%' % p['block'])
    if p.get('physical_damage_max'): r.append('Physical %s-%s' % (p['physical_damage_min'], p['physical_damage_max']))
    if p.get('critical_strike_chance') and p.get('physical_damage_max'): r.append('Crit %g%%' % (p['critical_strike_chance'] / 100))
    if p.get('attack_time') and p.get('physical_damage_max'): r.append('%.2f attacks per second' % (1000 / p['attack_time']))
    return ', '.join(r)


all_mods, index, kinds, rows, problems = [], {}, [], [], []
for cls, name, group in TYPES:
    found = OrderedDict()
    for path, b in bases.items():
        if b['item_class'] != cls or b['domain'] != 'item' or b['release_state'] != 'released' or not b['name']:
            continue
        tags = set(b['tags'])
        attr = next((n for t, n in ATTR.items() if t in tags), '')
        if b['name'] in SKIP or 'UNUSED' in b['name'] or not attr and 'armour' in tags:
            print('left out:', cls, b['name'])
            continue
        extra = {t for i in b['implicits'] for t in mods.get(i, {}).get('adds_tags', [])}  # Grasping Mail: 'Can roll Ring Modifiers'
        if 'ring' in extra and cls in SPLIT:
            attr = 'Grasping'
        tags |= extra
        if cls not in SPLIT:
            attr = next((n for t, n in ELEMENT.items() if t in tags), 'Cannon' if 'cannon' in tags else 'Any') if cls in ('Wand', 'Staff', 'Crossbow') else ''
        l = found.setdefault((attr, pool(tags)), [])
        if all(x['name'] != b['name'] for x in l):
            l.append(b)
    if not found:
        raise SystemExit('no bases for ' + cls)
    order = ['', 'Any', 'Cannon'] + list(ATTR.values()) + ['Grasping'] + list(ELEMENT.values())
    assert len({a for a, _ in found}) == len(found), cls + ': one variant with two modifier lists'
    if cls == 'Crossbow': found = OrderedDict(((('Normal' if a == 'Any' else a), i), l) for (a, i), l in found.items())
    for (attr, ids), l in sorted(found.items(), key=lambda x: order.index(x[0][0].replace('Normal', 'Any'))):
        k = dict(Id=(name + ' ' + attr).strip(), Type=name, Variant=attr, Group=group, Class=classes[cls]['name'], Mods=[])
        fams = families(ids)
        for f in fams:
            key = json.dumps(f)
            if key not in index:
                index[key] = len(all_mods)
                all_mods.append(f)
            k['Mods'].append(index[key])
            names = [t['Name'] for t in f['Tiers']]
            if len({t['Level'] for t in f['Tiers']}) != len(names): problems.append((k['Id'], 'same level twice', f['Text'], [(t['Level'], t['Text']) for t in f['Tiers']]))
            if len(set(names)) != len(names): problems.append((k['Id'], 'same name twice', f['Text'], names))
        twice = [t for t, n in Counter((f['Affix'], f['Text']) for f in fams).items() if n > 1]
        if twice: problems.append((k['Id'], 'text twice', twice))
        kinds.append(k)
        for b in l:
            q = b.get('requirements') or {}
            imp = ' / '.join(clean(mods[i]['text']) for i in b['implicits'] if mods.get(i, {}).get('text'))
            row = dict(Name=b['name'], Kind=k['Id'], Level=q.get('level') or b['drop_level'], Str=q.get('strength', 0), Dex=q.get('dexterity', 0), Int=q.get('intelligence', 0),
                             Stats=stats(b['properties']), Implicit=imp, Art=re.sub(r'\.dds$', '', b['visual_identity']['dds_file']))
            rows.append({x: v for x, v in row.items() if v})
if __name__ == '__main__':
    for k in kinds:
        n = Counter(all_mods[i]['Affix'] for i in k['Mods'])
        print('%-24s class %-18s %3d bases %3d prefixes %3d suffixes' % (k['Id'], k['Class'], sum(r['Kind'] == k['Id'] for r in rows), n['prefix'], n['suffix']))
    for p in problems: print('PROBLEM', p)
    where = {}
    for r in rows: where.setdefault(r['Name'], set()).add(r['Kind'])
    print('names in two kinds:', {n: s for n, s in where.items() if len(s) > 1}, 'double rows:', len(rows) - len({(r['Name'], r['Kind']) for r in rows}))
    print(len(all_mods), 'modifiers', len(rows), 'bases', len({r['Art'] for r in rows}), 'pictures')
    line = lambda l: '[\n' + ',\n'.join(json.dumps(x, ensure_ascii=False) for x in l) + '\n]'
    open(out, 'w', encoding='utf-8', newline='\n').write('{\n"Kinds": %s,\n"Mods": %s,\n"Bases": %s\n}\n' % (line(kinds), line(all_mods), line(rows)))
    if len(sys.argv) > 3:
        old = json.load(open(sys.argv[3], encoding='utf-8'))
        for kind in ('Amulet', 'Ring', 'Belt'):
            a = [json.dumps({x: o[x] for x in ('Affix', 'Text', 'Tiers')}, sort_keys=True) for o in old if o['Kind'] == kind]
            b = [json.dumps(all_mods[i], sort_keys=True) for k in kinds if k['Id'] == kind for i in k['Mods']]
            print(kind, 'same as before:', sorted(a) == sorted(b))
