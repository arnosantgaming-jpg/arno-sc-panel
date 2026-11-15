"""Writes src/Panel/Binds/defaults.tsv: every action in Star Citizen's default profile with its
default keyboard key, one "map<TAB>action<TAB>key" line each. The panel uses it to warn when a key
is already taken. Run it again after a game patch:

    python3 -I tools/defaults.py ".../StarCitizen/LIVE/Data.p4k"

Data.p4k is a zip64 whose entries use zstd; defaultProfile.xml inside it is CryXmlB binary XML.
Needs Python 3.14 or newer, for compression.zstd."""
import os, struct, sys
from compression import zstd

WANT = 'Data\\Libs\\Config\\defaultProfile.xml'


def extract(path, want):
    f = open(path, 'rb')
    f.seek(0, 2); size = f.tell()
    f.seek(size - 65536 - 22); tail = f.read()
    i = tail.rfind(b'PK\x06\x06')
    cd_size, cd_off = struct.unpack_from('<QQ', tail, i + 40)
    f.seek(cd_off); cd = f.read(cd_size); p = 0
    while p < len(cd) and cd[p:p + 4] == b'PK\x01\x02':
        method, = struct.unpack_from('<H', cd, p + 10)
        csize, usize = struct.unpack_from('<II', cd, p + 20)
        nlen, xlen, clen = struct.unpack_from('<HHH', cd, p + 28)
        loff, = struct.unpack_from('<I', cd, p + 42)
        name = cd[p + 46:p + 46 + nlen].decode('utf-8', 'replace')
        if name.lower() == want.lower():
            extra = cd[p + 46 + nlen:p + 46 + nlen + xlen]; q = 0
            while q + 4 <= len(extra):
                hid, hl = struct.unpack_from('<HH', extra, q)
                if hid == 1:
                    vals = list(struct.unpack_from('<' + 'Q' * (min(hl, len(extra) - q - 4) // 8), extra, q + 4)); k = 0
                    if usize == 0xFFFFFFFF: usize = vals[k]; k += 1
                    if csize == 0xFFFFFFFF: csize = vals[k]; k += 1
                    if loff == 0xFFFFFFFF: loff = vals[k]; k += 1
                    break
                q += 4 + hl
            f.seek(loff); h = f.read(30); n2, x2 = struct.unpack_from('<HH', h, 26)
            f.seek(loff + 30 + n2 + x2); data = f.read(csize)
            return data if method == 0 else zstd.decompress(data)
        p += 46 + nlen + xlen + clen
    sys.exit(f'{want} not found in {path}')


def actions(b):
    """Yields (map, action, keyboard) from CryXmlB bytes."""
    _, node_pos, node_n, attr_pos, attr_n, child_pos, child_n, str_pos, str_n = struct.unpack_from('<9I', b, 8)
    def s(o): e = b.index(b'\0', str_pos + o); return b[str_pos + o:e].decode('utf-8', 'replace')
    nodes = [struct.unpack_from('<IIHHiiii', b, node_pos + i * 28) for i in range(node_n)]
    children = struct.unpack_from(f'<{child_n}I', b, child_pos)
    def attrs(i):
        _, _, ac, _, _, fa, _, _ = nodes[i]
        return {s(k): s(v) for k, v in (struct.unpack_from('<II', b, attr_pos + (fa + j) * 8) for j in range(ac))}
    def kids(i):
        _, _, _, cc, _, _, fc, _ = nodes[i]
        return [children[fc + j] for j in range(cc)]
    for m in kids(0):
        if s(nodes[m][0]) != 'actionmap':
            continue
        map_name = attrs(m)['name']
        for a in kids(m):
            if s(nodes[a][0]) != 'action':
                continue
            at = attrs(a)
            key = at.get('keyboard')
            if key is None:
                # A few actions put the key in a <keyboard input="..."/> child instead.
                key = next((attrs(k).get('input') for k in kids(a) if s(nodes[k][0]) == 'keyboard'), None)
            if key is not None:
                yield map_name, at['name'], key


rows = sorted(set(actions(extract(sys.argv[1], WANT))))
out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'Panel', 'Binds', 'defaults.tsv')
with open(out, 'w', newline='\n') as f:
    f.writelines(f'{m}\t{a}\t{k}\n' for m, a, k in rows)
print(f'{len(rows)} actions written to {os.path.normpath(out)}')
