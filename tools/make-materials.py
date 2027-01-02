"""Makes materials.json: everything that can be used up while crafting gear or jewels, for the crafting log.

Only game data from RePoE is used (https://repoe-fork.github.io/poe2/). Get base_items.min.json from there, then:
    python3 -I tools/make-materials.py <base_items.min.json> materials.json <hours of the exchange feed...>
What was never traded in these hours is left out, which also removes PoE1 leftovers. Take about five hours of one day.
Prices are not in here: the app takes them from the exchange feed, which uses the same ids.
"""
import json, re, sys

items = json.load(open(sys.argv[1], encoding='utf-8'))
ROOT = 'Metadata/Items/'
C = 'Currency/Currency'
clean = lambda t: re.sub(r'\s+', ' ', re.sub(r'\[(?:[^\]|]*\|)?([^\]]*)\]', r'\1', t or '')).strip()

# in this order on the page
ORBS = [C + n for n in (
    'AddModToRare', 'AddModToRare2', 'AddModToRare3', 'RemoveMod', 'RerollRare', 'RerollRare2', 'RerollRare3', 'ModValues', 'FractureRare', 'Corrupt', 'HinekorasLock',
    'UpgradeToMagic', 'UpgradeToMagic2', 'UpgradeToMagic3', 'AddModToMagic', 'AddModToMagic2', 'AddModToMagic3', 'UpgradeMagicToRare', 'UpgradeMagicToRare2', 'UpgradeMagicToRare3', 'UpgradeToRare',
    'UpgradeRandomly', 'AddEquipmentSocket', 'Duplicate', 'Identification', 'IncursionDoubleCorrupt', 'IncursionMutateUnique', 'IncursionExtractAllSocketablesCurrency',
    'IncursionMutateCorruptionEnchantArmour', 'IncursionMutateCorruptionEnchantWeapon', 'IncursionMutateCorruptionEnchantJewellery', 'IncursionMutateCorruptionEnchantJewel')]
# what an omen waits for
OMENS = [('OnExalt', [C + 'AddModToRare']), ('OnAnnul', [C + 'RemoveMod']), ('OnChaosMap', None), ('OnChaos', [C + 'RerollRare']),
         ('OnPerfectEssence', [C + 'PerfectEssence', C + 'CorruptedEssence', C + 'Conquerors']), ('OnAbyss', ['Currency/AbyssalBenchTicket']), ('OnDivine', [C + 'ModValues']), ('OnChance', [C + 'UpgradeRandomly']), ('OnRegal', [C + 'UpgradeMagicToRare']), ('OnAlch', [C + 'UpgradeToRare'])]
GROUPS = [('Essences', r'Currency/Currency(Lesser|Greater|Perfect|Corrupted)?Essence\w+|Currency/CurrencyConquerors\w+Essence'),
          ('Bones', r'Currency/AbyssalBenchTicket(?!Waystone)\w+'),
          ('Forgemarks', r'Currency/ConquerorsReforge(?!\w*Quest)\w+'),
          ('Alloys', r'Currency/CurrencyVerisiumAlloy\d+|Currency/CurrencyArcaneFlux\w+'),
          ('Quality', r'Currency/Currency(Jewel|Jewellery)Quality\w+|Currency/Currency(Armour|Weapon|Magic)Quality|Currency/CurrencyIncursion(CasterWeapon|Jewellery|MartialWeapon)Quality|Currency/CurrencyIncursionWeaponOrArmourQualityHigh'),
          ('Emotions', r'Currency/(Endgame)?DistilledEmotion(TimeLost)?\d+'),
          ('Runes', r'SoulCores/\w+')]
STRENGTH = ('Lesser ', 'Greater ', 'Perfect ', 'Ancient ', 'Gnawed ', 'Preserved ')

out, seen = [], set()


def add(i, group, fits=()):
    x = items[ROOT + i]
    out.append({'Id': i, 'Name': x['name'], 'Group': group, 'Does': clean(x['properties'].get('description')), 'With': list(fits), 'Art': re.sub(r'\.dds$', '', x['visual_identity']['dds_file'])})
    seen.add(i)


def usable(x): return x['release_state'] == 'released' and 'DNT' not in x['name']


for i in ORBS:
    add(i, 'Orbs')
short = sorted(k[len(ROOT):] for k, x in items.items() if k.startswith(ROOT) and usable(x))
for part, fits in OMENS:
    for i in sorted((s for s in short if s.startswith('Currency/Omen' + part) and s not in seen), key=lambda s: items[ROOT + s]['name']):
        if fits: add(i, 'Omens', fits)
        else: seen.add(i)
plain = lambda n: next((n[len(s):] for s in STRENGTH if n.startswith(s)), n)
rank = lambda n: {'Lesser': 0, 'Gnawed': 0, 'Preserved': 1, 'Greater': 2, 'Ancient': 3, 'Perfect': 3}.get(n.split(' ')[0], 1)
number = lambda i: int((re.findall(r'\d+$', i) or [0])[0])
for group, rule in GROUPS:
    hits = [i for i in short if i not in seen and re.fullmatch(rule, i) and (group == 'Runes' or clean(items[ROOT + i]['properties'].get('description')))]
    if group in ('Emotions', 'Alloys'): hits.sort(key=lambda i: ('TimeLost' in i, 'Endgame' in i, 'Flux' in i, number(i)))
    else: hits.sort(key=lambda i: (plain(items[ROOT + i]['name']), rank(items[ROOT + i]['name'])))
    for i in hits: add(i, group)

names = [x['Name'] for x in out]
traded = {k[len(ROOT):] for f in sys.argv[3:] for m in json.load(open(f, encoding='utf-8'))['markets'] for k in m['market_id'].split('|')}
print('never traded, left out:', sorted(x['Name'] for x in out if x['Id'] not in traded))
out = [x for x in out if x['Id'] in traded]
if any(names.count(x['Name']) > 1 and sum(y['Name'] == x['Name'] for y in out) > 1 for x in out): raise SystemExit('two materials with one name')
print('traded, not in the list:', sorted(items[ROOT + i]['name'] for i in traded - {x['Id'] for x in out} if items.get(ROOT + i, {}).get('item_class') in ('StackableCurrency', 'Omen', 'SoulCore')))
with open(sys.argv[2], 'w', encoding='utf-8', newline='\n') as f:
    f.write('[\n' + ',\n'.join(json.dumps(x, ensure_ascii=False, separators=(',', ':')) for x in out) + '\n]\n')
from collections import Counter
print(len(out), Counter(x['Group'] for x in out))
