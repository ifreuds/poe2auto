#!/usr/bin/env python3
"""Makes market.json.gz, the price list that the app downloads. Runs every hour, see .github/workflows/market.yml.

Exchange prices and their 7 days come from GGG's public currency exchange history
(https://www.pathofexile.com/developer/docs/reference), names and pictures from RePoE.
Uniques and tablets come from poe.ninja (https://poe.ninja/docs/api). Its docs ask shared
apps to go through their own server, so only this script talks to it, once an hour.

usage: make-market.py <output file> [cache folder]
"""
import base64, collections, concurrent.futures, functools, gzip, json, os, sys, time, urllib.error, urllib.parse, urllib.request

UA = 'AutoCraft'
STEP, POINTS = 6, 29            # one point per 6 hours, 7 days
WINDOW = 3                      # each point is the average of 3 hours, because a busy hour leaves some items out
MIN_ITEMS = 10                  # a league with fewer traded items has no list
ITEMS = 'Metadata/Items/'
DIVINE, EXALTED, CHAOS = (ITEMS + 'Currency/' + x for x in ('CurrencyModValues', 'CurrencyAddModToRare', 'CurrencyRerollRare'))
NINJA = 'https://poe.ninja/poe2/api/economy/'
STASH = [('UniqueWeapons', 'Uniques', 'Weapons'), ('UniqueArmours', 'Uniques', 'Armour'), ('UniqueAccessories', 'Uniques', 'Jewellery'), ('UniqueJewels', 'Uniques', 'Jewels'),
         ('UniqueFlasks', 'Uniques', 'Flasks'), ('UniqueCharms', 'Uniques', 'Charms'), ('UniqueSanctumRelics', 'Uniques', 'Relics'), ('UniqueTablets', 'Uniques', 'Tablets'), ('PrecursorTablets', 'Tablets', '')]


def get(url):
    for wait in (3, 10, None):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers={'User-Agent': UA, 'Accept-Encoding': 'gzip'}), timeout=60) as r:
                data = r.read()
                return json.loads(gzip.decompress(data) if r.headers.get('Content-Encoding') == 'gzip' else data)
        except urllib.error.HTTPError as e:
            if e.code < 500 or wait is None: raise
        except (OSError, ValueError):
            if wait is None: raise
        time.sleep(wait)


@functools.lru_cache(maxsize=None)
def hour(stamp, cache):
    """The trades of one closed hour: league -> {(what, for): [units, paid]}. Closed hours never change, so they are kept."""
    file = os.path.join(cache, '%d.gz' % stamp) if cache else None
    if file and os.path.exists(file):
        rows = json.loads(gzip.decompress(open(file, 'rb').read()))
    else:
        d = get('https://web.poecdn.com/api/currency-exchange/poe2/%d' % stamp)
        rows = []
        for m in d['markets']:
            v = m['volume_traded']
            if len(v) == 2 and all(x > 0 for x in v.values()):
                (a, x), (b, y) = v.items()
                rows.append([m['league'], a, b, x, y])
        if d['next_change_id'] <= stamp: rows = []  # not closed yet
        elif file:
            with open(file, 'wb') as f: f.write(gzip.compress(json.dumps(rows, separators=(',', ':')).encode(), 6, mtime=0))
    out = collections.defaultdict(dict)
    for league, a, b, x, y in rows:
        out[league][a, b] = [x, y]
        out[league][b, a] = [y, x]
    return out


def merge(hours, league):
    v = collections.defaultdict(lambda: [0, 0])
    for h in hours:
        for k, (x, y) in h.get(league, {}).items():
            v[k][0] += x
            v[k][1] += y
    return v


def prices(v):
    """Price of everything in Divine Orbs, the value traded, and how many Chaos and Exalted Orbs one Divine Orb costs."""
    per = lambda what: v[what, DIVINE][0] / v[what, DIVINE][1] if (what, DIVINE) in v else 0
    chaos, exalted = per(CHAOS), per(EXALTED)
    if not chaos or not exalted: return None
    worth = {DIVINE: 1, CHAOS: 1 / chaos, EXALTED: 1 / exalted}
    price, best, traded = {}, {}, collections.Counter()
    for (what, coin), (units, paid) in v.items():
        if coin not in worth: continue
        value = paid * worth[coin]
        traded[what] += value
        if value > best.get(what, 0):  # the coin most of the trade is done in, so one odd trade does not decide
            best[what], price[what] = value, paid / units * worth[coin]
    price.update(worth)
    return price, traded, chaos, exalted


def kind(key, base):
    c, name = base['item_class'], base['name']
    if c == 'SoulCore': return 'Idols' if 'Idol' in name or 'Talisman' in key else 'Soul cores' if 'Soul Core' in name else 'Runes'
    if c == 'Omen': return 'Fragments' if name.endswith("'s Saga") else 'Omens'
    if c == 'Support Skill Gem' or 'Uncut' in c: return 'Gems'
    if c in ('VaultKey', 'PinnacleKeyStackable', 'MapFragment', 'Breachstone', 'AtlasCurrency') or 'Logbook' in c: return 'Fragments'
    if 'Essence' in name: return 'Essences'
    if name.startswith(('Preserved ', 'Gnawed ', 'Ancient ', 'Altered ')) and name.split()[-1] in ('Rib', 'Collarbone', 'Jawbone', 'Cranium', 'Vertebrae'): return 'Bones'
    if 'Liquid ' in name and name.split()[-1] in EMOTIONS: return 'Emotions'
    return 'Currency'


