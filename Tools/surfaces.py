
"""Packs downloaded CC0 surfaces into Base(RGB)+Roughness(A) and Normal maps, and builds the authored patterns."""
import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "Assets" / "Art" / "Surfaces"
GLOBAL = ROOT / "Assets" / "Resources" / "Global"


def field(size, beta, seed, low=1.0, high=None, stretch=(1.0, 1.0)):
    """Periodic gaussian noise with a power-law spectrum, normalised to 0..1."""
    rng = np.random.default_rng(seed)
    spectrum = np.fft.rfft2(rng.standard_normal((size, size)))
    ky = np.fft.fftfreq(size)[:, None] * size * stretch[1]
    kx = np.fft.rfftfreq(size)[None, :] * size * stretch[0]
    k = np.sqrt(kx * kx + ky * ky)
    k[0, 0] = 1.0
    amplitude = k ** (-beta / 2.0)
    amplitude[k < low] = 0.0
    if high:
        amplitude *= np.exp(-(k / high) ** 2)
    amplitude[0, 0] = 0.0
    result = np.fft.irfft2(spectrum * amplitude, s=(size, size))
    lo, hi = np.percentile(result, [0.5, 99.5])
    return np.clip((result - lo) / (hi - lo), 0.0, 1.0).astype(np.float32)


