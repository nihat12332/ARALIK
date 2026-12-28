"""Oyundaki levha, belge, işaret ve portre görsellerini üretir."""
import json
import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont
from scipy import ndimage

W = Path(__file__).resolve().parents[1]
OUT = W / "Assets/Resources/Signs"
FONTS = W / "Assets/Resources/UI/Fonts"
LABELS = W / "Tools/labels"
OUT.mkdir(parents=True, exist_ok=True)


def font(name, size):
    return ImageFont.truetype(str(FONTS / f"{name}.ttf"), size)


def noise(width, height, beta=1.7, seed=1):
    """1/f^beta gürültü, 0..1."""
    rng = np.random.default_rng(seed)
    fy = np.fft.fftfreq(height)[:, None]
    fx = np.fft.rfftfreq(width)[None, :]
    radius = np.sqrt(fx * fx + fy * fy)
    radius[0, 0] = 1
    spectrum = (rng.normal(size=radius.shape) + 1j * rng.normal(size=radius.shape)) / radius ** (beta / 2 + 0.5)
    spectrum[0, 0] = 0
    field = np.fft.irfft2(spectrum, s=(height, width))
    field -= field.min()
    return field / field.max()


def wear(image, seed=1, dirt=0.35, scratches=14, fade=0.12):
    """Levhayı yıllandırır: solma, kir, çizik, kenar aşınması."""
    rng = np.random.default_rng(seed)
    a = np.asarray(image.convert("RGB")).astype(np.float32) / 255
    h, w = a.shape[:2]
    big = noise(w, h, 2.0, seed)
    fine = noise(w, h, 1.0, seed + 1)
    a = a * (1 - fade) + a.mean((0, 1)) * fade
    stain = np.clip((big - 0.52) * 3.2, 0, 1) * dirt
    a = a * (1 - stain[..., None] * np.array([0.45, 0.55, 0.72]))
    a *= (0.90 + 0.20 * fine)[..., None]
    yy, xx = np.mgrid[0:h, 0:w]
    edge = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy)) / (min(h, w) * 0.06)
    rim = np.clip(1 - edge + (fine - 0.5) * 1.3, 0, 1)
    a = a * (1 - rim[..., None] * 0.35)
    out = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
    draw = ImageDraw.Draw(out, "RGBA")
    for _ in range(scratches):
        x, y = rng.uniform(0, w), rng.uniform(0, h)
        angle = rng.uniform(0, math.pi)
        length = rng.uniform(0.04, 0.25) * w
        tone = 235 if rng.random() < 0.5 else 25
        draw.line([(x, y), (x + math.cos(angle) * length, y + math.sin(angle) * length)], fill=(tone, tone, tone, 55), width=1)
    return out


def fit(draw, text, name, box_width, size):
    while size > 10:
        f = font(name, size)
        if draw.textlength(text, font=f) <= box_width:
            return f
        size -= 2
    return font(name, size)


def plaque(name, lines, size, back, ink, border=None, weight="BarlowCondensed-SemiBold", seed=1, icon=None, dirt=0.35, align="center", scale=1.0):
    """Kenarlıklı düz levha. lines: metin ya da metin listesi."""
    w, h = size
    image = Image.new("RGB", (w * 2, h * 2), back)
    draw = ImageDraw.Draw(image)
    if border:
        m = int(min(w, h) * 0.09)
        draw.rounded_rectangle([m, m, w * 2 - m, h * 2 - m], int(m * 1.2), outline=border, width=max(3, int(m * 0.42)))
    lines = [lines] if isinstance(lines, str) else lines
    left = 0
    if icon:
        s = int(h * 1.35)
        left = int(h * 1.75)
        icon(draw, int(h * 0.32), int((h * 2 - s) / 2), s, ink)
    area = (w * 2 - left) * 0.86
    each = h * 2 * 0.80 / len(lines) * scale
    y = h - each * len(lines) / 2
    for line in lines:
        f = fit(draw, line, weight, area, int(each * 0.95))
        bbox = draw.textbbox((0, 0), line, font=f)
        x = left + (w * 2 - left - (bbox[2] - bbox[0])) / 2 if align == "center" else left + w * 0.14
        draw.text((x - bbox[0], y + (each - (bbox[3] - bbox[1])) / 2 - bbox[1]), line, font=f, fill=ink)
        y += each
    image = image.resize((w, h), Image.LANCZOS)
    wear(image, seed, dirt).save(OUT / f"{name}.png")


