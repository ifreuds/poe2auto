# Makes trade-stats.json: what every modifier line of an item is called in a search on the trade site.
# Source: RePoE (https://repoe-fork.github.io/poe2/), run again after a game update:  python tools/make-trade-stats.py
# One line per text, as CraftParser.Normalize writes it: "+#% to fire resistance": "3372524247 efdc"
# A line that means something else on some items has a second entry with the Item Class in front, "boots: #% increased armour":
# armour, shields and weapons have "local" modifiers, which count for the item itself and have ids of their own on the site.
# Flasks, charms, waystones and relics have such entries too, for the lines that only they have.
# Some ids have a choice behind them, "3418580811|25": the site has one filter for each name or size. "@" in a text stands for a
# passive skill, whose number is under "passive: its name": "allocates @" + "passive: ruin" = 2954116742|8483.
#   numbers = the ids, then the kinds the site knows (e explicit, f fractured, d desecrated, c crafted, s sanctum, n enchant), then "-" if a lower number is asked for with a minus.
import json, os, re, struct, urllib.request

SITE = 'https://repoe-fork.github.io/poe2/'
get = lambda name: json.loads(urllib.request.urlopen(SITE + name + '.min.json').read().decode('utf-8'))
KINDS = {'explicit': 'e', 'fractured': 'f', 'desecrated': 'd', 'crafted': 'c'}
here = os.path.dirname(os.path.abspath(__file__))

def plain(s):  # "[Critical|Critical Hit]" -> "Critical Hit"
    return re.sub(r'\[([^\]|]*)\]', r'\1', re.sub(r'\[[^\]|]*\|([^\]]*)\]', r'\1', s))

def norm(s):  # the same as CraftParser.Normalize
    return re.sub(r'\s+', ' ', re.sub(r'\d+(?:\.\d+)?', '#', s)).strip().lower()

def murmur(b, seed):  # MurmurHash2
    m, full, i = 0x5bd1e995, 0xffffffff, 0
    h = seed ^ len(b)
    while len(b) - i >= 4:
        k = struct.unpack_from('<I', b, i)[0] * m & full
        k = (k ^ k >> 24) * m & full
        h = h * m & full ^ k
        i += 4
    if i < len(b): h = (h ^ int.from_bytes(b[i:], 'little')) * m & full
    h = (h ^ h >> 13) * m & full
    return h ^ h >> 15

# The site's id is made from the names of the game's stats. RePoE pairs them by text, so it gives a local stat the id of the global one.
def site_id(stats): return str(murmur(b''.join(struct.pack('<I', murmur(s.encode(), 0xc58f1a7b)) for s in stats), 0x02312233))

out, stats_of = {}, {}
data = get('stat_translations/stat_descriptions')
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
        if '\n' in text:  # two lines of one stat: only uniques have those, and the app reads both lines as one
            if norm(text) not in out: out[norm(text)] = {'ids': list(ids), 'kinds': set(kinds), 'minus': minus}
            continue
        for line in [text]:
            stats_of.setdefault(norm(line), []).append(entry['ids'])
            old = out.setdefault(norm(line), {'ids': [], 'kinds': set(), 'minus': minus})
            old['ids'] += [i for i in ids if i not in old['ids']]
            old['kinds'] |= kinds

# Filters with a choice, like the size of a ring or the name in a timeless jewel.
for t in (t for e in data for t in e.get('trade_stats') or []):
    m = re.match(r'(\w+)\.stat_(\d+\|\d+)$', t['id'])
    if not m or t['type'] not in KINDS: continue
    text = plain(t['text'])
    for line in {norm(text), norm(text.split('\n')[0])}:
        old = out.setdefault(line, {'ids': [m.group(2)], 'kinds': set(), 'minus': False})
        if m.group(2) not in old['ids']: old['ids'].append(m.group(2))
        old['kinds'].add(KINDS[t['type']])

# Lines that name a passive skill. The list has no id for them, but the names of their stats give it.
for stat, kinds in (('local_unique_jewel_disconnected_passives_can_be_allocated_around_keystone_hash', 'e'), ('mod_granted_passive_hash', 'en')):
    entry = next(e for e in data if e['ids'] == [stat])
    out[norm(plain(entry['English'][0]['string']).replace('{0}', '@'))] = {'ids': [site_id([stat])], 'kinds': set(kinds), 'minus': False}
for p in get('passive_skill_trees/Default')['passives'].values():
    if not (p.get('is_notable') or p.get('is_keystone')) or p.get('ascendancy') or not p['name']: continue
    old = out.setdefault('passive: ' + norm(p['name']), {'ids': [], 'kinds': set(), 'minus': False}) # two can have the same name
    old['ids'].append(str(p['hash']))

same = sum(site_id(e['ids']) in {t['id'].split('stat_')[-1] for t in e['trade_stats']} for e in data if e.get('trade_stats'))
print('ids that can be made from the stat names:', same, 'of', sum(1 for e in data if e.get('trade_stats')))
assert same > 2000, 'the site makes its ids in another way now'

