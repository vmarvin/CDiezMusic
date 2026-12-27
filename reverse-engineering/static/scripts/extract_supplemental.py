import re, os
ROOT = os.getcwd()

def load(path):
    out = []
    with open(path, 'r', encoding='utf-8', errors='replace') as f:
        for line in f:
            m = re.match(r'^([0-9a-fA-F]{8}) (.*)$', line.rstrip('\n'))
            if m:
                out.append((int(m.group(1), 16), m.group(2)))
    return out

u16 = load(os.path.join(ROOT, 'reverse-engineering', 'strings-utf16.txt'))
asc = load(os.path.join(ROOT, 'reverse-engineering', 'strings-ascii.txt'))

# supplemental path-like strings outside app region (offset < 0x01300000 or > 0x013f0000)
pat = re.compile(r'^(?:/)?[a-zA-Z][A-Za-z0-9_\-]*(?:/[A-Za-z0-9_{}\-$.]+)+(?:\?.*)?$')
seen = set()
res = []
for o, s in u16:
    if (o < 0x01300000 or o > 0x013f0000) and pat.match(s) and 'ms-appx' not in s and 'ms-appdata' not in s and ' ' not in s and 'github' not in s:
        if s not in seen:
            seen.add(s); res.append((o, s))
with open(os.path.join(ROOT, 'reverse-engineering', 'static', 'evidence', 'paths-other-utf16.tsv'), 'w', encoding='utf-8') as f:
    for o, s in res:
        f.write(f'{o:08x}\t{s}\n')
print('paths other utf16', len(res))
for o, s in res[:200]:
    print(f'{o:08x}\t{s}')

# ASCII path-like strings that look app/API-specific keywords
kw = re.compile(r'account/|rotor/|landing|likes/|dislikes/|playlists|tracks/|albums/|artists/|feedback|app-metrica|analytics/startup|/report|download-info|oauth|passport|social/|music\.yandex|music\.yan', re.I)
a = [(o, s) for o, s in asc if kw.search(s) and len(s) < 300]
with open(os.path.join(ROOT, 'reverse-engineering', 'static', 'evidence', 'paths-keywords-ascii.tsv'), 'w', encoding='utf-8') as f:
    for o, s in a:
        f.write(f'{o:08x}\t{s}\n')
print('ascii keyword paths', len(a))
for o, s in a[:120]:
    print(f'{o:08x}\t{s}')