def bolt(draw, x, y, s, ink):
    points = [(0.56, 0.02), (0.20, 0.55), (0.46, 0.55), (0.36, 0.98), (0.80, 0.40), (0.53, 0.40), (0.70, 0.02)]
    draw.polygon([(x + a * s, y + b * s) for a, b in points], fill=ink)


def triangle(draw, x, y, s, ink):
    draw.polygon([(x + s * 0.5, y + s * 0.08), (x + s * 0.98, y + s * 0.92), (x + s * 0.02, y + s * 0.92)], outline=ink, width=int(s * 0.07))
    draw.line([(x + s * 0.5, y + s * 0.36), (x + s * 0.5, y + s * 0.64)], fill=ink, width=int(s * 0.09))
    draw.ellipse([x + s * 0.45, y + s * 0.70, x + s * 0.55, y + s * 0.80], fill=ink)


def arrow(direction):
    def paint(draw, x, y, s, ink):
        a = math.radians(direction)
        shape = [(-0.42, -0.10), (0.06, -0.10), (0.06, -0.34), (0.46, 0.0), (0.06, 0.34), (0.06, 0.10), (-0.42, 0.10)]
        draw.polygon([(x + s * (0.5 + px * math.cos(a) - py * math.sin(a)), y + s * (0.5 + px * math.sin(a) + py * math.cos(a))) for px, py in shape], fill=ink)
    return paint


BONE = (226, 219, 198)
INK = (34, 31, 27)
RED = (158, 42, 32)
BLUE = (32, 62, 98)
GREEN = (28, 92, 60)
YELLOW = (214, 172, 44)
STEEL = (150, 152, 146)


def both(name, tr, en, *args, **options):
    plaque(name + "_tr", tr, *args, **options)
    plaque(name + "_en", en, *args, **options)


