"""Compare NO RETURN host and guest logs at the same authoritative (level serial, clock tick).

python compare_session.py host.log guest.log --players 2 --output checks.json
Use --partial only while tests are running; it never produces an acceptance verdict.
"""
import argparse
import json
import math
import re
from pathlib import Path


class Capture:
    def __init__(self, path):
        self.sync = {}
        self.world = {}
        self.maps = {}
        self.duplicates = set()
        self.ends = []
        self.ident = None
        self.voices = 0
        self.passed = False
        for line in Path(path).read_text(encoding='utf-8-sig', errors='replace').splitlines():
            tokens = line.split()
            if len(tokens) < 2:
                continue
            if tokens[1] == 'SYNC' and len(tokens) >= 8:
                k = int(tokens[2]), int(tokens[3])
                if k in self.sync:
                    self.duplicates.add(k)
                self.sync[k] = (tokens[4], float(tokens[5]), int(tokens[7]), {
                    int(a): (float(b),float(c)) for a,b,c in (v.split(':') for v in tokens[8:])})
            elif tokens[1] == 'WORLD' and len(tokens) >= 7:
                k = int(tokens[2]), int(tokens[3])
                self.world[k] = (tuple(tokens[4:7]), {
                    int(a[1:]): (bag,float(x),float(z),train,status)
                    for a,bag,x,z,train,status in (v.split(':') for v in tokens[7:])})
            elif 'SOAK serial ' in line:
                m = re.search(r'SOAK serial (\d+) biome (\w+) map (\w+)',line)
                if m:
                    self.maps[int(m[1])] = (m[2],m[3])
            elif 'SOAK end seconds ' in line:
                m = re.search(r'SOAK end seconds (\d+) levels (\d+) intervals (\d+) voices (\d+)',line)
                if m:
                    self.ends.append(tuple(map(int,m.groups())))
                    self.voices = self.ends[-1][3]
            elif 'joined as ' in line:
                self.ident = int(line.rsplit(' ',1)[1])
            if 'RESULT PASSED errors 0' in line:
                self.passed = True


def describe(values):
    values = sorted(values)
    if not values:
        return {'n':0, 'p95_m':None, 'max_m':None}
    return {'n':len(values), 'p95_m':round(values[math.ceil(len(values)*.95)-1],3), 'max_m':round(values[-1],3)}


def compare(host, peer, players, age, min_seconds, partial=False):
    shared = sorted((host.sync.keys() & peer.sync.keys()) - (host.duplicates | peer.duplicates))
    full = [k for k in shared if host.sync[k][2] == players and peer.sync[k][2] == players]
    stable = [k for k in full if min(host.sync[k][1], peer.sync[k][1]) >= age]
    unequal = [k for k in stable if host.sync[k][0] != peer.sync[k][0]]
    raw_unequal = [k for k in full if host.sync[k][0] != peer.sync[k][0]]
    set_delta = 0
    creature_error = []
    player_error = []
    world_delta = {'loose':0,'props':0,'water':0,'own_bag':0,'train_or_status':0}
    bags = 0
    checked_world = 0
    for key in stable:
        lh, rh = host.sync[key][3],peer.sync[key][3]
        set_delta += lh.keys() != rh.keys()
        for ident in lh.keys() & rh.keys():
            creature_error.append(math.dist(lh[ident],rh[ident]))
        if key not in host.world or key not in peer.world:
            continue
        checked_world += 1
        (ls,lp),(rs,rp) = host.world[key],peer.world[key]
        for i,group in enumerate(('loose','props','water')):
            world_delta[group] += ls[i] != rs[i]
        for ident in lp.keys() & rp.keys():
            a,b = lp[ident],rp[ident]
            player_error.append(math.dist(a[1:3], b[1:3]))
            if ident == peer.ident and '-' not in (a[0], b[0]):
                bags += 1
                world_delta['own_bag'] += a[0] != b[0]
            world_delta['train_or_status'] += a[3:] != b[3:]
    all_serials = sorted(host.maps.keys() | peer.maps.keys())
    map_delta = [s for s in all_serials if host.maps.get(s) != peer.maps.get(s)]
    complete = bool(host.passed and peer.passed and host.ends and peer.ends and host.ends[-1][0] >= min_seconds and peer.ends[-1][0] >= min_seconds)
    valid = bool(complete and len(stable) and checked_world and bags and len(all_serials)>0 and not map_delta and not unequal and not any(world_delta.values()) and host.voices and peer.voices)
    return {'verdict': 'PARTIAL' if partial else ('PASS' if valid else 'REVIEW'),
            'local_peer':peer.ident, 'maps': {str(s):host.maps.get(s) for s in all_serials},'map_mismatch_serials':map_delta,
            'common':len(shared),'full_player_ticks':len(full),'stable_ticks':len(stable), 'min_state_age_s':age,
            'entity_mismatch_all_full_ticks':len(raw_unequal), 'entity_mismatch_stable':unequal,
            'world_samples':checked_world,'own_inventory_samples':bags,'world_mismatches':world_delta,
            'creature_id_set_differences':set_delta,'common_creature_distance':describe(creature_error),
            'common_player_distance':describe(player_error),'host_summary':host.ends,'peer_summary':peer.ends,
            'host_result_passed':host.passed,'peer_result_passed':peer.passed}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('host',type=Path)
    parser.add_argument('guests',type=Path,nargs='+')
    parser.add_argument('--players',type=int,required=True)
    parser.add_argument('--min-seconds',type=int,default=60)
    parser.add_argument('--stable',type=float,default=.6)
    parser.add_argument('--partial',action='store_true')
    parser.add_argument('--output',type=Path)
    args = parser.parse_args()
    base = Capture(args.host)
    detail = {f.name:compare(base,Capture(f),args.players,args.stable,args.min_seconds,args.partial) for f in args.guests}
    raw = json.dumps(detail,ensure_ascii=False,indent=2)+'\n'
    if args.output:
        args.output.write_text(raw,encoding='utf8')
    else:
        print(raw)
    return 0 if args.partial or all(r['verdict']=='PASS' for r in detail.values()) else 1


if __name__=='__main__':
    raise SystemExit(main())
