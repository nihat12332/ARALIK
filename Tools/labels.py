"""Printed artwork for the custom models and in-game signs (PIL)."""
import math
import random
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops

W = Path(__file__).resolve().parents[1]
OUT = W / "Tools" / "labels"
OUT.mkdir(parents=True, exist_ok=True)
FONTS = {p.stem: p for p in (W / "dl" / "extra").rglob("*.ttf")}


def font(name, size):
    return ImageFont.truetype(str(FONTS[name]), size)


BOLD = "BarlowCondensed-SemiBold"
MED = "BarlowCondensed-Medium"
REG = "BarlowCondensed-Regular"
LIGHT = "BarlowCondensed-Light"
BODY = "Barlow-Regular"
TYPE = "CourierPrime-Regular"
TYPEB = "CourierPrime-Bold"
HAND = "Caveat"
ELITE = "SpecialElite-Regular"


def canvas(w, h, color):
    im = Image.new("RGB", (w, h), color)
    return im, ImageDraw.Draw(im)


def center(d, xy, text, f, fill, spacing=0):
    if spacing == 0:
        d.text(xy, text, font=f, fill=fill, anchor="mm")
        return
    total = sum(d.textlength(c, font=f) + spacing for c in text) - spacing
    x = xy[0] - total / 2
    for c in text:
        d.text((x, xy[1]), c, font=f, fill=fill, anchor="lm")
        x += d.textlength(c, font=f) + spacing


def fit(d, text, name, size, width):
    while size > 8 and d.textlength(text, font=font(name, size)) > width:
        size -= 2
    return font(name, size)