def plaques():
    both("levha_asansor", "ASANSÖR", "ELEVATOR", (512, 128), BONE, INK, INK, seed=2)
    both("levha_elektrik", "ELEKTRİK ODASI", "ELECTRICAL ROOM", (448, 144), YELLOW, INK, INK, icon=bolt, seed=3)
    both("levha_yuk", "YÜK ASANSÖRÜ", "FREIGHT LIFT", (640, 128), YELLOW, INK, INK, seed=4)
    both("levha_jenerator", "JENERATÖR", "GENERATOR", (512, 128), YELLOW, INK, INK, icon=bolt, seed=5)
    both("levha_gaz", ["GAZ BİRİKMESİ", "MASKE TAKINIZ"], ["GAS HAZARD", "WEAR A MASK"], (512, 200), YELLOW, INK, INK, icon=triangle, seed=6)
    both("levha_depo", "DEPO", "STORAGE", (384, 128), STEEL, INK, INK, seed=7)
    both("levha_pano", "DAĞITIM PANOSU", "BREAKER PANEL", (512, 112), RED, BONE, BONE, seed=8)
    both("levha_kazan", "KAZAN DAİRESİ", "BOILER ROOM", (560, 128), RED, BONE, BONE, seed=9)
    both("levha_buhar", ["DİKKAT", "SICAK BUHAR"], ["CAUTION", "HOT STEAM"], (448, 192), YELLOW, INK, INK, icon=triangle, seed=10)
    both("levha_tahliye", ["TAHLİYE VANASI", "İKİ KİŞİYLE AÇINIZ"], ["RELEASE VALVE", "TWO PERSONS REQUIRED"], (640, 192), RED, BONE, BONE, seed=11)
    both("levha_pompa", "POMPA ODASI", "PUMP ROOM", (512, 128), BLUE, BONE, BONE, seed=12)
    both("levha_derin", ["DERİN SU", "4,0 m"], ["DEEP WATER", "4.0 m"], (384, 224), BLUE, BONE, BONE, seed=13)
    both("levha_kosma", ["KOŞMAYINIZ", "SESSİZ OLUNUZ"], ["NO RUNNING", "KEEP QUIET"], (512, 224), BLUE, BONE, BONE, seed=14)
    both("levha_tahliyekapi", "TAHLİYE KAPISI", "DRAINAGE GATE", (560, 128), BLUE, BONE, BONE, seed=15)
    both("levha_resepsiyon", "RESEPSİYON", "RECEPTION", (640, 144), (58, 34, 24), (206, 170, 96), (206, 170, 96), weight="CourierPrime-Bold", seed=16, dirt=0.2)
    both("levha_kat", "3. KAT", "3rd FLOOR", (320, 144), (58, 34, 24), (206, 170, 96), (206, 170, 96), weight="CourierPrime-Bold", seed=17, dirt=0.2)
    both("levha_rahatsiz", ["LÜTFEN", "RAHATSIZ ETMEYİN"], ["PLEASE", "DO NOT DISTURB"], (256, 384), (122, 32, 30), BONE, BONE, seed=18, scale=0.5)
    both("levha_cikiskepenk", "ÇIKIŞ", "EXIT", (512, 160), GREEN, BONE, BONE, seed=19)
    both("levha_personel", "YALNIZ PERSONEL", "STAFF ONLY", (512, 128), RED, BONE, BONE, seed=20)
    both("levha_soguk", ["SOĞUK HAVA DEPOSU", "-24 °C"], ["COLD STORAGE", "-24 °C"], (560, 192), BLUE, BONE, BONE, seed=21)
    both("levha_mudur", "MÜDÜR", "MANAGER", (320, 112), BONE, INK, INK, seed=22)
    both("levha_peron", ["PERON 1", "ESKİ LİMAN YÖNÜ"], ["PLATFORM 1", "TO OLD HARBOUR"], (768, 208), BLUE, BONE, None, icon=arrow(0), seed=23)
    both("levha_trafo", "TRAFO MERKEZİ", "SUBSTATION", (512, 128), YELLOW, INK, INK, icon=bolt, seed=24)
    both("levha_ray", ["ÖLÜM TEHLİKESİ", "RAYLARA İNMEYİNİZ"], ["DANGER OF DEATH", "KEEP OFF THE TRACKS"], (640, 208), YELLOW, INK, INK, icon=bolt, seed=25)
    both("levha_cikis_ok", "ÇIKIŞ", "WAY OUT", (512, 144), GREEN, BONE, BONE, icon=arrow(0), seed=26)
    both("levha_cikis_sol", "ÇIKIŞ", "WAY OUT", (512, 144), GREEN, BONE, BONE, icon=arrow(180), seed=27)
    both("levha_satilik", ["SATILIK", "EVİNİZ SİZİ BEKLİYOR"], ["FOR SALE", "YOUR HOME IS WAITING"], (512, 320), BONE, RED, RED, seed=28)
    both("levha_sokak", "HUZUR SOKAĞI", "TRANQUIL STREET", (640, 128), BLUE, BONE, BONE, seed=29)
    both("levha_lab", ["EŞİK ENSTİTÜSÜ", "PROJE ARALIK"], ["THRESHOLD INSTITUTE", "PROJECT ARALIK"], (640, 208), BONE, BLUE, BLUE, seed=30)
    both("levha_cekirdek", "ÇEKİRDEK", "CORE", (512, 128), RED, BONE, BONE, seed=31)
    both("levha_merdiven", "MERDİVEN", "STAIRS", (448, 128), GREEN, BONE, BONE, icon=arrow(90), seed=32)
    both("levha_liman", "ESKİ LİMAN", "OLD HARBOUR", (1024, 160), BLUE, BONE, None, seed=33)
    both("levha_enstitu", "ENSTİTÜ", "INSTITUTE", (1024, 160), BLUE, BONE, None, seed=34)
    aisles_tr = ["KONSERVE", "KURU GIDA", "İÇECEK", "TEMİZLİK", "SÜT ÜRÜNLERİ", "ATIŞTIRMALIK", "KAYIP EŞYA", "SONSUZLUK"]
    aisles_en = ["CANNED FOOD", "DRY GOODS", "DRINKS", "CLEANING", "DAIRY", "SNACKS", "LOST ITEMS", "ETERNITY"]
    for i, (tr, en) in enumerate(zip(aisles_tr, aisles_en), 1):
        both(f"reyon_{i}", [str(i), tr], [str(i), en], (512, 256), (176, 38, 30), (244, 232, 200), None, seed=40 + i, dirt=0.25)