# What the modifiers of each item class really are.
bases, mods, classes = get('base_items'), get('mods'), get('item_classes')
gear = json.load(open(os.path.join(here, '..', 'gear-data.json'), encoding='utf-8'))
flasks = {'Life Flasks', 'Mana Flasks', 'Charms'}
wanted = {k['Class'] for k in gear['Kinds']} | flasks
affixes = [m for m in mods.values() if m['domain'] in ('item', 'flask') and m['generation_type'] in ('prefix', 'suffix') and m.get('text')]
real, seen = {}, set()
for b in bases.values():
    name = classes.get(b['item_class'], {}).get('name')
    if name not in wanted or b['domain'] != ('flask' if name in flasks else 'item') or b['release_state'] != 'released': continue
    tags = set(b['tags']) | {t for i in b['implicits'] for t in mods.get(i, {}).get('adds_tags', [])}
    if (name, tuple(sorted(tags))) in seen: continue
    seen.add((name, tuple(sorted(tags))))
    for m in affixes:
        if m['domain'] != b['domain']: continue
        if next((w['weight'] for w in m['spawn_weights'] if w['tag'] in tags), 0) <= 0: continue
        has = {s['id'] for s in m['stats']}
        for line in re.sub(r'\(-?[\d.]+-+-?[\d.]+\)', '#', plain(m['text']).replace('\u2014', '-').replace('\u2013', '-')).split('\n'):
            for ids in stats_of.get(norm(line), []):
                if ids[0] in has: real.setdefault((norm(line), name), set()).add(site_id(ids))
known = {t['id'].split('stat_')[-1] for e in data for t in e.get('trade_stats') or []}
for (line, name), ids in real.items():
    if line not in out: out[name.lower() + ': ' + line] = {'ids': sorted(ids), 'kinds': {'e'}, 'minus': False}; continue
    if ids == set(out[line]['ids']) or '|' in out[line]['ids'][0]: continue
    # an id the list does not know is only right for a local stat
    if any(i not in known and not any('local' in s[0] for s in stats_of[line] if site_id(s) == i) for i in ids): continue
    out[name.lower() + ': ' + line] = dict(out[line], ids=sorted(ids))

# Waystones print a loss as "-8%", the site counts it as a negative number.
for m in mods.values():
    if m['domain'] != 'area' or not m.get('text') or not any(w['weight'] > 0 and w['tag'].startswith(('map_key', 'default')) for w in m['spawn_weights']): continue
    for line in re.sub(r'\(-?[\d.]+-+-?[\d.]+\)', '#', plain(m['text'])).split('\n'):
        t = norm(line)
        if t.startswith('-#') and t not in out and t[1:] in out: out['waystones: ' + t] = dict(out[t[1:]], minus=True)

# Jewels with a radius give their modifiers to the passive skills around them: the id is made of both stats.
added = {'small': 'local_jewel_mod_stats_added_to_small_passives', 'notable': 'local_jewel_mod_stats_added_to_notable_passives'}
assert site_id(['life_regeneration_rate_+%', added['notable']]) == '1185341308' # a known one, for a check
for name, m in mods.items():
    if m['domain'] != 'misc' or 'Radius' not in name or not m.get('text') or '\n' in m['text']: continue
    line, has = norm(re.sub(r'\(-?[\d.]+-+-?[\d.]+\)', '#', plain(m['text']))), {s['id'] for s in m['stats']}
    for ids in stats_of.get(line, []):
        if not set(ids) & has: continue
        for size, stat in added.items():
            out.setdefault(size + ' passive skills in radius also grant ' + line, {'ids': [site_id(ids + [stat])], 'kinds': {'e'}, 'minus': out[line]['minus']})

for name in ('UniqueJewelRadiusGrantStatsFromNonNotables', 'UniqueJewelRadiusAllocatedNonNotablesGrantNothing'):
    out.setdefault(norm(plain(mods[name]['text'])), {'ids': [site_id([s['id'] for s in mods[name]['stats']])], 'kinds': {'e'}, 'minus': False})

# The translation has no id for this one, but its name gives it.
out['charms: #% increased duration'] = {'ids': [site_id(['local_charm_duration_+%'])], 'kinds': {'e'}, 'minus': False}

# Relics of the Trial of the Sekhemas have a list of their own.
for entry in get('stat_translations/sanctum_relic_stat_descriptions'):
    ids = sorted({t['id'].split('stat_')[-1] for t in entry.get('trade_stats') or [] if t['type'] == 'sanctum'})
    if not ids: continue
    for e in entry['English']:
        text = plain(e['string'])
        for i, f in enumerate(e['format']): text = text.replace('{%d}' % i, f if f != 'ignore' else '')
        if '\n' not in text: out.setdefault('relics: ' + norm(text), {'ids': ids, 'kinds': {'s'}, 'minus': any('negate' in h for h in e['index_handlers'])})

rows = ['%s: "%s %s%s"' % (json.dumps(k, ensure_ascii=False), ' '.join(v['ids']), ''.join(c for c in 'efdcsn' if c in v['kinds']), '-' if v['minus'] else '') for k, v in sorted(out.items())]
with open(os.path.join(here, '..', 'trade-stats.json'), 'w', encoding='utf-8', newline='\n') as f:
    f.write('{\n' + ',\n'.join(rows) + '\n}\n')

lines = {l for m in gear['Mods'] for l in m['Text'].split(' / ')}
print(len(rows), 'texts;', 'gear lines without one:', sorted(l for l in lines if norm(l) not in out))
