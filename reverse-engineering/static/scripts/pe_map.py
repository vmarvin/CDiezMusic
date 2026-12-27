import sys, os
sys.path.insert(0, os.path.join(os.getcwd(), '.pydeps'))
import pefile
p = r'C:\Program Files\WindowsApps\A025C540.Yandex.Music_4.54.8517.0_x64__vfvw9svesycw6\Y.Music.dll'
pe = pefile.PE(p, fast_load=True)
print('ImageBase', hex(pe.OPTIONAL_HEADER.ImageBase), 'SizeOfImage', hex(pe.OPTIONAL_HEADER.SizeOfImage))
for s in pe.sections:
    print(s.Name.rstrip(b'\0').decode(errors='replace'), 'VA', hex(s.VirtualAddress), 'VSize', hex(s.Misc_VirtualSize), 'raw', hex(s.PointerToRawData), 'rawsize', hex(s.SizeOfRawData))
for off in [0x00c32e55, 0x01300034, 0x01336bbc, 0x0133d994, 0x013e9ff4, 0x016a35ea]:
    print(hex(off), '-> RVA', hex(pe.get_rva_from_offset(off)))