def digits():
    for i in range(10):
        plaque(f"rakam_{i}", str(i), (192, 192), BONE, INK, INK, seed=60 + i)
        brass = Image.new("RGB", (192, 256), (118, 88, 42))
        draw = ImageDraw.Draw(brass)
        draw.rounded_rectangle([6, 6, 186, 250], 10, outline=(64, 45, 20), width=4)
        f = font("CourierPrime-Bold", 210)
        box = draw.textbbox((0, 0), str(i), font=f)
        draw.text(((192 - box[2] - box[0]) / 2, (256 - box[3] - box[1]) / 2), str(i), font=f, fill=(34, 22, 10))
        wear(brass, 80 + i, 0.3).save(OUT / f"pirinc_{i}.png")
        tile = Image.new("RGB", (256, 256), (206, 216, 212))
        draw = ImageDraw.Draw(tile)
        f = font("BarlowCondensed-SemiBold", 210)
        box = draw.textbbox((0, 0), str(i), font=f)
        draw.text(((256 - box[2] - box[0]) / 2, (256 - box[3] - box[1]) / 2), str(i), font=f, fill=(18, 58, 84))
        for k in range(0, 257, 64):
            draw.line([(k, 0), (k, 256)], fill=(142, 150, 146), width=3)
            draw.line([(0, k), (256, k)], fill=(142, 150, 146), width=3)
        wear(tile, 100 + i, 0.3).save(OUT / f"fayans_{i}.png")
    for i, roman in enumerate(["I", "II", "III", "IV"], 1):
        plaque(f"sira_{i}", roman, (192, 192), BONE, RED, RED, weight="CourierPrime-Bold", seed=120 + i)


def sheet(seed, lines=0):
    """Sararmış kâğıt; lines > 0 ise uzaktan yazı gibi görünen satırlar."""
    w, h = 724, 1024
    rng = np.random.default_rng(seed)
    base = np.array([0.86, 0.80, 0.665], np.float32)
    a = np.ones((h, w, 3), np.float32) * base
    a *= (0.90 + 0.2 * noise(w, h, 1.4, seed))[..., None]
    fibre = ndimage.gaussian_filter(rng.normal(size=(h, w)), (0.6, 2.2))
    a *= (1 + fibre * 0.05)[..., None]
    yy, xx = np.mgrid[0:h, 0:w]
    edge = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy))
    burn = np.clip(1 - edge / (40 + 60 * noise(w, h, 2.2, seed + 3)), 0, 1)
    a *= 1 - burn[..., None] * np.array([0.22, 0.32, 0.48])
    for _ in range(3):
        cx, cy, r = rng.uniform(0.1, 0.9) * w, rng.uniform(0.1, 0.9) * h, rng.uniform(60, 130)
        d = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
        ring = np.exp(-((d - r) / 5.0) ** 2) * 0.22 + (d < r) * 0.05
        a *= 1 - ring[..., None] * np.array([0.5, 0.75, 1.0]) * rng.uniform(0.3, 1)
    for fold in (0.5,):
        line = np.exp(-((yy - h * fold) / 1.8) ** 2) * 0.16 - np.exp(-((yy - h * fold - 4) / 2.5) ** 2) * 0.06
        a *= 1 - line[..., None]
    image = Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))
    if lines:
        draw = ImageDraw.Draw(image, "RGBA")
        y = 90
        draw.text((90, y), "EŞİK ENSTİTÜSÜ", font=font("CourierPrime-Bold", 30), fill=(40, 34, 26, 220))
        y += 66
        words = "saha ekip kapı duvar saat lamba koridor sıfır ölçüm yankı kat ışık ses rapor çapa eşik aralık not tarih".split()
        while y < h - 110:
            line = " ".join(rng.choice(words) for _ in range(rng.integers(5, 9)))[:44]
            draw.text((90, y), line, font=font("CourierPrime-Regular", 23), fill=(44, 38, 30, 200))
            y += 34
            if rng.random() < 0.14:
                y += 30
        if seed % 2:
            draw.ellipse([w - 260, h - 260, w - 110, h - 110], outline=(130, 34, 30, 170), width=6)
            draw.text((w - 236, h - 206), "GİZLİ", font=font("CourierPrime-Bold", 36), fill=(130, 34, 30, 170))
    return image


