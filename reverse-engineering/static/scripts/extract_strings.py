import re, sys, os, json, collections
ROOT = os.getcwd()
APP = os.path.join(ROOT, 'reverse-engineering', 'app-region-utf16.txt')
ASCII = os.path.join(ROOT, 'reverse-engineering', 'strings-ascii.txt')
UTF16 = os.path.join(ROOT, 'reverse-engineering', 'strings-utf16.txt')

def load(path):
    out = []
    with open(path, 'r', encoding='utf-8', errors='replace') as f:
        for line in f:
            m = re.match(r'^([0-9a-fA-F]{8}) (.*)$', line.rstrip('\n'))
            if m:
                out.append((int(m.group(1), 16), m.group(2)))
    return out

app = load(APP)

def emit(name, items):
    d = os.path.join(ROOT, 'reverse-engineering', 'static', 'evidence')
    os.makedirs(d, exist_ok=True)
    with open(os.path.join(d, name), 'w', encoding='utf-8') as f:
        for off, s in items:
            f.write(f'{off:08x}\t{s}\n')
    print(name, len(items))

# 1. URLs in app-region
urls = [(o, s) for o, s in app if re.search(r'https?://', s)]
emit('urls-app-region.tsv', urls)

# 2. Path-like strings (API endpoints)
path_re = re.compile(r'^(?:/)?[a-zA-Z][A-Za-z0-9_\-]*(?:/[A-Za-z0-9_{}\-$.]+)+(?:\?.*)?$')
paths = [(o, s) for o, s in app if path_re.match(s) and 'ms-appx' not in s and 'ms-appdata' not in s and ' ' not in s]
emit('paths-app-region.tsv', paths)

# 3. query-string / rest path fragments
frag = [(o, s) for o, s in app if (s.startswith('/') or s.startswith('?') or s.startswith('&')) and len(s) < 120]
emit('slash-strings-app-region.tsv', frag)

# 4. http-ish headers
hdr = [(o, s) for o, s in app if re.match(r'^[A-Z][A-Za-z0-9]*(?:-[A-Za-z0-9]+)+$', s) and len(s) < 60]
emit('headers-app-region.tsv', hdr)