EMOTIONS = ('Ire', 'Guilt', 'Greed', 'Paranoia', 'Envy', 'Disgust', 'Despair', 'Fear', 'Suffering', 'Isolation', 'Contempt', 'Melancholy', 'Ferocity')
short = lambda x: None if x is None else float('%.4g' % x)


def art(url):
    """The place of a picture in the game files, out of a link to GGG's image server."""
    try:
        part = url.split('/image/')[1].split('/')[0]
        return 'Art/' + json.loads(base64.urlsafe_b64decode(part + '=' * (-len(part) % 4)))[2]['f']
    except (IndexError, KeyError, ValueError):
        return ''


def stash(league):
    for type_, group, sub in STASH:
        try: d = get(NINJA + 'stash/current/item/overview?' + urllib.parse.urlencode({'league': league, 'type': type_}))
        except (OSError, ValueError) as e:
            print('  poe.ninja', type_, e)
            continue
        time.sleep(1)
        if not d.get('lines'): continue  # nothing listed in this league
        if d.get('core', {}).get('primary') != 'divine':
            print('  poe.ninja', type_, 'does not count in Divine Orbs any more, left out')
            continue
        for l in d['lines']:
            p = l.get('primaryValue') or 0
            if p <= 0: continue
            days = [x for x in (l.get('sparkLine') or {}).get('data') or [] if x is not None]
            s = [short(p * (100 + x) / (100 + days[-1])) if 100 + x > 0 else None for x in days] if len(days) > 1 and days[-1] > -100 else []
            tablet = group == 'Tablets'
            yield {'Id': 'ninja/' + l['itemId'], 'Name': l['name'], 'Base': l.get('variant', '') if tablet else l.get('baseType', ''), 'Kind': group, 'Sub': sub, 'Art': art(l.get('icon', '')),
                   'Price': short(p), 'Traded': 0, 'Listed': l.get('listingCount', 0), 'Days': s or [short(p)]}


def main():
    out, cache = sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else None
    if cache: os.makedirs(cache, exist_ok=True)
    base = get('https://repoe-fork.github.io/poe2/base_items.min.json')
    last = int(time.time()) // 3600 * 3600 - 3600
    while not hour(last, cache):  # the newest hour may not be out yet
        last -= 3600
        if last < time.time() - 12 * 3600: raise SystemExit('the exchange feed has no new hours')
    with concurrent.futures.ThreadPoolExecutor(4) as pool:  # only the first run has much to get
        back = list(pool.map(lambda i: hour(last - i * 3600, cache), range(STEP * (POINTS - 1) + WINDOW)))
    day = back[:24]
    points = [back[i:i + WINDOW] for i in range(STEP * (POINTS - 1), -1, -STEP)]
    try: known = [l['id'] for l in get(NINJA + 'leagues')]
    except (OSError, ValueError): known = None
    leagues = []
    for league in sorted({l for h in day for l in h}):
        if known is not None and league not in known or known is None and '(PL' in league: continue
        now, whole = prices(merge(points[-1], league)), prices(merge(day, league))
        if not whole: continue
        now = now or whole
        series = [prices(merge(p, league)) for p in points[:-1]] + [now]
        items = []
        for k, traded in whole[1].items():
            if k not in base: continue
            p = now[0].get(k) or whole[0][k]  # no trades in the newest hours: the last day
            b = base[k]
            items.append({'Id': k[len(ITEMS):], 'Name': b['name'], 'Base': '', 'Kind': kind(k, b), 'Sub': '', 'Art': b['visual_identity']['dds_file'][:-4],
                          'Price': short(p), 'Traded': short(traded), 'Listed': 0, 'Days': [short(s[0].get(k)) if s else None for s in series[:-1]] + [short(p)]})
        if len(items) < MIN_ITEMS: continue
        n = len(items)
        if known: items += stash(league)
        leagues.append({'Name': league, 'Traded': short(sum(whole[1].values())), 'Chaos': [short(s[2]) if s else None for s in series], 'Exalted': [short(s[3]) if s else None for s in series], 'Items': items})
        print('%s: %d from the exchange, %d from poe.ninja' % (league, n, len(items) - n))
    if not leagues: raise SystemExit('no prices')
    leagues.sort(key=lambda l: -l['Traded'])
    data = json.dumps({'Format': 1, 'Time': last + 3600, 'Leagues': leagues}, separators=(',', ':'), ensure_ascii=False).encode()
    with open(out, 'wb') as f: f.write(gzip.compress(data, 9, mtime=0))
    print('%d KB, %d KB unpacked' % (os.path.getsize(out) // 1024, len(data) // 1024))
    if cache:
        for f in os.listdir(cache):
            if int(f.split('.')[0]) < last - 8 * 24 * 3600: os.remove(os.path.join(cache, f))


if __name__ == '__main__': main()
