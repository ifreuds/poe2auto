"""Makes gear-library.json: modifier weights, and the modifiers that do not come from Chaos Orbs (essences, desecrated, bloodmarks, ...).

This data is from poe2db (https://poe2db.tw/), CC BY-NC-SA 3.0. The weights there are community estimates, the game files have none.
Run tools/make-gear-data.py first. Save the poe2db page of every gear type as <folder>/<type>.html, with dots for spaces ("Gloves.Str.Dex.html"), then:
    python3 -I tools/make-gear-library.py <folder with the RePoE files> <folder with the pages> gear-data.json gear-library.json
"""
import contextlib, html, io, json, os, re, runpy, sys
from collections import Counter, OrderedDict

here = os.path.dirname(os.path.abspath(__file__))
src, pages, data, out = sys.argv[1:5]
G = json.load(open(data, encoding='utf-8'))
sys.argv = ['make-gear-data.py', src, '-']
with contextlib.redirect_stdout(io.StringIO()): template = runpy.run_path(os.path.join(here, 'make-gear-data.py'))['template']

plain = lambda s: re.sub(r'\s+', ' ', html.unescape(re.sub(r'<[^>]*>', '', re.sub(r'<br\s*/?>', ' / ', html.unescape(str(s)))))).replace('\u2014', '-').replace('\u2013', '-').strip()
norm = lambda s: ' / '.join(sorted(x.strip() for x in re.sub(r'\s+', ' ', s).lower().split(' / ')))


def view(kind):
    f = os.path.join(pages, kind.replace(' ', '.') + '.html')
    h = open(f, encoding='utf-8').read() if os.path.exists(f) else ''
    i = h.find('new ModsView(')
    return json.JSONDecoder().raw_decode(h[i + len('new ModsView('):])[0] if i >= 0 else None


views = OrderedDict((k['Id'], view(k['Id'])) for k in G['Kinds'])
kinds = {k['Id']: k for k in G['Kinds']}

# ---------- weights ----------
published = {}  # type -> (affix, name, level, text) -> weight
for kind, v in views.items():
    d = published[kind] = {}
    for m in (v or {}).get('normal', []):
        w = int(m['DropChance'] or 0)
        if w > 1:  # 1 = no number
            d[('prefix' if m['ModGenerationTypeID'] == '1' else 'suffix', plain(m['Name']), int(m['Level']), norm(plain(m['str'])))] = w
for kind in views:  # a page of one base has the same item class, but not always the numbers
    base = kind.split(' ')[0] + ' ' + ('Normal' if kind.startswith('Crossbow') else 'Any')
    if kind.split(' ')[0] in ('Wand', 'Staff', 'Crossbow') and kind != base:
        published[kind] = {**published[base], **published[kind]}

LIKE = [  # where to borrow a weight, the most similar type first
    (('One-hand sword', 'One-hand axe', 'Claw', 'Flail', 'Dagger', 'Spear', 'One-hand mace'), ['One-hand mace', 'Spear', 'Dagger', 'Two-hand mace', 'Quarterstaff', 'Sceptre', 'Bow', 'Crossbow Normal', 'Talisman']),
    (('Two-hand sword', 'Two-hand axe', 'Two-hand mace', 'Quarterstaff', 'Talisman'), ['Two-hand mace', 'Quarterstaff', 'Talisman', 'One-hand mace', 'Spear', 'Dagger', 'Crossbow Normal', 'Bow']),
    (('Bow', 'Crossbow', 'Trap'), ['Crossbow Normal', 'Bow', 'Spear', 'Quarterstaff', 'Dagger', 'Two-hand mace', 'Talisman']),
    (('Tower shield', 'Targe', 'Crest shield'), ['Buckler', 'Focus', 'Helmet Str', 'Body armour Str']),
    (('Helmet', 'Body armour', 'Gloves', 'Boots'), []),
]


def donors(kind):
    k = kinds[kind]
    l = next((d for t, d in LIKE if k['Type'] in t), [])
    if k['Type'] in ('Tower shield', 'Targe', 'Crest shield'):  # by attribute: Str, Str/Dex, Str/Int
        a = {'Tower shield': 'Str', 'Targe': 'Str Dex', 'Crest shield': 'Str Int'}[k['Type']]
        l = l[:1] + [t + ' ' + a for t in ('Body armour', 'Helmet', 'Gloves', 'Boots')] + l[1:]
    same = [x['Id'] for x in G['Kinds'] if x['Type'] == k['Type']]
    group = [x['Id'] for x in G['Kinds'] if x['Group'] == k['Group']]
    if k['Variant'] == 'Grasping': same = ['Body armour Str Dex', 'Body armour Str Int', 'Body armour Dex Int', 'Body armour Str', 'Body armour Dex', 'Body armour Int', 'Ring']
    r = []
    for x in same + l + group + list(kinds):
        if x != kind and x not in r: r.append(x)
    return r


