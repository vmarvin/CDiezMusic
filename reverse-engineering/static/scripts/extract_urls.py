import re, os, collections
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
urlre = re.compile(r'https?://[^\s"\'<>\)\]}]+')
seen = {}
for src, arr in (('u16', u16), ('asc', asc)):
    for o, s in arr:
        for m in urlre.finditer(s):
            u = m.group(0).rstrip(',;')
            if u not in seen:
                seen[u] = (src, o, s)
hosts = collections.Counter()
for u in seen:
    m = re.match(r'https?://([^/]+)', u)
    if m: hosts[m.group(1)] += 1
print('unique URLs', len(seen), 'hosts', len(hosts))
for h, c in hosts.most_common():
    print(f'{c:3d} {h}')
print('\n--- non-yandex/vk/fb URLs ---')
for u, (src, o, s) in seen.items():
    if not re.search(r'yandex|vk\.com|vk\.ru|facebook|fb\.me|microsoft|w3\.org|schemas|xmlsoap|github|nuget|json-schema|apache|opensource|gnu\.org|mozilla', u):
        print(f'{src} {o:08x} {u[:200]}')
