# Generates labelled reference images for the Yandex Music UWP UI reverse-engineering report.
# These are RECONSTRUCTIONS / design boards, NOT screenshots. Screenshot capture failed
# with WINDOW_CHANGED (see ui-spec.md). Geometry comes from the live UIA tree at
# 1206x952 device px / 125% DPI and from the decompiled XBF XAML.
import os
from PIL import Image, ImageDraw, ImageFont

BASE = r'C:\Users\user\Documents\deepseek-harness\default-workspace\reverse-engineering\ui'
REF = os.path.join(BASE, 'ref')
ASSETS = os.path.join(REF, 'assets')
FONTS = r'C:\Windows\Fonts'

def font(name, size):
    return ImageFont.truetype(os.path.join(FONTS, name), size)

SEG = 'segoeui.ttf'
SEGB = 'segoeuib.ttf'
SEGL = 'segoeuil.ttf'
MDL2 = 'segmdl2.ttf'

def text(d, xy, s, f, fill, anchor='la'):
    d.text(xy, s, font=f, fill=fill, anchor=anchor)

def alpha(hexcolor, a=255):
    hexcolor = hexcolor.lstrip('#')
    return (int(hexcolor[0:2], 16), int(hexcolor[2:4], 16), int(hexcolor[4:6], 16), a)