weights, tell = OrderedDict(), []
for kind, k in kinds.items():
    w, n, frm = OrderedDict(), Counter(), Counter()
    for i in k['Mods']:
        m = G['Mods'][i]
        row = []
        for t in m['Tiers']:
            key = (m['Affix'], t['Name'], t['Level'], norm(t['Text']))
            x = published[kind].get(key, 0)
            if x: n['published'] += 1
            else:
                d = next((d for d in donors(kind) if published[d].get(key)), None)
                if d: x = -published[d][key]; n['estimated'] += 1; frm[d] += 1  # below zero = taken from another type
                else: n['none'] += 1
            row.append(x)
        w[m['Affix'] + ': ' + m['Text']] = row
    weights[kind] = w
    tell.append('%-24s %s %s' % (kind, dict(n), dict(frm.most_common(4))))

# ---------- the other ways ----------
SECTIONS = OrderedDict([
    ('essence', ('Essences', 'Lesser, normal and greater essences turn a magic item into a rare one with this modifier.')),
    ('perfect_essence', ('Perfect essences', 'Takes one random modifier away and adds this one.')),
    ('alloy', ('Alloys', 'Takes one modifier away and adds this one, as a crafted modifier.')),
    ('desecrated', ('Desecrated', 'From bones, revealed at the Well of Souls. The normal modifiers can come too.')),
    ('bloodmark', ('Bloodmarks', 'A bloodvial marks a suffix of your choice. Reforging the item turns the mark into this modifier.')),
    ('rune_mods', ('Rune modifiers', 'Only while this rune is in the item, they join the normal modifiers.')),
    ('breach', ('Breach', 'Otherworldly modifiers come from an Altered Collarbone, the others from the Genesis Tree.')),
    ('corrupted', ('Corrupted', 'From a Vaal Orb, as an enchantment. The item can not be changed after that.')),
    ('corruption_upgrade', ('Orbs of Sacrifice', 'Upgrades the corruption enchantment and takes one random modifier away.')),
    ('Rune', ('Runes', 'For a socket.')), ('SoulCore', ('Soul Cores', 'For a socket.')), ('Idol', ('Idols', 'For a socket.')),
    ('other_socket', ('Other socketables', 'For a socket.')), ('bonded', ('Bonded', 'What a rune or idol adds for a character that has bonded modifiers.'))])
WHERE = dict(berserking='rune_mods', soul='rune_mods', marksman='rune_mods', decay='rune_mods', chronomancy='rune_mods', destruction='rune_mods', breach_otherworldly='breach', breach_minion='breach',
             breach_caster='breach', UniqueRune='Rune', AbyssalEye='other_socket', CongealedMist='other_socket')
order = list(SECTIONS)
extras, index, lists = [], {}, OrderedDict()
for kind, v in views.items():
    if not v: continue
    l = lists[kind] = []
    for key, items in v.items():
        if key not in WHERE and key not in SECTIONS or not isinstance(items, list): continue
        title = plain(v['config'].get(key, {}).get('title', ''))
        for m in items:
            if not isinstance(m, dict) or 'str' not in m: continue
            sec = 'alloy' if m.get('IsAlloy') else WHERE.get(key, key)
            name = {'rune_mods': title, 'corruption_upgrade': title, 'corrupted': 'Vaal Orb', 'breach_otherworldly': 'Otherworldly', 'breach_minion': 'Genesis Tree', 'breach_caster': 'Genesis Tree'}.get(key if key in ('breach_otherworldly', 'breach_minion', 'breach_caster') else sec, plain(m.get('Name', '')))
            a = {'1': 'prefix', '2': 'suffix'}.get(str(m.get('ModGenerationTypeID')), '')
            row = dict(Section=order.index(sec), Affix=a, Name=name, Level=int(m.get('Level') or 1), Text=plain(m['str']))
            j = json.dumps(row)
            if j not in index: index[j] = len(extras); extras.append(row)
            if a: extras[index[j]]['Groups'] = sorted(set(extras[index[j]].get('Groups', []) + (m.get('ModFamilyList') or [])))
            if index[j] not in l: l.append(index[j])
frm = {}
for kind in views:  # types without their own page
    if kind in lists: continue
    t = kinds[kind]['Type']
    like = [t + ' Any'] if t + ' Any' in lists else [x for x in (t + ' Str Dex', t + ' Str Int', t + ' Dex Int') if x in lists]
    lists[kind] = sorted({i for x in like for i in lists[x]})
    frm[kind] = ' and '.join(like)
print('\n'.join(tell))
print(Counter(SECTIONS[order[e['Section']]][0] for e in extras), len(extras), 'borrowed lists', frm)
one = lambda d: '{\n' + ',\n'.join(json.dumps(k) + ': ' + json.dumps(v, ensure_ascii=False) for k, v in d.items()) + '\n}'
open(out, 'w', encoding='utf-8', newline='\n').write('{\n"Credit": %s,\n"Sections": %s,\n"Weights": %s,\n"Extras": [\n%s\n],\n"Lists": %s,\n"Borrowed": %s\n}\n' % (
    json.dumps('Weights and special modifiers: poe2db.tw, CC BY-NC-SA 3.0, community estimates. This file is under the same licence.'),
    json.dumps([dict(Name=a, How=b) for a, b in SECTIONS.values()]), one(weights), ',\n'.join(json.dumps(e, ensure_ascii=False) for e in extras), one(lists), json.dumps(frm)))