def papers():
    for i in range(1, 4):
        sheet(200 + i, 1).save(OUT / f"kagit{i}.png")
        sheet(210 + i).save(OUT / f"kagit{i}_bos.png")


def marks():
    size = 512
    rng = np.random.default_rng(5)
    image = Image.new("L", (size, size), 0)
    draw = ImageDraw.Draw(image)
    draw.line([(256, 440), (256, 120)], fill=255, width=46)
    draw.line([(256, 96), (138, 236)], fill=255, width=46)
    draw.line([(256, 96), (374, 236)], fill=255, width=46)
    a = np.asarray(image.filter(ImageFilter.GaussianBlur(7))).astype(np.float32) / 255
    grain = noise(size, size, 0.6, 9)
    a = np.clip((a + (grain - 0.5) * 0.7 - 0.32) * 4, 0, 1)
    for _ in range(5):
        x = int(rng.uniform(150, 360))
        y = int(rng.uniform(160, 420))
        length = int(rng.uniform(40, 110))
        for k in range(length):
            half = max(1, int(5 * (1 - k / length)))
            if y + k < size and a[min(y, size - 1), x] > 0.4:
                a[y + k, x - half:x + half] = np.maximum(a[y + k, x - half:x + half], 0.9 - k / length * 0.4)
    out = np.dstack([np.ones((size, size, 3), np.float32), a])
    Image.fromarray((out * 255).astype(np.uint8), "RGBA").save(OUT / "isaret_ok.png")


FACES = {
    "124089": (.5, .31), "152263": (.42, .19), "139730": (.42, .25), "119701": (.42, .33), "122348": (.47, .37), "127573": (.45, .30),
    "97176": (.42, .37), "143206": (.42, .28), "97167": (.47, .2), "124676": (.47, .17), "128394": (.4, .25), "146469": (.45, .3),
    "125951": (.48, .34), "137335": (.4, .37), "122158": (.45, .3), "95286": (.5, .37), "147447": (.55, .38), "125895": (.5, .22), "97191": (.5, .24),
}


def portraits():
    """Kamu malı portrelerin yüzlerini girdapla siler."""
    folder = W / "dl/extra/portraits"
    done = []
    for index, (key, (fx, fy)) in enumerate(FACES.items(), 1):
        path = folder / f"{key}.jpg"
        if not path.exists():
            continue
        image = Image.open(path).convert("RGB")
        w, h = image.size
        want = 0.70
        if w / h > want:
            cut = int(h * want)
            left = int(np.clip(fx * w - cut / 2, 0, w - cut))
            image = image.crop((left, 0, left + cut, h))
            cx = (fx * w - left) / cut
            cy = fy
        else:
            cut = int(w / want)
            top = int(np.clip(fy * h - cut * 0.36, 0, h - cut))
            image = image.crop((0, top, w, top + cut))
            cx = fx
            cy = (fy * h - top) / cut
        image = image.resize((448, 640), Image.LANCZOS)
        a = np.asarray(image).astype(np.float32) / 255
        yy, xx = np.mgrid[0:640, 0:448].astype(np.float32)
        px, py = cx * 448, cy * 640
        rx, ry = 88.0, 112.0
        d = np.sqrt(((xx - px) / rx) ** 2 + ((yy - py) / ry) ** 2)
        k = np.clip(1.25 - d, 0, 1) ** 1.3
        rng = np.random.default_rng(int(key))
        turn = k * rng.uniform(3.4, 6.2) * (1 if rng.random() < 0.5 else -1)
        dx, dy = xx - px, yy - py
        sx = px + dx * np.cos(turn) - dy * np.sin(turn)
        sy = py + (dx * np.sin(turn) + dy * np.cos(turn)) * (1 + 0.5 * k)
        swirled = np.dstack([ndimage.map_coordinates(a[..., c], [sy, sx], order=1, mode="reflect") for c in range(3)])
        smooth = np.dstack([ndimage.gaussian_filter(swirled[..., c], (16, 3)) for c in range(3)])
        mask = np.clip(k * 2.0, 0, 1)[..., None]
        out = swirled * (1 - mask * 0.7) + smooth * mask * 0.7
        out = out * 0.80 + 0.012
        crack = noise(448, 640, 0.7, int(key) % 9999)
        out *= (0.94 + 0.1 * crack)[..., None]
        Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).save(OUT / f"portre_{len(done) + 1}.jpg", quality=92)
        done.append(key)
    return done


