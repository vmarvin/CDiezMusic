import re, sys, os
ROOT = os.getcwd()
files = {
 'app': os.path.join(ROOT, 'reverse-engineering', 'app-region-utf16.txt'),
 'u16': os.path.join(ROOT, 'reverse-engineering', 'strings-utf16.txt'),
 'asc': os.path.join(ROOT, 'reverse-engineering', 'strings-ascii.txt'),
}
data = {}
for k, p in files.items():
    d = {}
    with open(p, 'r', encoding='utf-8', errors='replace') as f:
        for line in f:
            m = re.match(r'^([0-9a-fA-F]{8}) (.*)$', line.rstrip('\n'))
            if m: d[int(m.group(1),16)] = m.group(2)
    data[k] = d

if __name__ == '__main__':
    for a in sys.argv[1:]:
        k, o = a.split(':')
        o = int(o, 16)
        print(a, repr(data[k].get(o)))
