import re, os
ROOT = os.getcwd()
def load(path):
    out = []
    with open(path, 'r', encoding='utf-8', errors='replace') as f:
        for line in f:
            m = re.match(r'^([0-9a-fA-F]{8}) (.*)$', line.rstrip('\n'))
            if m: out.append((int(m.group(1), 16), m.group(2)))
    return out
app = load(os.path.join(ROOT, 'reverse-engineering', 'app-region-utf16.txt'))
def emit(name, items):
    d = os.path.join(ROOT, 'reverse-engineering', 'static', 'evidence')
    os.makedirs(d, exist_ok=True)
    with open(os.path.join(d, name), 'w', encoding='utf-8') as f:
        for o, s in items: f.write(f'{o:08x}\t{s}\n')
    print(name, len(items))

views = [(o, s) for o, s in app if s.startswith('ms-appx:///')]
emit('xaml-assets-app-region.tsv', views)

file_re = re.compile(r'^[A-Za-z0-9_{}\-]+\.(?:json|txt|db|sqlite|sqlite3|xml|dat|bin|log|zip|conf|config|cache|bak|tmp|m3u8|m3u|mp3|aac|flac|wav|png|jpg|jpeg|txt)$', re.I)
files = [(o, s) for o, s in app if file_re.match(s) and len(s) < 80]
emit('files-app-region.tsv', files)

# folder-like names ending with / or known storage
folders = [(o, s) for o, s in app if re.match(r'^(?:[A-Za-z][A-Za-z0-9_.\- ]{2,40})/$', s)]
emit('folders-app-region.tsv', folders)