def posters():
    for name, target in (("reklam1", "afis_1"), ("reklam2", "afis_2"), ("metro_hat", "metro_hat")):
        source = LABELS / f"{name}.png"
        if source.exists():
            image = Image.open(source).convert("RGB")
            scale = 1024 / max(image.size)
            image = image.resize((int(image.width * scale), int(image.height * scale)), Image.LANCZOS)
            wear(image, 300 + len(name), 0.35).save(OUT / f"{target}.png")


def cutout(name, size, paint, seed, strength=0.55, ink=(222, 220, 208)):
    """Yıpranmış boya: paint(draw) beyaz çizer, sonuç saydam zeminli görseldir."""
    w, h = size
    mask = Image.new("L", (w * 2, h * 2), 0)
    paint(ImageDraw.Draw(mask), w * 2, h * 2)
    cover = np.asarray(mask.resize((w, h), Image.LANCZOS)).astype(np.float32) / 255
    rough = noise(w, h, 0.9, seed) * 0.6 + noise(w, h, 2.0, seed + 1) * 0.4
    keep = np.clip((rough - (strength - 0.35)) * 7.0, 0, 1)
    alpha = cover * keep
    tone = 0.75 + 0.35 * noise(w, h, 1.2, seed + 2)
    colour = np.clip(np.array(ink, np.float32)[None, None, :] / 255 * tone[..., None], 0, 1)
    image = np.dstack([colour, alpha])
    Image.fromarray((image * 255).astype(np.uint8), "RGBA").save(OUT / f"{name}.png")