def smooth(edge0, edge1, x):
    t = np.clip((x - edge0) / (edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def mix(a, b, t):
    if np.ndim(t) == 2 and (np.ndim(a) == 3 or np.ndim(b) == 3 or np.ndim(a) == 1 or np.ndim(b) == 1):
        t = t[..., None]
    return a * (1.0 - t) + b * t


def load(path, size, double=False):
    picture = Image.open(path)
    if picture.mode not in ("RGB", "L"):
        picture = picture.convert("RGB")
    if double:
        picture = picture.resize((size, size // 2), Image.LANCZOS)
        full = Image.new(picture.mode, (size, size))
        full.paste(picture, (0, 0))
        full.paste(picture, (0, size // 2))
        picture = full
    else:
        picture = picture.resize((size, size), Image.LANCZOS)
    data = np.asarray(picture, dtype=np.float32) / 255.0
    return data


def channel(data):
    return data if data.ndim == 2 else data[..., 0]


def normal_from_height(height, strength):
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * strength
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * strength
    n = np.stack([-dx, dy, np.ones_like(height)], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True)


def blend_normals(a, b):
    n = np.stack([a[..., 0] + b[..., 0], a[..., 1] + b[..., 1], a[..., 2] * b[..., 2]], -1)
    return n / np.linalg.norm(n, axis=-1, keepdims=True)


def decode(rgb):
    n = rgb[..., :3] * 2.0 - 1.0
    n[..., 2] = np.sqrt(np.clip(1.0 - n[..., 0] ** 2 - n[..., 1] ** 2, 0.02, 1.0))
    return n


def hue_shift_to(color, target, amount):
    grey = color.mean(-1, keepdims=True)
    return mix(color, grey * np.array(target, dtype=np.float32), amount)


def write(key, color, rough, normal):
    OUT.mkdir(parents=True, exist_ok=True)
    rgba = np.concatenate([np.clip(color, 0, 1), np.clip(rough, 0.03, 1.0)[..., None]], -1)
    Image.fromarray((rgba * 255 + 0.5).astype(np.uint8), "RGBA").save(OUT / f"{key}_B.png")
    packed = np.clip(normal * 0.5 + 0.5, 0, 1)
    Image.fromarray((packed * 255 + 0.5).astype(np.uint8), "RGB").save(OUT / f"{key}_N.png")


def office_wallpaper(size, base_normal):
    """2.4 m tile: tone on tone stripes with a chain of lozenges; aged paper, no copied motif."""
    metres = 2.4
    y, x = np.mgrid[0:size, 0:size].astype(np.float32) / size * metres
    fibre = field(size, 1.0, 11, low=40)
    tone = field(size, 2.2, 12, low=1)
    period = 0.15
    phase = (x / period) % 1.0
    wide = smooth(0.02, 0.05, phase) * (1 - smooth(0.52, 0.55, phase))
    lines = np.exp(-((phase - 0.62) / 0.012) ** 2) + np.exp(-((phase - 0.93) / 0.012) ** 2)
    u = (phase - 0.285) * period
    row = 0.12
    v = ((y / row) % 1.0 - 0.5) * row
    lozenge = np.abs(u) / 0.021 + np.abs(v) / 0.040
    outline = np.exp(-((lozenge - 1.0) / 0.10) ** 2)
    core = 1.0 - smooth(0.42, 0.55, lozenge)
    v2 = (((y / row) + 0.5) % 1.0 - 0.5) * row
    dot = 1.0 - smooth(0.0045, 0.0062, np.sqrt(u * u + v2 * v2))
    motif = np.clip(outline * 0.8 + core * 0.55 + dot * 0.8, 0, 1) * wide
    base = np.array([0.80, 0.705, 0.415], dtype=np.float32)
    stripe = np.array([0.765, 0.660, 0.365], dtype=np.float32)
    ink = np.array([0.640, 0.530, 0.270], dtype=np.float32)
    color = mix(base, stripe, wide * 0.9)
    color = mix(color, ink, np.clip(lines * 0.45 + motif * 0.62, 0, 1))
    wear = field(size, 2.6, 13, low=2)
    color = mix(color, base * 1.03, smooth(0.62, 0.9, wear) * 0.55)
    seam = np.abs(((x + 0.013) % 0.60) - 0.0)
    seam_line = np.exp(-(seam / 0.0016) ** 2)
    seam_dirt = np.exp(-(seam / 0.018) ** 2) * field(size, 1.6, 15, low=3)
    color = mix(color, color * np.array([0.72, 0.66, 0.52]), np.clip(seam_line * 0.8 + seam_dirt * 0.35, 0, 1))
    drip = field(size, 1.9, 14, low=3, stretch=(1.0, 6.0))
    grime = smooth(0.66, 0.95, drip) * smooth(0.35, 0.8, tone)
    color = mix(color, color * np.array([0.80, 0.72, 0.55]), grime * 0.55)
    color = color * (0.955 + 0.09 * fibre[..., None]) * (0.93 + 0.14 * tone[..., None])
    rough = 0.80 - 0.10 * motif + 0.10 * (fibre - 0.5)
    height = motif * 0.35 + wide * 0.12 - seam_line * 0.9 + fibre * 0.16
    normal = blend_normals(normal_from_height(height, 1.1), mix(np.array([0, 0, 1.0]), base_normal, np.float32(0.35)))
    return color, rough, normal


def hotel_wallpaper(size, base_normal):
    """1.2 m tile ogee damask drawn from curves."""
    metres = 1.2
    y, x = np.mgrid[0:size, 0:size].astype(np.float32) / size * metres
    w, h = 0.30, 0.40
    def motif(ox, oy):
        u = ((x + ox) / w) % 1.0 - 0.5
        v = ((y + oy) / h) % 1.0 - 0.5
        edge = 0.25 + 0.235 * np.cos(v * 2 * math.pi)
        ogee = np.exp(-((np.abs(u) - edge * 0.98) / 0.014) ** 2) + 0.7 * np.exp(-((np.abs(u) - edge * 0.80) / 0.009) ** 2)
        r = np.sqrt((u * w / 0.075) ** 2 + ((v * h) / 0.115) ** 2) + 1e-5
        a = np.arctan2(u * w, -(v * h))
        petals = 0.62 + 0.26 * np.cos(5 * a) + 0.13 * np.cos(11 * a)
        flower = 1.0 - smooth(petals - 0.03, petals + 0.03, r)
        veins = np.exp(-((r - petals * 0.62) / 0.035) ** 2) + np.exp(-((np.abs(np.sin(2.5 * a)) - 0.03) / 0.07) ** 2) * (r > 0.12)
        bud = np.exp(-(((u * w) / 0.012) ** 2 + ((v * h - 0.135) / 0.022) ** 2))
        inside = np.abs(u) < edge * 0.80
        return np.clip(ogee, 0, 1), (flower * (1 - 0.65 * np.clip(veins, 0, 1)) + bud) * inside
    ogee_a, flower_a = motif(0.0, 0.0)
    ogee_b, flower_b = motif(w * 0.5, h * 0.5)
    pattern = np.clip(ogee_a * 0.9 + np.maximum(flower_a, flower_b), 0, 1)
    fibre = field(size, 0.8, 21, low=60)
    weave = 0.5 + 0.5 * np.sin(y / metres * 2 * math.pi * 300)
    tone = field(size, 2.4, 22)
    wear = field(size, 2.2, 23, low=3)
    ground = np.array([0.105, 0.165, 0.150], dtype=np.float32)
    gold = np.array([0.430, 0.350, 0.205], dtype=np.float32)
    amount = pattern * (0.86 - 0.62 * smooth(0.55, 0.92, wear))
    color = mix(ground, gold, amount)
    color *= (0.90 + 0.16 * fibre[..., None]) * (0.82 + 0.34 * tone[..., None]) * (0.96 + 0.05 * weave[..., None])
    rough = 0.74 - 0.30 * amount + 0.08 * (fibre - 0.5)
    height = pattern * 0.8 + fibre * 0.1 + weave * 0.03
    return color, rough, blend_normals(normal_from_height(height, 1.0), base_normal)


def hotel_carpet(size, source, source_normal):
    """1.6 m tile: overlapping fans in burgundy, navy and brass."""
    metres = 1.6
    y, x = np.mgrid[0:size, 0:size].astype(np.float32) / size * metres
    radius = 0.20
    color = np.zeros((size, size, 3), np.float32)
    height = np.zeros((size, size), np.float32)
    burgundy = np.array([0.300, 0.050, 0.062], np.float32)
    navy = np.array([0.050, 0.058, 0.115], np.float32)
    brass = np.array([0.470, 0.330, 0.140], np.float32)
    row_step = radius * 0.5
    rows = int(round(metres / row_step))
    for r in range(-3, rows + 3):
        cy = r * row_step
        shift = radius if r % 2 else 0.0
        u = ((x + shift + radius) % (2 * radius)) - radius
        v = y - cy
        d = np.sqrt(u * u + v * v)
        inside = (d < radius) & (v <= 0.0001)
        ring = d / radius
        band = np.where(ring > 0.90, 1.0, 0.0)
        thin = np.exp(-((ring - 0.72) / 0.022) ** 2) + np.exp(-((ring - 0.50) / 0.022) ** 2)
        a = np.arctan2(u, -v)
        rays = np.exp(-((np.abs(((a / (math.pi / 12)) + 0.5) % 1.0 - 0.5)) / 0.10) ** 2) * (ring < 0.50) * (ring > 0.12)
        base = np.where((ring > 0.72)[..., None], burgundy, np.where((ring > 0.50)[..., None], navy, burgundy * 0.8))
        paint = mix(base, brass, np.clip(band * 0.80 + thin * 0.75 + rays * 0.65, 0, 1).astype(np.float32))
        color = np.where(inside[..., None], paint, color)
        height = np.where(inside, 1.0 - ring * 0.2, height)
    grain = channel(source.mean(-1))
    grain = grain / max(1e-3, float(grain.mean()))
    grain = np.clip(grain, 0.35, 1.9)
    tone = field(size, 2.2, 31)
    color = color * (0.55 + 0.45 * grain[..., None]) * (0.78 + 0.40 * tone[..., None])
    wear = smooth(0.62, 0.95, field(size, 2.6, 32, low=2))
    color = mix(color, color.mean(-1, keepdims=True) * np.array([1.05, 0.95, 0.85]), wear * 0.35)
    rough = np.full((size, size), 0.93, np.float32) - 0.05 * tone
    return color, rough, source_normal


def build_surfaces(find, report=print):
    """find(key, kind) returns the path of a source map."""
    two_k = {"ofis_duvar", "otel_duvar", "ofis_hali"}
    doubled = {"siva", "tugla", "cephe"}
    keys = ["ofis_duvar", "ofis_hali", "ofis_tavan", "beton_duvar", "beton_panel", "garaj_zemin", "beton_kirli",
        "beton_koyu", "siva", "siva_dokuk", "asfalt", "pas", "metal_boyali", "metal_eski", "baklava_sac", "tugla",
        "fayans", "fayans_kirli", "fayans_buyuk", "otel_duvar", "koyu_ahsap", "otel_hali", "parke", "parke_acik",
        "market_zemin", "metro_fayans", "mozaik", "balast", "kaldirim", "cim", "cephe", "cati", "ic_duvar", "deri",
        "cuval", "kadife"]
    averages = {}
    for key in keys:
        size = 2048 if key in two_k else 1024
        double = key in doubled
        color = load(find(key, "color"), size, double)
        if color.ndim == 2:
            color = np.repeat(color[..., None], 3, -1)
        normal = decode(load(find(key, "normal"), size, double).copy())
        arm = find(key, "arm")
        if arm:
            packed = load(arm, size, double)
            ao = packed[..., 0]
            rough = packed[..., 1]
        else:
            rough = channel(load(find(key, "rough"), size, double))
            ao_path = find(key, "ao")
            ao = channel(load(ao_path, size, double)) if ao_path else np.ones((size, size), np.float32)
        color = color * (0.35 + 0.65 * ao[..., None])
        if key == "ofis_duvar":
            color, rough, normal = office_wallpaper(size, normal)
        elif key == "otel_duvar":
            color, rough, normal = hotel_wallpaper(size, normal)
        elif key == "otel_hali":
            color, rough, normal = hotel_carpet(size, color, normal)
        elif key == "ofis_hali":
            tone = field(size, 2.2, 41)
            color = color * np.array([0.80, 0.72, 0.56]) * (0.80 + 0.30 * tone[..., None])
            rough = np.clip(rough * 0.5 + 0.5, 0, 1)
        elif key == "ofis_tavan":
            speck = smooth(0.72, 0.80, field(size, 0.4, 42, low=50, high=260))
            tone = field(size, 2.4, 43)
            color = color * np.array([0.86, 0.835, 0.74]) * (1 - 0.30 * speck[..., None]) * (0.90 + 0.12 * tone[..., None])
            normal = blend_normals(normal, normal_from_height(-speck, 0.8))
        elif key == "metal_boyali":
            green = np.clip((color[..., 1] - color[..., 0]) * 4.0, 0, 1)
            paint = color[..., 1:2] / max(1e-3, float(np.median(color[..., 1]))) * np.array([0.60, 0.61, 0.59])
            color = mix(color, np.clip(paint, 0, 0.8), green)
        elif key == "pas":
            color = color * np.array([0.62, 0.55, 0.50])
        elif key == "baklava_sac":
            grey = color.mean(-1, keepdims=True)
            color = mix(color, grey * np.array([1.05, 1.0, 0.95]), np.float32(0.6)) * 1.5
        elif key == "cephe":
            grey = color.mean(-1, keepdims=True)
            color = mix(color, grey * np.array([0.97, 0.98, 0.95]), np.float32(0.75)) * 0.86
        elif key == "cim":
            color = color * np.array([0.62, 0.62, 0.55])
        elif key == "deri":
            color = color * np.array([0.34, 0.20, 0.13])
        elif key == "kadife":
            color = color * np.array([0.52, 0.55, 0.60])
        elif key == "ic_duvar":
            tone = field(size, 2.4, 44)
            color = color * np.array([1.12, 1.13, 1.08]) * (0.93 + 0.12 * tone[..., None])
        elif key == "beton_duvar":
            grey = color.mean(-1, keepdims=True)
            color = mix(color, grey, np.float32(0.55))
        elif key == "fayans":
            color = color * np.array([0.93, 0.97, 0.96])
        elif key == "market_zemin":
            color = color * np.array([0.90, 0.89, 0.86])
        elif key == "mozaik":
            color = color * 0.86
        elif key == "siva":
            color = color * np.array([0.98, 0.96, 0.90])
        write(key, color, rough, normal)
        averages[key] = [round(float(v), 3) for v in color.reshape(-1, 3).mean(0)]
        report(key, averages[key], "rough", round(float(rough.mean()), 2))
    return averages