def icon(d, cx, cy, codepoint, size=30, fill=(255, 255, 255, 255), flip_v=False):
    f = font(MDL2, size)
    if not flip_v:
        d.text((cx, cy), chr(codepoint), font=f, fill=fill, anchor='mm')
    else:
        tmp = Image.new('RGBA', (size + 16, size + 16), (0, 0, 0, 0))
        td = ImageDraw.Draw(tmp)
        td.text(((size + 16) // 2, (size + 16) // 2), chr(codepoint), font=f, fill=fill, anchor='mm')
        tmp = tmp.transpose(Image.FLIP_TOP_BOTTOM)
        return tmp

def make_wireframe():
    W, H = 1206, 952
    FOOT = 44
    im = Image.new('RGB', (W, H + FOOT), (24, 24, 24))
    d = ImageDraw.Draw(im, 'RGBA')
    # app background / sidebar / titlebar area
    d.rectangle([0, 0, W, H], fill=(24, 24, 24))
    d.rectangle([0, 0, 60, 877], fill=(20, 20, 20))
    # logo
    logo = Image.open(os.path.join(ASSETS, 'Square44x44Logo.targetsize-256_altform-unplated.png')).convert('RGBA').resize((25, 25))
    im.paste(logo, (18, 8), logo)
    text(d, (75, 11), 'Yandex Music', font(SEG, 15), (255, 255, 255))
    # window caption buttons (system, Russian labels in the live app)
    cc = (255, 255, 255, 190)
    for i, x in enumerate((1033, 1090, 1147)):
        d.rectangle([x, 0, x + 56, 39], outline=(255, 255, 255, 16), width=1)
    d.line([1046, 20, 1074, 20], fill=cc, width=1)
    d.rectangle([1098, 12, 1114, 28], outline=cc, width=1)
    d.line([1153, 12, 1175, 36], fill=cc, width=1)
    d.line([1175, 12, 1153, 36], fill=cc, width=1)
    # nav: hamburger + menu items (compact pane, x centre = 30)
    nav = [
        (145, 0xE80F, 'Main'), (205, 0xE7F6, 'Stations'), (265, 0xE90B, 'Podcasts and books'),
        (400, 0xE8D6, 'Tracks'), (460, 0xE93C, 'Albums'), (520, 0xE77B, 'Artists'),
        (580, 0xE8F1, 'Playlists'), (640, 0xE8B7, 'My files'),
    ]
    for cy, cp, _ in nav:
        icon(d, 30, cy, cp, 17, (255, 255, 255, 205))
    # hamburger, 24 DIP glyph = 30 px
    for dy in (-9, 0, 9):
        d.line([20, 70 + dy, 40, 70 + dy], fill=(255, 255, 255, 205), width=2)
    # footer items (settings / account)
    icon(d, 30, 757, 0xE713, 17, (255, 255, 255, 205))
    d.ellipse([19, 806, 41, 828], fill=(120, 120, 120, 255), outline=(255, 255, 255, 150), width=2)
    text(d, (30, 817), 'E', font(SEGB, 13), (255, 255, 255, 255), anchor='mm')
    # search field: UIA rel rect x=100..1164, y=39..99, 48 DIP tall
    d.rectangle([100, 39, 1164, 99], fill=(24, 24, 24, 255))
    d.line([100, 99, 1164, 99], fill=(255, 255, 255, 60), width=1)
    text(d, (152, 56), 'Search', font(SEG, 18), (255, 255, 255, 112))
    # content error state (centred in content area x=60..1204)
    text(d, (632, 444), 'Connection problems', font(SEG, 30), (255, 255, 255), anchor='ma')
    text(d, (632, 486), 'Check your internet connection', font(SEG, 16), (169, 169, 169), anchor='ma')
    text(d, (632, 526), 'Repeat', font(SEG, 20), (23, 123, 201), anchor='ma')
    # player bar: 58 DIP body = 72.5 px starts at y=877; seek bar 12 DIP protrudes over content
    d.rectangle([0, 877, W, 951], fill=(34, 34, 34))
    d.rectangle([0, 868, W, 872], fill=(255, 255, 255, 22))
    d.rectangle([0, 868, 18, 872], fill=(255, 255, 255, 160))
    cy = 914
    icon(d, 51, cy, 0xE892, 20, (255, 255, 255, 100))       # previous (disabled in capture)
    icon(d, 117, cy, 0xE768, 22, (255, 255, 255, 255))      # play
    icon(d, 182, cy, 0xE893, 20, (255, 255, 255, 255))      # next
    icon(d, 247, cy, 0xE8EE, 19, (255, 255, 255, 235))      # repeat
    icon(d, 314, cy, 0xE8B1, 19, (255, 255, 255, 235))      # shuffle
    # cover 50 DIP = 63 px
    d.rounded_rectangle([366, 883, 428, 945], radius=5, fill=(48, 48, 48, 255), outline=(255, 255, 255, 14), width=1)
    icon(d, 397, 914, 0xE8D6, 20, (255, 255, 255, 90))
    text(d, (446, 885), 'Bone', font(SEGB, 18), (255, 255, 255))
    text(d, (446, 913), 'SCB', font(SEG, 15), (255, 255, 255))
    icon(d, 537, cy, 0xEB52, 20, (255, 255, 255, 255))      # liked (in music library)
    dd = icon(d, 604, cy, 0xE8E1, 20, (255, 255, 255, 235), flip_v=True)  # thumbs-down
    im.paste(dd, (604 - dd.width // 2, cy - dd.height // 2), dd)
    icon(d, 670, cy, 0xE712, 19, (255, 255, 255, 235))      # more
    icon(d, 951, cy, 0xE8FD, 19, (255, 255, 255, 235))      # queue
    icon(d, 1017, cy, 0xE767, 19, (255, 255, 255, 235))     # volume / audio settings
    icon(d, 1083, cy, 0xE8B9, 19, (255, 255, 255, 235))     # compact overlay
    icon(d, 1149, cy, 0xE740, 19, (255, 255, 255, 235))     # full screen
    # footer annotation
    d.rectangle([0, H, W, H + FOOT], fill=(10, 10, 10))
    note = ('RECONSTRUCTION WIREFRAME, NOT A SCREENSHOT  |  UIA bounds + decompiled XAML  |  1206x952 device px @ 125% DPI '
            '(963x760 DIP)  |  screen capture failed: WINDOW_CHANGED')
    text(d, (W // 2, H + FOOT // 2), note, font(SEG, 12), (169, 169, 169), anchor='mm')
    out = os.path.join(REF, 'wireframe-observed-state-1206x952.png')
    im.save(out)
    return out


def swatch_rows(d, x, y, rows, width=150, h=48, gap=12, rowgap=14):
    for r, items in enumerate(rows):
        for i, (name, hx) in enumerate(items):
            sx = x + i * (width + gap)
            sy = y + r * (h + rowgap)
            if hx.startswith('#'):
                hx6 = '#' + hx[-6:]
                d.rounded_rectangle([sx, sy, sx + width, sy + h], radius=6, fill=alpha(hx6), outline=(255, 255, 255, 28), width=1)
                lum = int(hx6[1:3], 16) * 0.299 + int(hx6[3:5], 16) * 0.587 + int(hx6[5:7], 16) * 0.114
                col = (20, 20, 20, 255) if lum > 140 else (240, 240, 240, 255)
                label = name + '  ' + hx.upper()
            else:
                d.rounded_rectangle([sx, sy, sx + width, sy + h], radius=6, fill=(56, 56, 56, 255), outline=(255, 255, 255, 28), width=1)
                col = (240, 240, 240, 255)
                label = name + '  ' + hx
            text(d, (sx + 8, sy + 8), label, font(SEG, 11), col)
    return y + len(rows) * (h + rowgap)


def make_design_board():
    W, H = 1680, 1200
    im = Image.new('RGB', (W, H), (15, 15, 16))
    d = ImageDraw.Draw(im, 'RGBA')
    text(d, (48, 36), 'Yandex Music for Windows — visual reference', font(SEGB, 34), (255, 255, 255))
    text(d, (50, 86), 'Package A025C540.Yandex.Music 4.54.8517.0  ·  WinUI 2.5 / XAML  ·  English UI on a Russian Windows 11  ·  reference derived from installed Assets + decompiled XBF; NOT a screenshot', font(SEG, 15), (169, 169, 169))
    d.line([48, 120, W - 48, 120], fill=(255, 255, 255, 28), width=1)

    # Brand block
    logo = Image.open(os.path.join(ASSETS, 'Square44x44Logo.targetsize-256_altform-unplated.png')).convert('RGBA').resize((132, 132))
    im.paste(logo, (50, 148), logo)
    text(d, (206, 156), 'Yandex Music', font(SEGB, 34), (255, 255, 255))
    text(d, (208, 204), 'Yandex.Music  ·  Yandex LLC  ·  Windows 10/11 UWP', font(SEG, 15), (169, 169, 169))
    text(d, (208, 236), 'Icon: yellow broken ring + red-orange note.  Tile/splash background #404040.', font(SEG, 13), (140, 140, 140))
    swatch_rows(d, 50, 304, [[('Brand yellow', '#FFCC00'), ('Brand note', '#FC3F1D'), ('Yandex Plus', '#2E46E6'), ('Yandex Blue', '#177BC9'), ('Plus green', '#7BCF51'), ('Tile BG', '#404040')]], width=150, h=48, gap=12)

    # Dark palette
    text(d, (50, 390), 'DARK THEME (active: Windows AppsUseLightTheme = 0)', font(SEGB, 16), (255, 255, 255))
    swatch_rows(d, 50, 420, [
        [('Page', '#181818'), ('Sidebar', '#141414'), ('Player', '#222222'), ('Popup', '#2B2B2B'), ('Alert', '#313131'), ('Primary text', '#FFFFFF')],
        [('Secondary', '#A9A9A9'), ('Track gray', '#888888'), ('Header', '#999999'), ('Hover', '#0AFFFFFF'), ('Pressed', '#0FFFFFFF'), ('Now playing', '#CC313131')],
        [('Separator', '#4CFFFFFF'), ('Sidebar fg', '#CDFFFFFF'), ('Slider BG', '#14FFFFFF'), ('Sidebar hover', '#333333'), ('Sidebar press', '#777777'), ('Cover grad', '323232-272727')],
    ], width=150, h=48, gap=12, rowgap=14)

    # Light palette
    text(d, (50, 626), 'LIGHT THEME (theme setting: From system settings / Light / Dark)', font(SEGB, 16), (255, 255, 255))
    swatch_rows(d, 50, 656, [
        [('Page', '#FFFFFF'), ('Sidebar', '#F6F8F9'), ('Player', '#F2F2F2'), ('Popup', '#F2F2F2'), ('Alert', '#FFFFFF'), ('Primary text', '#222222')],
        [('Secondary', '#777777'), ('Track gray', '#888888'), ('Header', '#A9A9A9'), ('Hover', '#EEEEEE'), ('Pressed', '#E3E3E3'), ('Now playing', '#99EEEEEE')],
        [('Separator', '#E5E5E5'), ('Sidebar fg', '#222222'), ('Sidebar hover', '#14777777'), ('Sidebar pressed', '#24777777'), ('Round border', '#F6E5E5E5'), ('Notify dot', '#0077CC')],
    ], width=150, h=48, gap=12, rowgap=14)

    # Type column (right side)
    tx = 1110
    d.line([tx - 30, 140, tx - 30, 1000], fill=(255, 255, 255, 22), width=1)
    text(d, (tx, 148), 'TYPOGRAPHY — Segoe UI', font(SEGB, 18), (255, 255, 255))
    specs = [
        ('Page title (desktop ≥640 DIP) — 58 Bold', font(SEGB, 44), 'Settings', (255, 255, 255)),
        ('Page title (narrow) — 28 Bold', font(SEGB, 28), 'Settings', (255, 255, 255)),
        ('Feed / carousel header — 20 Bold / 22', font(SEGB, 20), 'Playlists compiled for you', (255, 255, 255)),
        ('Group header — 20 Bold / 24', font(SEGB, 20), 'Mood', (255, 255, 255)),
        ('Card title — 14 SemiBold / 20', font(SEGB, 15), 'Bone', (255, 255, 255)),
        ('Card meta — 14 Regular / 16, #888888', font(SEG, 15), 'SCB · 2019 · 4:16', (136, 136, 136)),
        ('Track row title — 14 Regular / 14', font(SEG, 15), 'God Save The Queen (from Sid & Nancy)', (255, 255, 255)),
        ('Track table header — 12, +0.10em, #999999', font(SEG, 13), 'T R A C K        A R T I S T        A L B U M', (153, 153, 153)),
        ('Error state title — 24 Regular', font(SEG, 27), 'Connection problems', (255, 255, 255)),
        ('Error / empty subtitle — 13 Regular, #A9A9A9', font(SEG, 15), 'Check your internet connection', (169, 169, 169)),
        ('Inline link / action — 16 Regular, #177BC9', font(SEG, 17), 'Repeat', (23, 123, 201)),
        ('Settings section — 19 / 24', font(SEG, 20), 'App theme', (255, 255, 255)),
        ('Settings description — 14 / 20, #A9A9A9', font(SEG, 15), 'Pick up where you left off on a different device', (169, 169, 169)),
    ]
    y = 184
    for label, f, sample, col in specs:
        text(d, (tx, y), label, font(SEG, 11), (130, 130, 130))
        text(d, (tx, y + 15), sample, f, col)
        h = max(30, f.size + 24)
        y += h + 22
        if y > 980:
            break

    # Geometry strip at bottom left
    text(d, (50, 862), 'LAYOUT TOKENS (DIP unless noted)', font(SEGB, 16), (255, 255, 255))
    lines = [
        'Window chrome: custom title bar 32; logo 20×20; title 12. System caption buttons 46×32 on the right.',
        'Sidebar (NavigationView): compact pane 48 / expanded 252; breakpoints 640 (compact) & 1024 (expanded); item height 48; icon 24; label 15, +12 margin.',
        'Search: row 48; TextBox 48 high, 14pt, bottom 1px underline, 32 horizontal margin, max width 1280.',
        'Content: page padding 32 desktop (40 for Main landing); title area padding 42 top; max width 1280; scroll bar at right.',
        'Cards: adaptive wrap, min 162 / max 254, h-gap 20; cover 1:1, radius 8; title 14 SemiBold; bottom padding 24.',
        'Carousel: 4 columns at 800–1279 DIP (3 at 640–799; 2–3 below 640; 6 at full); item spacing 20; arrows 40 circle.',
        'Track rows: 58 high desktop (70 at <500); columns 48 | 2* | * | * | 36 | 40; cover 48 radius 4; title/artist 14; album 14 gray.',
        'Detail heroes: header 304 high, cover 216×216 with shadow, title 58 Bold (shrink 48), 32 padding.',
        'Player (full width): seek bar 12 protruding above a 58-high body; 50×50 buttons; cover 50 radius 4; title 14 SemiBold / artist 12 SemiBold.',
        'Queue page: same content rect as pages; rows 60 high; cover 48; title 14; artist mid column; duration right.',
        'Dialogs: Review/WhatsNew max width 475; Subscription 502; Lyrics max height 600 / min 430; settings groups 372 wide, 20 gap.',
        'Exact automationIds and measured 1206×952 pixel rects: see ui-spec.md + uia-*.txt + design-tokens.json.',
    ]
    yy = 894
    for ln in lines:
        text(d, (50, yy), ln, font(SEG, 12), (190, 190, 190))
        yy += 18

    note = 'NOT A SCREENSHOT — rebuilt from decompiled XBF XAML, installed Assets and the live UIA tree. Screenshot capture returned WINDOW_CHANGED on every attempt.'
    text(d, (W // 2, H - 20), note, font(SEG, 12), (130, 130, 130), anchor='mm')
    out = os.path.join(REF, 'design-board.png')
    im.save(out)
    return out


if __name__ == '__main__':
    print(make_wireframe())
    print(make_design_board())