def extras():
    colours = {"a": YELLOW, "b": YELLOW, "c": YELLOW, "d": (52, 104, 158), "e": (52, 104, 158), "f": (52, 104, 158), "g": (52, 104, 158), "h": (52, 104, 158)}
    for index, (letter, back) in enumerate(colours.items()):
        plaque(f"kolon_{letter}", letter.upper(), (320, 384), back, INK if back == YELLOW else BONE, None, seed=400 + index, dirt=0.55, scale=1.15)

    def slot(d, w, h):
        t = int(w * 0.045)
        d.rectangle([0, int(h * 0.02), t, h], fill=255)
        d.rectangle([w - t, int(h * 0.02), w, h], fill=255)
    cutout("park_yeri", (512, 952), slot, 420, 0.62)

    def ahead(d, w, h):
        d.polygon([(w * 0.5, 0), (w * 0.98, h * 0.34), (w * 0.64, h * 0.34), (w * 0.64, h), (w * 0.36, h), (w * 0.36, h * 0.34), (w * 0.02, h * 0.34)], fill=255)
    cutout("yer_ok", (256, 680), ahead, 430, 0.6)

    def edge_line(d, w, h):
        d.rectangle([0, 0, w, h], fill=255)
    cutout("cizgi_sari", (1024, 64), edge_line, 440, 0.55, (206, 160, 38))
    cutout("cizgi_beyaz", (1024, 64), edge_line, 450, 0.55)

    # tactile strip along the edge of a platform
    strip = Image.new("RGB", (1024, 128), (196, 154, 44))
    d = ImageDraw.Draw(strip)
    for y in range(4):
        for x in range(32):
            cx, cy = 16 + x * 32, 16 + y * 32
            d.ellipse([cx - 9, cy - 9, cx + 9, cy + 9], fill=(224, 184, 72), outline=(142, 106, 26))
    wear(strip, 460, 0.6).save(OUT / "serit_sari.png")

    for number, text in enumerate(["0,9 m", "1,8 m", "3,6 m"]):
        for language, value in (("tr", text), ("en", text.replace(",", "."))):
            tile = Image.new("RGB", (512, 256), (222, 226, 222))
            d = ImageDraw.Draw(tile)
            f = font("BarlowCondensed-SemiBold", 190)
            box = d.textbbox((0, 0), value, font=f)
            d.text(((512 - box[2] - box[0]) / 2, (256 - box[3] - box[1]) / 2), value, font=f, fill=(24, 58, 98))
            for x in range(0, 513, 128):
                d.line([(x, 0), (x, 256)], fill=(168, 172, 168), width=4)
            for y in range(0, 257, 128):
                d.line([(0, y), (512, y)], fill=(168, 172, 168), width=4)
            wear(tile, 470 + number, 0.3).save(OUT / f"derinlik_{number + 1}_{language}.png")

    both("hat_kirmizi", "KIRMIZI HAT", "RED LINE", (448, 112), RED, BONE, BONE, seed=480)
    both("hat_mavi", "MAVİ HAT", "BLUE LINE", (448, 112), BLUE, BONE, BONE, seed=481)
    both("hat_sari", "SARI HAT", "YELLOW LINE", (448, 112), YELLOW, INK, INK, seed=482)
    both("levha_servis", "SERVİS KAPAĞI", "SERVICE HATCH", (560, 128), YELLOW, INK, INK, seed=483)
    both("levha_bekci", "GÜVENLİK", "SECURITY", (448, 128), BLUE, BONE, BONE, seed=484)
    both("levha_kasa", "KASALAR", "CHECKOUT", (640, 160), (176, 38, 30), (244, 232, 200), None, seed=485, dirt=0.25)
    both("levha_deposu", "DEPO - PERSONEL", "STOCK ROOM - STAFF", (640, 128), STEEL, INK, INK, seed=486)
    both("levha_kapali", "KAPALI", "CLOSED", (320, 128), BONE, RED, RED, seed=487)
    both("levha_peron2", ["PERON 2", "ENSTİTÜ YÖNÜ"], ["PLATFORM 2", "TO INSTITUTE"], (768, 208), BLUE, BONE, None, icon=arrow(180), seed=488)
    both("levha_bakim", "BAKIM CEBİ", "MAINTENANCE BAY", (512, 128), YELLOW, INK, INK, seed=489)
    both("levha_makas", "MAKAS KOLU", "SWITCH LEVER", (512, 128), RED, BONE, BONE, seed=490)
    both("levha_denge", "DENGELEYİCİ", "STABILISER", (512, 128), BONE, BLUE, BLUE, seed=491)
    both("levha_soyunma", "SOYUNMA ODASI", "CHANGING ROOM", (560, 128), BLUE, BONE, BONE, seed=492)
    both("levha_dus", "DUŞLAR", "SHOWERS", (384, 128), BLUE, BONE, BONE, seed=493)
    both("levha_restoran", "RESTORAN", "RESTAURANT", (640, 144), (58, 34, 24), (206, 170, 96), (206, 170, 96), weight="CourierPrime-Bold", seed=494, dirt=0.2)
    both("levha_asansorotel", "ASANSÖR", "ELEVATOR", (512, 128), (58, 34, 24), (206, 170, 96), (206, 170, 96), weight="CourierPrime-Bold", seed=495, dirt=0.2)


if __name__ == "__main__":
    plaques()
    digits()
    papers()
    marks()
    posters()
    extras()
    print(portraits())