def grime(im, amount=0.25, seed=1, scale=8):
    rnd = random.Random(seed)
    w, h = im.size
    small = Image.new("L", (max(4, w // (scale * 8)), max(4, h // (scale * 8))))
    small.putdata([rnd.randint(int(255 * (1 - amount)), 255) for _ in range(small.size[0] * small.size[1])])
    a = small.resize((w, h), Image.BICUBIC)
    fine = Image.new("L", (max(4, w // 6), max(4, h // 6)))
    fine.putdata([rnd.randint(int(255 * (1 - amount * 0.45)), 255) for _ in range(fine.size[0] * fine.size[1])])
    b = fine.resize((w, h), Image.BICUBIC)
    mask = ImageChops.multiply(a, b)
    return ImageChops.multiply(im.convert("RGB"), Image.merge("RGB", (mask, mask, mask)))


def scratches(im, count, color, seed=3, width=1):
    rnd = random.Random(seed)
    d = ImageDraw.Draw(im, "RGBA")
    w, h = im.size
    for _ in range(count):
        x, y = rnd.uniform(0, w), rnd.uniform(0, h)
        a = rnd.uniform(0, math.tau)
        length = rnd.uniform(0.01, 0.07) * w
        d.line((x, y, x + math.cos(a) * length, y + math.sin(a) * length), fill=color, width=width)
    return im


def save(im, name):
    im.save(OUT / f"{name}.png")
    return im


def keypad():
    im, d = canvas(512, 800, (38, 40, 42))
    d.rounded_rectangle((20, 20, 492, 780), 26, outline=(70, 73, 76), width=4)
    d.rounded_rectangle((60, 60, 452, 190), 12, fill=(12, 22, 14), outline=(90, 92, 92), width=5)
    center(d, (256, 222), "EŞİK ENSTİTÜSÜ", font(MED, 26), (150, 152, 150), 4)
    keys = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "C", "0", "E"]
    for i, k in enumerate(keys):
        x = 70 + (i % 3) * 132
        y = 250 + (i // 3) * 126
        fill = (172, 172, 164) if k.isdigit() else ((150, 60, 48) if k == "C" else (74, 120, 78))
        d.rounded_rectangle((x, y, x + 110, y + 104), 14, fill=fill, outline=(20, 20, 20), width=4)
        d.rounded_rectangle((x + 6, y + 5, x + 104, y + 60), 10, fill=tuple(min(255, c + 16) for c in fill))
        center(d, (x + 55, y + 52), k, font(BOLD, 74), (22, 22, 22))
    return save(grime(im, 0.3, 4), "tus_takimi")


def keycard():
    im, d = canvas(856, 540, (228, 226, 216))
    d.rectangle((0, 0, 856, 118), fill=(28, 52, 58))
    d.text((40, 60), "EŞİK ENSTİTÜSÜ", font=font(BOLD, 66), fill=(232, 228, 214), anchor="lm")
    d.ellipse((740, 24, 812, 96), outline=(232, 180, 70), width=8)
    d.line((776, 24, 776, 96), fill=(232, 180, 70), width=8)
    d.rectangle((40, 156, 240, 420), fill=(170, 170, 162))
    d.ellipse((94, 190, 186, 292), fill=(96, 96, 92))
    d.pieslice((62, 296, 218, 520), 180, 360, fill=(96, 96, 92))
    d.rectangle((40, 408, 240, 420), fill=(170, 170, 162))
    d.text((276, 170), "SAHA ERİŞİM KARTI", font=font(BOLD, 52), fill=(30, 30, 30))
    d.text((276, 236), "EKİP 8  /  BÖLGE C", font=font(REG, 44), fill=(60, 60, 60))
    d.text((276, 292), "GEÇERLİLİK  12.1987", font=font(REG, 44), fill=(60, 60, 60))
    d.rectangle((0, 456, 856, 502), fill=(196, 122, 38))
    x = 276
    rnd = random.Random(5)
    while x < 800:
        w = rnd.choice((3, 5, 8))
        d.rectangle((x, 360, x + w, 424), fill=(30, 30, 30))
        x += w + rnd.choice((4, 6, 9))
    return save(scratches(grime(im, 0.12, 6), 60, (255, 255, 255, 70)), "kart")


def elevator_panel():
    im, d = canvas(400, 1400, (150, 150, 146))
    for y in range(0, 1400, 3):
        shade = 146 + int(8 * math.sin(y * 0.7) + random.Random(y).uniform(-6, 6))
        d.line((0, y, 400, y), fill=(shade, shade, shade - 3))
    d.rounded_rectangle((90, 60, 310, 200), 10, fill=(16, 8, 6), outline=(80, 80, 78), width=6)
    center(d, (200, 130), "- -", font(BOLD, 110), (210, 60, 30))
    names = ["7", "6", "5", "4", "3", "2", "1", "0", "-1", "-2", "-3", "?"]
    for i, n in enumerate(names):
        x = 118 + (i % 2) * 164
        y = 320 + (i // 2) * 140
        d.ellipse((x - 54, y - 54, x + 54, y + 54), fill=(60, 60, 58))
        d.ellipse((x - 46, y - 46, x + 46, y + 46), fill=(206, 204, 194))
        center(d, (x, y - 4), n, font(BOLD, 60), (30, 30, 30))
    center(d, (200, 1200), "AZAMİ YÜK 630 KG", font(MED, 38), (40, 40, 40))
    center(d, (200, 1246), "8 KİŞİ", font(MED, 38), (40, 40, 40))
    d.polygon(((200, 1290), (240, 1360), (160, 1360)), outline=(150, 30, 24), width=6)
    center(d, (200, 1338), "!", font(BOLD, 46), (150, 30, 24))
    return save(grime(im, 0.28, 8), "asansor_dugme")


def running_man(d, x, y, s, fill):
    d.ellipse((x + 0.50 * s, y + 0.0 * s, x + 0.68 * s, y + 0.18 * s), fill=fill)
    w = int(s * 0.13)
    def limb(points, width):
        pts = [(x + a * s, y + b * s) for a, b in points]
        d.line(pts, fill=fill, width=width, joint="curve")
        for px, py in pts:
            r = width / 2
            d.ellipse((px - r, py - r, px + r, py + r), fill=fill)
    limb(((0.52, 0.27), (0.42, 0.56)), int(s * 0.17))
    limb(((0.52, 0.26), (0.72, 0.40), (0.88, 0.33)), int(s * 0.075))
    limb(((0.50, 0.26), (0.28, 0.30), (0.20, 0.46)), int(s * 0.075))
    limb(((0.43, 0.57), (0.64, 0.70), (0.60, 0.95)), int(s * 0.10))
    limb(((0.41, 0.57), (0.30, 0.78), (0.06, 0.82)), int(s * 0.10))


def exit_sign(language, name):
    im, d = canvas(1024, 420, (10, 96, 52))
    d.rectangle((18, 18, 1006, 402), outline=(206, 236, 214), width=8)
    running_man(d, 60, 76, 270, (222, 244, 228))
    d.rectangle((352, 64, 368, 356), fill=(222, 244, 228))
    text = "ÇIKIŞ" if language == "tr" else "EXIT"
    center(d, (690, 206), text, font(BOLD, 270 if language == "tr" else 300), (222, 244, 228))
    return save(im, name)


def gauge():
    im, d = canvas(512, 512, (226, 222, 208))
    d.ellipse((6, 6, 506, 506), outline=(30, 30, 30), width=8)
    for i in range(51):
        a = math.radians(225 - i * 270 / 50)
        big = i % 5 == 0
        r0 = 210
        r1 = 176 if big else 194
        c = (24, 24, 24) if i < 36 else (176, 32, 24)
        d.line((256 + math.cos(a) * r0, 256 - math.sin(a) * r0, 256 + math.cos(a) * r1, 256 - math.sin(a) * r1), fill=c, width=6 if big else 3)
        if i % 10 == 0:
            center(d, (256 + math.cos(a) * 142, 256 - math.sin(a) * 142), str(i // 5), font(BOLD, 48), c)
    d.arc((60, 60, 452, 452), 351, 45, fill=(176, 32, 24), width=16)
    center(d, (256, 340), "bar", font(MED, 42), (40, 40, 40))
    center(d, (256, 390), "BASINÇ", font(REG, 30), (70, 70, 70))
    return save(grime(im, 0.2, 9), "gosterge")


def hazard():
    im, d = canvas(1024, 128, (214, 160, 20))
    for i in range(-2, 18):
        d.polygon(((i * 80, 128), (i * 80 + 40, 128), (i * 80 + 104, 0), (i * 80 + 64, 0)), fill=(24, 22, 20))
    return save(scratches(grime(im, 0.35, 10), 200, (60, 50, 40, 120), 4, 2), "serit")


def triangle_sign():
    im = Image.new("RGB", (512, 512), (226, 176, 22))
    d = ImageDraw.Draw(im)
    d.polygon(((256, 34), (486, 446), (26, 446)), fill=(226, 176, 22), outline=(20, 20, 20), width=26)
    d.polygon(((278, 130), (190, 292), (252, 292), (226, 412), (330, 232), (266, 232), (306, 130)), fill=(20, 20, 20))
    return save(grime(im, 0.25, 11), "elektrik")


def can_label(name, base, dark, title, sub, brand, art):
    im, d = canvas(1536, 640, base)
    for ox in (0, 768):
        d.rectangle((ox, 0, ox + 768, 74), fill=dark)
        d.rectangle((ox, 566, ox + 768, 640), fill=dark)
        center(d, (ox + 384, 38), brand, font(BOLD, 52), (240, 232, 210), 8)
        art(d, ox + 384, 330)
        d.rounded_rectangle((ox + 96, 402, ox + 672, 540), 16, fill=(240, 232, 212))
        center(d, (ox + 384, 452), title, fit(d, title, BOLD, 92, 540), dark)
        center(d, (ox + 384, 512), sub, font(REG, 38), (60, 50, 44))
        center(d, (ox + 384, 603), "NET 400 g e", font(REG, 36), (240, 232, 210))
        for i in range(18):
            d.rectangle((ox + 700, 120 + i * 14, ox + 742, 124 + i * 14 + (i % 3) * 2), fill=(30, 30, 30))
    return save(grime(im, 0.14, len(name)), name)


def art_tomato(d, x, y):
    for dx, r in ((-120, 86), (120, 86), (0, 118)):
        d.ellipse((x + dx - r, y - 60 - r, x + dx + r, y - 60 + r), fill=(190, 38, 26))
        d.ellipse((x + dx - r * 0.6, y - 60 - r * 0.7, x + dx - r * 0.1, y - 60 - r * 0.3), fill=(224, 92, 70))
        for a in range(0, 360, 60):
            ra = math.radians(a)
            d.line((x + dx, y - 60 - r + 14, x + dx + math.cos(ra) * 40, y - 60 - r + 14 + math.sin(ra) * 20), fill=(60, 110, 44), width=12)


def art_peach(d, x, y):
    for dx, r in ((-100, 96), (104, 100), (0, 120)):
        d.ellipse((x + dx - r, y - 60 - r, x + dx + r, y - 60 + r), fill=(236, 150, 62))
        d.pieslice((x + dx - r, y - 60 - r, x + dx + r, y - 60 + r), 100, 210, fill=(214, 96, 52))
        d.arc((x + dx - r * 0.7, y - 60 - r, x + dx + r * 0.2, y - 60 + r), 280, 80, fill=(170, 80, 36), width=6)


def art_corn(d, x, y):
    for i in range(-1, 2):
        cx = x + i * 130
        for row in range(9):
            for col in range(5):
                d.rounded_rectangle((cx - 50 + col * 21, y - 190 + row * 27, cx - 32 + col * 21, y - 168 + row * 27), 6, fill=(238, 190 + (row * col) % 24, 44))
        d.polygon(((cx - 70, y + 70), (cx - 84, y - 110), (cx - 20, y + 66)), fill=(84, 126, 48))
        d.polygon(((cx + 70, y + 70), (cx + 84, y - 110), (cx + 20, y + 66)), fill=(70, 112, 42))


def box_label(name, base, dark, title, sub, brand, art, size=(700, 1024)):
    im, d = canvas(size[0], size[1], base)
    w, h = size
    d.rectangle((0, 0, w, int(h * 0.13)), fill=dark)
    center(d, (w / 2, h * 0.066), brand, fit(d, brand, BOLD, int(h * 0.075), w * 0.8), (244, 238, 220), 6)
    art(d, w / 2, h * 0.66)
    center(d, (w / 2, h * 0.24), title, fit(d, title, BOLD, int(h * 0.14), w * 0.88), dark)
    center(d, (w / 2, h * 0.34), sub, fit(d, sub, REG, int(h * 0.05), w * 0.8), (60, 50, 44))
    d.rectangle((0, int(h * 0.93), w, h), fill=dark)
    return save(grime(im, 0.14, len(name) + 3), name)


def art_rings(d, x, y):
    d.pieslice((x - 230, y - 90, x + 230, y + 250), 0, 180, fill=(236, 236, 228))
    rnd = random.Random(2)
    for _ in range(46):
        px = x + rnd.uniform(-190, 190)
        py = y + rnd.uniform(-60, 70)
        d.ellipse((px - 32, py - 28, px + 32, py + 28), outline=(206, 146, 52), width=16)


def art_drop(d, x, y):
    d.ellipse((x - 130, y - 110, x + 130, y + 150), fill=(238, 244, 248))
    d.polygon(((x, y - 290), (x + 112, y - 50), (x - 112, y - 50)), fill=(238, 244, 248))
    d.arc((x - 90, y - 60, x + 90, y + 110), 20, 110, fill=(120, 170, 200), width=16)


def art_sun(d, x, y):
    for a in range(0, 360, 20):
        r = math.radians(a)
        d.line((x + math.cos(r) * 150, y + math.sin(r) * 150, x + math.cos(r) * 230, y + math.sin(r) * 230), fill=(250, 214, 80), width=18)
    d.ellipse((x - 120, y - 120, x + 120, y + 120), fill=(250, 214, 80))


def console_panel():
    im, d = canvas(2048, 900, (92, 100, 96))
    d.rounded_rectangle((20, 20, 2028, 880), 18, outline=(50, 54, 52), width=6)
    center(d, (1024, 80), "HAVUZ POMPA KUMANDASI   P-04", font(BOLD, 70), (226, 222, 204), 6)
    names = ["DOLDUR", "DENGE", "BOŞALT"]
    for i, n in enumerate(names):
        x = 420 + i * 604
        d.rounded_rectangle((x - 220, 520, x + 220, 850), 14, outline=(200, 196, 180), width=5)
        center(d, (x, 800), n, font(BOLD, 64), (226, 222, 204), 4)
    for i in range(3):
        x = 420 + i * 604
        d.ellipse((x - 180, 140, x + 180, 500), fill=(40, 42, 42))
    return save(scratches(grime(im, 0.3, 12), 120, (150, 150, 140, 80)), "pompa_panel")


def metro_map():
    im, d = canvas(2048, 256, (232, 230, 220))
    d.rectangle((0, 0, 2048, 24), fill=(150, 34, 38))
    stops = ["KUYU", "TERSİNE", "ARA DURAK", "SON DURAK", "ÖNCEKİ", "DEPO", "KUYU"]
    y = 150
    d.line((120, y, 1928, y), fill=(150, 34, 38), width=18)
    for i, s in enumerate(stops):
        x = 120 + i * (1808 / (len(stops) - 1))
        d.ellipse((x - 20, y - 20, x + 20, y + 20), fill=(240, 238, 230), outline=(30, 30, 30), width=7)
        center(d, (min(max(x, 90), 1958), y - 58 if i % 2 == 0 else y + 60), s, font(BOLD, 44), (30, 30, 30))
    return save(grime(im, 0.16, 13), "metro_hat")


def ad(name, base, title, line, color):
    im, d = canvas(1024, 512, base)
    d.ellipse((620, 60, 1000, 440), fill=color)
    d.text((56, 150), title, font=fit(d, title, BOLD, 120, 620), fill=(240, 236, 224), anchor="lm")
    d.text((56, 262), line, font=fit(d, line, REG, 52, 560), fill=(220, 216, 200), anchor="lm")
    d.rectangle((56, 330, 300, 338), fill=color)
    return save(grime(im, 0.3, len(name)), name)


def paper(name, seed, lines=26, stamp=True):
    rnd = random.Random(seed)
    im, d = canvas(744, 1052, (226, 218, 194))
    d.text((70, 60), "EŞİK ENSTİTÜSÜ", font=font(TYPEB, 34), fill=(40, 36, 30))
    d.text((70, 104), f"DOSYA {rnd.randint(100, 999)}-{rnd.choice('ABCD')}", font=font(TYPE, 26), fill=(60, 54, 46))
    d.line((70, 146, 674, 146), fill=(60, 54, 46), width=3)
    y = 180
    for i in range(lines):
        x = 70
        end = 674 if rnd.random() < 0.8 else rnd.uniform(300, 600)
        while x < end:
            w = rnd.uniform(18, 84)
            shade = rnd.randint(50, 92)
            if rnd.random() < 0.06:
                d.rectangle((x, y - 2, x + w + 30, y + 16), fill=(18, 16, 14))
                x += w + 40
                continue
            for px in range(int(x), int(x + w), 9):
                h = rnd.choice((6, 8, 10, 12))
                d.rectangle((px, y + 12 - h, px + 5, y + 12), fill=(shade, shade - 6, shade - 14))
            x += w + 12
        y += 30
    if stamp:
        s = Image.new("RGBA", (340, 130), (0, 0, 0, 0))
        sd = ImageDraw.Draw(s)
        sd.rounded_rectangle((6, 6, 334, 124), 10, outline=(168, 34, 28, 210), width=8)
        sd.text((170, 66), "GİZLİ", font=font(BOLD, 92), fill=(168, 34, 28, 210), anchor="mm")
        s = s.rotate(rnd.uniform(8, 20), expand=True, resample=Image.BICUBIC)
        im.paste(s, (380, 860), s)
    return save(grime(im, 0.2, seed), name)


def book_pages():
    im, d = canvas(1400, 1000, (224, 214, 186))
    rnd = random.Random(9)
    d.rectangle((690, 0, 710, 1000), fill=(170, 156, 128))
    for page in (0, 1):
        ox = 50 + page * 700
        center(d, (ox + 300, 56), "KONUK KAYIT DEFTERİ", font(ELITE if False else TYPEB, 34), (60, 46, 34))
        for row in range(18):
            y = 110 + row * 48
            d.line((ox, y + 36, ox + 600, y + 36), fill=(150, 130, 104), width=2)
            if rnd.random() < 0.8:
                name = rnd.choice(["N. Kaya", "S. Aras", "Ekip 8", "M. Tuna", "D. Ersoy", "Bay K.", "—", "A. Deniz", "H. Soylu"])
                d.text((ox + 14, y - 8), name, font=font(HAND, 42), fill=(38, 40, 84))
                d.text((ox + 330, y - 8), str(rnd.randint(101, 466)), font=font(HAND, 42), fill=(38, 40, 84))
                d.text((ox + 470, y - 8), f"{rnd.randint(1, 30)}.11", font=font(HAND, 42), fill=(38, 40, 84))
    return save(grime(im, 0.22, 21), "defter")


def cassette_label():
    im, d = canvas(512, 160, (226, 220, 200))
    d.rectangle((0, 0, 512, 34), fill=(170, 60, 40))
    d.text((20, 90), "SAHA KAYDI", font=font(HAND, 64), fill=(30, 34, 80), anchor="lm")
    return save(im, "kaset_etiket")


def clock_face():
    im, d = canvas(1024, 1024, (232, 228, 214))
    d.ellipse((10, 10, 1014, 1014), outline=(40, 40, 38), width=14)
    for i in range(60):
        a = math.radians(i * 6)
        r1 = 430 if i % 5 == 0 else 456
        d.line((512 + math.sin(a) * 476, 512 - math.cos(a) * 476, 512 + math.sin(a) * r1, 512 - math.cos(a) * r1), fill=(30, 30, 30), width=16 if i % 5 == 0 else 6)
    for i in range(1, 13):
        a = math.radians(i * 30)
        center(d, (512 + math.sin(a) * 356, 512 - math.cos(a) * 356 - 6), str(i), font(BOLD, 128), (30, 30, 30))
    center(d, (512, 700), "EŞİK", font(MED, 56), (120, 116, 104), 10)
    return save(grime(im, 0.16, 15), "saat")


def machine_panel():
    im, d = canvas(1024, 512, (54, 58, 62))
    d.rounded_rectangle((14, 14, 1010, 498), 12, outline=(98, 102, 104), width=5)
    center(d, (512, 60), "ARALIK  /  ÇAPA  Mk.II", font(BOLD, 56), (226, 200, 130), 8)
    rnd = random.Random(4)
    for i in range(3):
        d.rounded_rectangle((60 + i * 320, 110, 330 + i * 320, 300), 8, fill=(14, 26, 24), outline=(120, 122, 120), width=4)
        pts = [(66 + i * 320 + k * 6, 205 + math.sin(k * 0.35 + i) * 50 * rnd.uniform(0.4, 1)) for k in range(43)]
        d.line(pts, fill=(90, 220, 170), width=4)
    for i in range(10):
        x = 90 + i * 94
        d.ellipse((x - 26, 360, x + 26, 412), fill=(26, 26, 26), outline=(140, 140, 136), width=4)
        d.line((x, 386, x + rnd.uniform(-16, 16), 366), fill=(230, 230, 220), width=6)
        center(d, (x, 446), rnd.choice(["FAZ", "KAZ", "EŞK", "REZ", "SIF"]), font(MED, 28), (200, 198, 186))
    return save(grime(im, 0.25, 16), "capa_panel")


def build_all():
    keypad()
    keycard()
    elevator_panel()
    exit_sign("tr", "cikis_tr")
    exit_sign("en", "cikis_en")
    gauge()
    hazard()
    triangle_sign()
    can_label("corba", (196, 60, 40), (112, 22, 18), "DOMATES ÇORBASI", "Isıt ve unut", "YUVA", art_tomato)
    can_label("seftali", (240, 204, 120), (142, 74, 24), "ŞEFTALİ", "Hafif şurupta", "BAĞ EVİ", art_peach)
    can_label("misir", (120, 162, 96), (32, 70, 38), "TATLI MISIR", "Kendi suyunda", "TARLA", art_corn)
    box_label("gevrek", (70, 116, 170), (22, 40, 92), "HALKA", "Bal aromalı mısır halkası", "SABAH", art_rings)
    box_label("sut", (232, 236, 238), (30, 74, 122), "SÜT", "Yarım yağlı  1 L", "AK DERE", art_drop, (512, 1024))
    box_label("deterjan", (56, 128, 178), (16, 50, 100), "BEYAZ GÜN", "Çamaşır deterjanı", "PIRIL", art_sun, (700, 900))
    box_label("su", (120, 180, 206), (18, 76, 120), "KAYNAK", "Doğal kaynak suyu", "0,5 L", art_drop, (900, 700))
    box_label("cips", (206, 64, 40), (90, 20, 18), "ÇITIR", "Tuzlu patates dilimleri", "GECE YARISI", art_sun, (700, 1024))
    console_panel()
    metro_map()
    ad("reklam1", (32, 58, 72), "EVE DÖN", "Her hat eve çıkar.", (212, 150, 60))
    ad("reklam2", (84, 34, 40), "UYUMA", "Son durağı kaçırma.", (200, 190, 170))
    for i in range(3):
        paper(f"kagit{i + 1}", 30 + i, 26 - i * 5, i != 1)
    book_pages()
    cassette_label()
    clock_face()
    machine_panel()


if __name__ == "__main__":
    build_all()
