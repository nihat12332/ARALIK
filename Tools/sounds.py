"""Turns recordings and synthesis into every sound of the game and writes the list read by Sfx."""
import sys
from pathlib import Path

import numpy as np

from dsp import *

ROOT = Path(__file__).resolve().parent.parent
RESOURCES = ROOT / "Assets" / "Resources"
OUT = RESOURCES / "Audio"
REGISTER = {}
RECIPES = []


def recipe(function):
    RECIPES.append(function)
    return function


def save(name, sounds, volume=1.0, spread=0.05):
    if isinstance(sounds, np.ndarray):
        sounds = [sounds]
    for index, samples in enumerate(sounds, 1):
        write_wav(OUT / f"{name}_{index}.wav", np.nan_to_num(samples))
    REGISTER[name] = (len(sounds), volume, spread)


def picks(name, count, length, sensitivity=0.18, gap=0.1, shortest=0.03, clean=1.0, start=0.0, end=None, level=0.16):
    """The most typical separate noises of a recording, cleaned and brought to one level."""
    samples = source(name)
    first = seconds(start)
    last = len(samples) if end is None else seconds(end)
    samples = samples[first:last]
    if clean > 0:
        samples = denoise(samples, clean).astype(np.float32)
    found = events(samples, sensitivity, gap, shortest)
    pieces = []
    for a, b in found:
        piece = samples[a:min(len(samples), a + seconds(length))]
        limit = min(len(piece), b - a + seconds(0.05))
        pieces.append((float(np.sqrt(np.mean(piece[:limit] ** 2))), fade(piece[:limit].copy(), 0.002, min(0.08, length * 0.35))))
    if not pieces:
        # too short to pass as separate noises: take the surroundings of the strongest peaks
        rest = np.abs(samples).copy()
        for _ in range(count):
            top = int(np.argmax(rest))
            a = max(0, top - seconds(0.02))
            pieces.append((float(rest[top]), fade(samples[a:a + seconds(length)].copy(), 0.002, length * 0.35)))
            rest[max(0, top - seconds(0.3)):top + seconds(0.3)] = 0
    middle = np.median([p[0] for p in pieces])
    pieces.sort(key=lambda p: abs(np.log(max(p[0], 1e-6) / max(middle, 1e-6))))
    chosen = [p[1] for p in pieces[:count]]
    while len(chosen) < count:
        chosen.append(speed(chosen[len(chosen) % len(pieces)], 1.0 + 0.05 * (len(chosen) - len(pieces) + 1)))
    return [loud(piece, level) for piece in chosen]


def ring(length, partials, seed=0, damping=1.0):
    """Struck metal, glass or stone: a sum of decaying partials (frequency, gain, decay seconds)."""
    time = np.arange(seconds(length)) / RATE
    rng = np.random.default_rng(seed)
    out = np.zeros(len(time))
    for frequency, gain, decay in partials:
        out += gain * np.sin(2 * np.pi * frequency * time + rng.random() * 6.28) * np.exp(-time / (decay * damping))
    return out.astype(np.float32)


def metal_body(seed, base=210.0, count=14, decay=0.35):
    rng = np.random.default_rng(seed)
    partials = []
    for i in range(count):
        frequency = base * (1 + i * 0.83 + rng.random() * 0.6)
        partials.append((frequency, 1.0 / (1 + i * 0.35), decay * (0.4 + rng.random()) / (1 + i * 0.12)))
    return ring(decay * 3, partials, seed)


def through(samples, body, wet=0.6):
    return peak(reverb(samples, body / np.sqrt(np.sum(body ** 2)), wet), 0.9)


def ghost_pad(length, notes, seed=0, bright=1400, vibrato=0.004):
    """Bowed strings like cluster: detuned saws with slow movement."""
    rng = np.random.default_rng(seed)
    count = seconds(length)
    out = np.zeros(count, np.float32)
    for note in notes:
        for _ in range(4):
            detune = 1 + rng.normal(0, 0.0035)
            wobble = 1 + vibrato * np.sin(np.linspace(0, 2 * np.pi * length * (4.2 + rng.random() * 1.6), 256) + rng.random() * 6)
            out += tone(length, note * detune * wobble, "saw", rng.random() * 6.28)[:count] * 0.1
    return low(low(out, bright), bright * 1.6)


def bell_tone(length, frequency, decay=1.2, seed=0):
    return ring(length, [
        (frequency, 1.0, decay), (frequency * 2.0, 0.45, decay * 0.6), (frequency * 2.76, 0.3, decay * 0.4),
        (frequency * 5.4, 0.12, decay * 0.18), (frequency * 0.5, 0.18, decay * 1.3),
    ], seed)


HALL = space(2.8, 3200, seed=11, early=12, predelay=0.03)
ROOM = space(0.7, 5200, seed=12, early=8, predelay=0.008)
CAVE = space(4.2, 2200, seed=13, early=14, predelay=0.05)


def far(samples, cutoff=1500, response=HALL, wet=0.75, level=0.5):
    """Something happening a long way off."""
    return fade(peak(reverb(low(samples, cutoff), response, wet), level), 0.01, 0.5)


def reverse(samples):
    return samples[::-1].copy()


def ramp_noise(length, points, width=0.6, seed=0):
    """Noise through a moving band: points are centre frequencies over the length."""
    count = seconds(length)
    size, hop = 1024, 256
    base = noise(length + 0.1, 0.0, seed)[:count + size]
    base = np.pad(base, (0, max(0, count + size - len(base))))
    out = np.zeros(count + size, np.float32)
    window = np.hanning(size)
    frequency = np.fft.rfftfreq(size, 1 / RATE)
    frames = count // hop
    for i in range(frames):
        centre = np.interp(i / frames, np.linspace(0, 1, len(points)), points)
        shape = np.exp(-0.5 * (np.log(np.maximum(frequency, 1) / centre) / width) ** 2)
        frame = np.fft.irfft(np.fft.rfft(base[i * hop:i * hop + size] * window) * shape, size)
        out[i * hop:i * hop + size] += (frame * window).astype(np.float32)
    return out[:count] * 1.4


# ---------------------------------------------------------------------- feet

@recipe
def steps():
    concrete = picks("step_concrete_1318", 5, 0.34) + picks("step_concrete_1319", 3, 0.34)
    save("step_concrete", concrete, 0.55, 0.07)
    wood = picks("step_wood_0165", 4, 0.42) + picks("step_wood_1515", 4, 0.42)
    save("step_wood", wood, 0.6, 0.06)
    soft_steps = picks("step_wood_0373", 8, 0.36)
    damp = picks("drip_1387", 8, 0.16, level=0.05)
    carpet = []
    for index, step in enumerate(soft_steps):
        rustle = band(noise(0.22, 0.4, 100 + index), 700, 5200) * curve(0.22, [(0, 0), (0.02, 1), (0.09, 0.35), (0.22, 0)])
        squelch = band(speed(damp[index], 0.5), 200, 2600)
        layers = [(low(step, 1500), 1.0), (rustle, 0.16, 0.01)]
        if index % 2 == 0:
            layers.append((squelch, 0.5, 0.04))
        carpet.append(fade(loud(mix(*layers), 0.14), 0.002, 0.05))
    save("step_carpet", carpet, 0.5, 0.07)
    plates = []
    for index, step in enumerate(picks("step_concrete_1319", 6, 0.3)):
        plates.append(fade(loud(through(step, metal_body(20 + index % 3, 170 + 25 * (index % 3), 16, 0.22), 0.55), 0.15), 0.002, 0.12))
    save("step_metal", plates, 0.55, 0.06)
    tile = []
    for step in picks("step_concrete_1318", 7, 0.3, sensitivity=0.24):
        tile.append(fade(loud(reverb(high(step, 160) + high(step, 2400) * 0.7, ROOM, 0.16), 0.15), 0.002, 0.2))
    save("step_tile", tile, 0.55, 0.06)
    save("step_gravel", picks("step_gravel_3202", 6, 0.42) + picks("step_gravel_0510", 2, 0.42), 0.5, 0.06)
    save("step_grass", picks("step_grass_1253", 5, 0.5) + picks("step_grass_0854", 3, 0.42), 0.55, 0.07)
    water = []
    for index, name in enumerate(["splash_1529", "splash_1530", "splash_1531", "splash_1532", "splash_1533", "splash_1534"]):
        piece = events(source(name), 0.12, 0.2)
        a = piece[0][0] if piece else 0
        splash = source(name)[a:a + seconds(0.55)]
        water.append(fade(loud(low(speed(splash, 0.9 + 0.05 * index), 6500), 0.13), 0.003, 0.2))
    save("step_water", water, 0.6, 0.08)


# ---------------------------------------------------------------------- the player

@recipe
def body_sounds():
    puffs = picks("breath_1103", 5, 1.25, sensitivity=0.12, gap=0.22, shortest=0.25, clean=0.7, level=0.12)
    save("breath", puffs, 0.55, 0.04)
    deep = picks("breath_1103", 2, 0.75, sensitivity=0.3, gap=0.1, shortest=0.15, clean=0.6, level=0.16)
    save("gasp", [high(speed(piece, 1.12), 220) for piece in deep], 0.75, 0.04)
    beats = picks("heart_1929", 2, 0.62, sensitivity=0.14, gap=0.28, shortest=0.1, clean=0.6, level=0.24)
    save("heart", [low(beat, 420) for beat in beats], 0.9, 0.0)
    coughs = []
    for index in range(3):
        parts = []
        for hit in range(2 + index % 2):
            length = 0.24
            shape = curve(length, [(0, 0), (0.008, 1), (0.05, 0.5), (0.13, 0.22), (length, 0)])
            throat = noise(length, 0.5, 300 + index * 10 + hit)
            formants = band(throat, 480, 900) * 1.3 + band(throat, 1100, 1700) * 0.9 + band(throat, 2300, 3400) * 0.4
            voice = low(tone(length, [170, 118], "saw"), 700) * curve(length, [(0, 0), (0.02, 0.5), (0.09, 0.08), (length, 0)])
            parts.append(((formants * 2.2 + voice * 0.35) * shape, 1.0 - 0.18 * hit, hit * (0.3 + 0.04 * index)))
        coughs.append(loud(reverb(mix(*parts), ROOM, 0.08), 0.18))
    save("cough", coughs, 0.6, 0.06)
    save("hurt", [
        loud(band(fade(speed(source("zombie_2111")[:seconds(0.75)], 1.35), 0.005, 0.16), 170, 5200), 0.18),
        loud(band(fade(speed(source("zombie_2112")[:seconds(0.8)], 1.42), 0.005, 0.18), 170, 5200), 0.18),
        loud(band(fade(speed(source("zombie_2112")[seconds(0.7):seconds(1.5)], 1.36), 0.01, 0.18), 170, 5200), 0.18),
    ], 0.75, 0.05)
    hits = []
    for name in ["punch_2459", "punch_2460", "punch_2461", "punch_2463"]:
        blow = loud(source(name), 0.24)
        thud = tone(0.3, [120, 45]) * curve(0.3, [(0, 0), (0.005, 1), (0.3, 0)])
        hits.append(fade(peak(mix((blow, 1.0), (thud, 0.55)), 0.95), 0.001, 0.08))
    save("hit", hits, 0.9, 0.06)
    save("bodyfall", [peak(source("bodyfall_2452"), 0.9), peak(source("bodyfall_2453"), 0.9)], 0.9, 0.05)


@recipe
def hands():
    clicks = picks("switch_0026", 2, 0.16, clean=1.2, level=0.12)
    save("torch", [high(click, 300) for click in clicks], 0.6, 0.04)
    snaps = picks("cassette_0570", 3, 0.3, clean=1.2, level=0.12)
    save("battery", [mix((snaps[0], 1.0), (snaps[1], 0.8, 0.22)), mix((snaps[1], 0.9), (snaps[2], 1.0, 0.19))], 0.7, 0.05)
    rustles = picks("curtain_0399", 6, 0.5, sensitivity=0.1, gap=0.16, clean=0.8, level=0.1)
    save("pickup", [
        mix((low(rustles[i], 5200), 0.8), (snaps[i % 3], 0.45, 0.06)) for i in range(3)
    ], 0.6, 0.07)
    longer = picks("curtain_0399", 4, 1.0, sensitivity=0.07, gap=0.3, clean=0.8, level=0.1)
    save("cloth", [low(piece, 4200) for piece in longer], 0.65, 0.07)
    grains = picks("step_gravel_3202", 6, 0.09, level=0.12)
    rattles = []
    for variant in range(2):
        rng = np.random.default_rng(variant)
        layers = [(high(speed(grains[rng.integers(0, 6)], 1.7), 2600), 0.6 + 0.4 * rng.random(), 0.05 * i + 0.02 * rng.random()) for i in range(12)]
        rattles.append(loud(mix(*layers), 0.1))
    save("pills", rattles, 0.55, 0.05)
    pops = picks("bubbles_1074", 8, 0.16, level=0.14)
    gulps = []
    for variant in range(2):
        layers = []
        for i in range(4):
            layers.append((low(speed(pops[(variant * 4 + i) % 8], 0.62), 900), 1.0, 0.42 * i))
            layers.append((tone(0.09, [260, 420]) * curve(0.09, [(0, 0), (0.03, 0.3), (0.09, 0)]), 0.35, 0.42 * i + 0.05))
        gulps.append(loud(mix(*layers), 0.14))
    save("drink", gulps, 0.7, 0.04)
    knocks = picks("cassette_0571", 6, 0.35, clean=1.0, level=0.15)
    thuds = picks("step_wood_0165", 4, 0.3, level=0.15)
    save("drop", [mix((low(thuds[i], 1800), 0.8), (knocks[i], 0.45, 0.01)) for i in range(3)], 0.65, 0.08)
    save("impact", [
        loud(mix((thuds[i], 1.0), (knocks[i], 0.9, 0.004), (knocks[(i + 2) % 6], 0.4, 0.13), (low(knocks[(i + 3) % 6], 2500), 0.22, 0.22)), 0.2)
        for i in range(4)
    ], 0.9, 0.09)
    whooshes = []
    for variant in range(3):
        length = 0.36 + 0.03 * variant
        air = ramp_noise(length, [380, 1500 + 200 * variant, 600], 0.45, 60 + variant)
        whooshes.append(peak(air * curve(length, [(0, 0), (length * 0.45, 1), (length, 0)]), 0.5))
    save("throw", whooshes, 0.6, 0.07)
    save("lighter", picks("lighter_0049", 2, 0.8, gap=0.35, clean=1.2, level=0.1), 0.7, 0.04)
    save("spray", picks("spray_0043", 3, 1.3, gap=0.25, shortest=0.3, clean=0.8, level=0.1), 0.6, 0.05)


@recipe
def water():
    big = []
    for name in ["splash_1519", "splash_1521", "splash_1520"]:
        samples = source(name)
        found = events(samples, 0.12, 0.4)
        a = found[0][0] if found else 0
        big.append(fade(loud(samples[a:a + seconds(2.4)], 0.2), 0.002, 0.6))
    save("splash", big, 0.8, 0.06)
    strokes, deep = [], []
    bubbles = source("bubbles_0150")
    for index, name in enumerate(["splash_1529", "splash_1530", "splash_1531", "splash_1532", "splash_1533"]):
        samples = source(name)
        found = events(samples, 0.1, 0.4)
        a = found[0][0] if found else 0
        stroke = samples[a:a + seconds(1.1)]
        stroke = warp(stroke, [0.55, 0.75, 0.8])
        shape = curve(len(stroke) / RATE + 0.01, [(0, 0), (0.16, 1), (0.6, 0.6), (len(stroke) / RATE, 0)])[:len(stroke)]
        strokes.append(loud(low(stroke, 3400) * shape, 0.13))
        air = bubbles[seconds(2 + index * 3):seconds(2 + index * 3 + 1.0)]
        under = mix((low(stroke * shape, 480), 2.0), (low(speed(air, 0.7), 900) * 0.6, 0.6, 0.1))
        deep.append(fade(loud(under, 0.15), 0.02, 0.2))
    save("swim", strokes, 0.55, 0.08)
    save("swim_under", deep, 0.65, 0.08)
    gurgle = source("drain_1028")
    tub = source("drain_0439")
    save("drain", [
        fade(loud(gurgle[seconds(3.2):seconds(6.1)], 0.16), 0.05, 0.5),
        fade(loud(speed(tub[seconds(38):seconds(42)], 0.8), 0.16), 0.2, 0.6),
    ], 0.8, 0.05)


# ---------------------------------------------------------------------- doors and devices

@recipe
def doors():
    wood_open = []
    for name, start, end in [("door_open_1702", 0, 2.4), ("door_open_1703", 0, 2.4), ("door_creak_3205", 0, 2.6)]:
        samples = denoise(source(name), 0.8)
        found = events(samples, 0.08, 0.5)
        a = found[0][0] if found else 0
        wood_open.append(fade(loud(samples[a:a + seconds(end)], 0.13), 0.003, 0.4))
    save("door_open", wood_open, 0.75, 0.05)
    slam = events(source("door_slam_1339"), 0.15, 0.3)
    latch = picks("door_open_1704", 1, 1.4, sensitivity=0.3, clean=0.8, level=0.15)[0]
    close = [
        fade(loud(source("door_slam_1339")[slam[0][0] if slam else 0:], 0.16), 0.002, 0.2),
        fade(loud(mix((latch, 0.9), (low(source("door_slam_1501"), 1400), 0.7, 0.05)), 0.16), 0.002, 0.2),
    ]
    save("door_close", close, 0.75, 0.05)
    metal = []
    bolt = picks("lock_1540", 1, 1.0, sensitivity=0.3, level=0.16)[0]
    for index, name in enumerate(["door_metal_0303", "door_metal_0304"]):
        groan = speed(source(name), 0.82)
        metal.append(fade(loud(mix((bolt, 0.8), (reverb(groan, ROOM, 0.2), 0.8, 0.18), (low(bolt, 900), 0.8, 1.05)), 0.16), 0.002, 0.3))
    save("door_metal", metal, 0.8, 0.05)
    handle = picks("lock_0037", 3, 0.28, sensitivity=0.2, clean=1.2, level=0.15)
    save("door_locked", [
        mix((handle[0], 1.0), (handle[1], 0.9, 0.17), (handle[2 % len(handle)], 0.8, 0.36)),
        mix((handle[1], 1.0), (handle[0], 1.0, 0.14)),
    ], 0.75, 0.05)
    save("drawer", [
        fade(loud(source("drawer_1499"), 0.13), 0.002, 0.1), fade(loud(source("drawer_1500"), 0.13), 0.002, 0.1),
        *picks("drawer_0773", 2, 1.5, sensitivity=0.12, gap=0.35, shortest=0.3, level=0.13),
    ], 0.7, 0.05)
    save("locker", [
        *picks("drawer_0792", 2, 1.2, sensitivity=0.12, gap=0.3, shortest=0.2, level=0.14),
        *picks("cupboard_0787", 1, 1.2, sensitivity=0.12, gap=0.3, shortest=0.2, level=0.14),
    ], 0.75, 0.05)
    lift = source("shutter_2470")
    found = events(lift, 0.1, 0.8)
    a = found[0][0] if found else 0
    grille = speed(lift[a:a + seconds(7)], 0.86)
    motor = low(source("compressor_1487")[seconds(6):seconds(6) + len(grille)], 420)
    save("shutter", fade(loud(reverb(mix((grille, 1.0), (peak(motor, 0.5), 0.35)), HALL, 0.22), 0.16), 0.05, 0.9), 0.9, 0.03)
    pieces = picks("door_creak_0616", 5, 2.6, sensitivity=0.1, gap=0.4, shortest=0.5, clean=0.6, level=0.12)
    old = [denoise(source("door_creak_0306"), 0.7)[:seconds(3.4)], denoise(source("door_creak_3207"), 0.7)[:seconds(3.0)]]
    save("creak", [reverb(low(speed(p, 0.8), 4200), ROOM, 0.25) for p in pieces[:3]] + [fade(loud(o, 0.12), 0.02, 0.4) for o in old], 0.7, 0.08)
    cracks = []
    for variant in range(2):
        rng = np.random.default_rng(variant + 5)
        layers = [(picks("door_slam_1501", 1, 0.5, level=0.2)[0], 0.9)]
        for i in range(7):
            snap = noise(0.05, 0.3, variant * 20 + i) * curve(0.05, [(0, 0), (0.001, 1), (0.012, 0.25), (0.05, 0)])
            layers.append((band(snap, 500 + 260 * i, 6500), 1.4 * rng.random() + 0.5, 0.03 + 0.05 * i + 0.03 * rng.random()))
        layers.append((speed(source("door_creak_3211")[:seconds(0.8)], 1.5), 1.0, 0.02))
        layers.append((low(source("bodyfall_2452"), 900), 1.4, 0.32))
        cracks.append(fade(loud(reverb(mix(*layers), ROOM, 0.15), 0.2), 0.001, 0.2))
    save("wood_break", cracks, 0.95, 0.05)


@recipe
def moving_walls():
    grind = []
    for variant in range(2):
        length = 3.8
        rumble = low(noise(length, 1.6, 40 + variant), 160) * 2.2
        scrape = band(speed(source("door_creak_0616")[seconds(8 + variant * 20):seconds(8 + variant * 20 + 2.4)], 0.42), 60, 900)
        dust = high(noise(length, 0.2, 50 + variant), 3000) * slow(length, 6, 0.0, 0.12, variant)
        shape = curve(length, [(0, 0), (0.35, 1), (length - 0.9, 0.85), (length - 0.5, 0.3), (length, 0)])
        boom = tone(0.9, [70, 32]) * curve(0.9, [(0, 0), (0.01, 1), (0.9, 0)])
        body = mix((rumble[:seconds(length)] * shape, 0.7), (peak(scrape, 0.7), 0.6, 0.1), (dust * shape, 0.5), (boom, 0.8, length - 0.85))
        grind.append(fade(loud(reverb(body, HALL, 0.25), 0.2), 0.03, 0.9))
    save("wall_shift", grind, 0.9, 0.05)
    length = 2.6
    slide = low(noise(length, 1.2, 71), 420) * slow(length, 9, 0.5, 1.0, 3) * curve(length, [(0, 0), (0.2, 1), (2.1, 0.8), (length, 0)])
    creak = band(speed(source("door_creak_0306")[:seconds(2.6)], 0.6), 90, 1500)
    thud = tone(0.5, [95, 40]) * curve(0.5, [(0, 0), (0.006, 1), (0.5, 0)])
    save("passage", fade(loud(reverb(mix((slide, 1.2), (peak(creak, 0.6), 0.5, 0.1), (thud, 0.8, 2.15)), ROOM, 0.2), 0.18), 0.02, 0.4), 0.9, 0.04)


@recipe
def machines():
    base = source("generator_0967")
    middle = base[seconds(12):seconds(26)]
    save("generator", loop(loud(mix((low(middle, 2600), 1.0), (low(speed(middle, 0.5), 180)[:len(middle)], 0.8)), 0.17), 1.5), 0.9, 0.0)
    crank = source("generator_0761")
    found = events(crank, 0.12, 0.5)
    first = found[0] if found else (0, seconds(2))
    attempt = crank[first[0]:first[0] + seconds(2.0)]
    begin = base[:seconds(5.5)]
    save("engine_start", fade(loud(mix((attempt, 3.0), (begin, 1.0, 1.4)), 0.18), 0.01, 1.0), 0.95, 0.02)
    save("engine_stop", fade(loud(warp(middle[:seconds(3.0)], [1.0, 0.8, 0.45, 0.2]) , 0.17), 0.01, 0.9), 0.9, 0.02)
    air = source("compressor_1487")[seconds(8):seconds(22)]
    save("pump", loop(loud(mix((low(air, 1500), 1.0), (tone(14, 49), 0.05)), 0.16), 1.5), 0.85, 0.0)
    save("transformer", loop(loud(source("transformer_2437")[seconds(0.6):seconds(12.6)], 0.14), 1.2), 0.7, 0.0)
    save("lamp_hum", loop(loud(high(source("neon_2119")[seconds(0.3):seconds(9.6)], 90), 0.1), 1.0), 0.55, 0.0)
    channel = source("radio_0310")
    hiss = band(fit(source("noise_0432"), 11), 350, 3400)
    chatter = fit(channel, 11)
    save("radio_noise", loop(loud(mix((hiss, 0.25), (band(chatter, 300, 3000), 1.1)), 0.12), 1.2), 0.75, 0.0)
    bell = source("alarmclock_2814")
    found = events(bell, 0.2, 0.5)
    a = found[0][0] if found else 0
    clatter = fade(speed(bell[a:a + seconds(1.6)], 0.86), 0.01, 0.12)
    tail = mix((clatter, 1.0), (reverb(clatter, ROOM, 0.6), 0.3))
    save("phone_ring", np.concatenate([loud(tail, 0.15), np.zeros(seconds(5.0) - len(tail), np.float32)]), 0.9, 0.0)
    save("alarm_clock", loop(loud(bell[a + seconds(0.2):a + seconds(5.2)], 0.17), 0.4), 1.0, 0.0)
    save("arc", loop(loud(high(source("arc_0950")[seconds(4):seconds(13)], 240), 0.14), 0.8), 0.7, 0.0)
    save("steam", loop(loud(mix((source("steam_1486")[seconds(4):seconds(13)], 0.8), (high(noise(9, 0.5, 9), 900), 0.35)), 0.16), 1.0), 0.8, 0.0)


@recipe
def switches():
    big = picks("switch_3062", 2, 1.1, sensitivity=0.2, gap=0.3, level=0.2)
    breaker = picks("switch_1092", 3, 0.6, sensitivity=0.2, gap=0.25, level=0.18)
    save("switch", [big[0], breaker[0], breaker[1]], 0.85, 0.05)
    save("fuse", [mix((breaker[1], 1.0), (picks("arc_0952", 1, 0.12, level=0.06)[0], 0.6, 0.05)), breaker[2]], 0.85, 0.05)
    squeals = []
    for index, name in enumerate(["door_metal_0304", "door_metal_0303", "door_metal_0304"]):
        turn = band(speed(source(name), 0.6 - 0.06 * index), 120, 4200)
        clank = through(bolt_click(index), metal_body(80 + index, 260, 12, 0.3), 0.6)
        squeals.append(fade(loud(mix((turn, 1.0), (clank, 0.5, len(turn) / RATE * 0.75)), 0.15), 0.01, 0.3))
    save("valve", squeals, 0.8, 0.06)
    strike = source("deskbell_2531")
    found = events(strike, 0.25, 0.4)
    rings = []
    for a, _ in found[:2]:
        rings.append(fade(loud(strike[a:a + seconds(2.4)], 0.14), 0.001, 0.9))
    save("bell", rings or [fade(strike[:seconds(2)], 0.001, 0.5)], 0.85, 0.01)
    rise = tone(3.2, [38, 92, 100, 100]) * 0.5 + low(tone(3.2, [38, 92, 100, 100], "saw"), 900) * 0.35
    rise *= curve(3.2, [(0, 0), (0.25, 0.4), (1.6, 1), (2.4, 0.7), (3.2, 0)])
    flicker = picks("bulb_2146", 1, 0.9, level=0.12)[0]
    save("power_up", fade(loud(reverb(mix((big[0], 0.8), (rise, 0.7, 0.15), (flicker, 0.8, 0.8), (flicker, 0.6, 1.5)), HALL, 0.25), 0.18), 0.002, 0.8), 0.9, 0.0)
    fall = tone(2.8, [100, 96, 60, 24]) * 0.6 + low(tone(2.8, [100, 96, 60, 24], "saw"), 800) * 0.35
    fall *= curve(2.8, [(0, 1), (0.8, 0.9), (2.8, 0)])
    save("power_down", fade(loud(reverb(mix((big[1 % len(big)], 1.0), (fall, 0.8, 0.02)), HALL, 0.3), 0.19), 0.001, 1.0), 0.95, 0.0)
    hum = source("transformer_2437")[seconds(1):seconds(2.6)]
    sag = warp(hum, [1.0, 0.95, 0.6, 0.8, 0.3])
    sag *= curve(len(sag) / RATE + 0.01, [(0, 1), (len(sag) / RATE * 0.6, 0.7), (len(sag) / RATE, 0)])[:len(sag)]
    zap = picks("arc_0952", 2, 0.3, level=0.14)
    save("electric_drop", [loud(mix((sag, 0.8), (zap[0], 0.7, 0.1)), 0.17), loud(mix((speed(sag, 0.8), 0.8), (zap[1], 0.7, 0.35)), 0.17)], 0.85, 0.05)
    save("spark", [high(z, 500) for z in picks("arc_0952", 3, 0.38, level=0.16)] + [loud(speed(source("bulb_2144"), 0.9), 0.13)], 0.8, 0.09)
    ticks = picks("clock_0007", 2, 0.16, sensitivity=0.25, clean=1.2, level=0.1)
    save("tick", ticks, 0.5, 0.0)


def bolt_click(seed):
    return noise(0.04, 0.4, 500 + seed) * curve(0.04, [(0, 0), (0.001, 1), (0.01, 0.3), (0.04, 0)])


@recipe
def lifts_and_pads():
    ding = mix((bell_tone(2.2, 1318.5, 0.7, 1), 0.7), (bell_tone(2.2, 1046.5, 0.9, 2), 0.7, 0.28))
    save("lift_bell", fade(peak(reverb(band(ding, 250, 7000), ROOM, 0.25), 0.55), 0.002, 0.6), 0.75, 0.0)
    length = 2.7
    roll = band(noise(length, 0.9, 21), 70, 1300) * slow(length, 14, 0.6, 1.0, 5)
    motor = low(tone(length, [58, 84, 84, 60], "saw"), 420) * 0.4
    shape = curve(length, [(0, 0), (0.25, 1), (2.1, 0.85), (2.4, 0.2), (length, 0)])
    thunk = through(bolt_click(8), metal_body(33, 140, 10, 0.25), 0.7)
    save("lift_door", fade(loud(mix((roll * shape, 1.0), (motor * shape, 0.7), (thunk, 0.6), (thunk, 0.9, 2.25)), 0.15), 0.004, 0.2), 0.85, 0.03)

    def beep(frequency, length, shape="square"):
        body = low(tone(length, frequency, shape), 4200) * curve(length, [(0, 0), (0.004, 1), (length - 0.01, 1), (length, 0)])
        return band(body, 400, 5000) * 0.3
    click = high(picks("switch_0026", 1, 0.08, clean=1.2, level=0.1)[0], 900)
    save("pad_key", mix((click, 0.8), (beep(1480, 0.07), 0.8, 0.012)), 0.6, 0.0)
    save("pad_ok", mix((beep(1318, 0.11), 1.0), (beep(1760, 0.2), 1.0, 0.14)), 0.7, 0.0)
    save("pad_no", mix((beep(330, 0.16), 1.2), (beep(277, 0.3), 1.2, 0.2)), 0.75, 0.0)
    save("pad_dead", click, 0.8, 0.05)
    save("cassette", [
        fade(loud(picks("cassette_0565", 1, 0.9, sensitivity=0.2, level=0.15)[0], 0.15), 0.002, 0.1),
        fade(loud(picks("cassette_0571", 1, 0.9, sensitivity=0.2, level=0.15)[0], 0.15), 0.002, 0.1),
    ], 0.8, 0.03)
    save("paper", [
        loud(source("paper_0164"), 0.09), loud(source("paper_2212"), 0.09), picks("paper_0785", 1, 1.0, sensitivity=0.12, gap=0.3, level=0.09)[0],
    ], 0.8, 0.06)


@recipe
def anchors():
    length = 12.0
    layers = np.zeros(seconds(length), np.float32)
    for index, frequency in enumerate([55, 110, 165, 220, 277.5, 330, 415]):
        cycles = round(frequency * length) / length
        beat = round((frequency + 0.25 + 0.08 * index) * length) / length
        swell = slow(length, 0.35, 0.25, 1.0, index)
        layers += (tone(length, cycles) + tone(length, beat)) * swell * (0.5 / (1 + index * 0.5))
    shimmer = band(noise(length, 0.0, 14), 2400, 5200) * slow(length, 0.8, 0.0, 0.16, 9)
    save("anchor", loop(loud(layers + shimmer, 0.15), 1.0), 0.8, 0.0)
    swell = ghost_pad(4.2, [110, 164.8, 220, 277.2, 329.6, 440], 4, 2400) * curve(4.2, [(0, 0), (1.5, 0.9), (2.2, 1.0), (4.2, 0)])
    glow = bell_tone(3.5, 554.4, 1.6, 3)
    pulse = tone(1.2, [40, 80, 55]) * curve(1.2, [(0, 0), (0.05, 1), (1.2, 0)])
    save("anchor_on", fade(loud(reverb(mix((swell, 0.9), (glow, 0.35, 1.45), (pulse, 0.9, 1.4)), HALL, 0.4), 0.18), 0.02, 1.2), 0.9, 0.0)


# ---------------------------------------------------------------------- fear

@recipe
def dread():
    stings = []
    for index, notes in enumerate([[196, 207.7, 277.2, 293.7, 415.3], [146.8, 155.6, 220, 233.1, 466.2], [174.6, 185, 246.9, 261.6, 369.9]]):
        length = 3.6
        cluster = ghost_pad(length, notes, 30 + index, 3600, 0.007) * curve(length, [(0, 0), (0.03, 1), (0.4, 0.75), (length, 0)])
        low_hit = tone(1.6, [82, 36]) * curve(1.6, [(0, 0), (0.008, 1), (1.6, 0)])
        scrape = band(reverse(source("door_metal_0304")), 700, 5200)
        stings.append(fade(loud(reverb(mix((cluster, 1.0), (low_hit, 0.9), (scrape, 0.35)), HALL, 0.35), 0.24), 0.002, 1.0))
    save("sting", stings, 0.95, 0.02)
    tension = []
    for index, notes in enumerate([[98, 103.8, 146.8, 155.6], [87.3, 92.5, 130.8, 174.6]]):
        length = 6.5
        tremolo = 0.65 + 0.35 * np.sin(2 * np.pi * np.arange(seconds(length)) / RATE * 9.5)
        pad = ghost_pad(length, notes, 60 + index, 1500, 0.005) * tremolo.astype(np.float32)
        rise = curve(length, [(0, 0), (4.6, 1), (5.2, 0.9), (length, 0)])
        tension.append(fade(loud(reverb(pad * rise, HALL, 0.4), 0.18), 0.05, 1.4))
    save("strings", tension, 0.9, 0.03)
    raw = [source("whisper_3255"), source("whisper_3256")]
    whispers = []
    for index in range(5):
        a = reverse(denoise(raw[index % 2][seconds(2 + index * 3.7):seconds(2 + index * 3.7 + 2.6)], 0.6))
        b = denoise(raw[(index + 1) % 2][seconds(3 + index * 3.1):seconds(3 + index * 3.1 + 2.4)], 0.6)
        blend = mix((loud(high(a, 250), 0.13), 0.9), (loud(high(speed(b, 0.88), 250), 0.12), 0.55, 0.25))
        whispers.append(fade(loud(reverb(blend, ROOM, 0.3), 0.12), 0.15, 0.6))
    save("whisper", whispers, 0.6, 0.05)
    knocks = picks("knock_0320", 1, 1.3, sensitivity=0.15, gap=0.5, level=0.17)[0]
    metal = picks("knock_0095", 2, 0.4, sensitivity=0.3, level=0.17)
    hollow = [low(speed(knocks, 0.8), 1500), low(mix((metal[0], 1.0), (metal[1], 1.0, 0.42), (metal[0], 1.1, 0.84)), 2200)]
    save("knock", [fade(loud(reverb(k, ROOM, 0.18), 0.18), 0.002, 0.2) for k in hollow], 0.9, 0.05)
    drags = []
    for index in range(2):
        gravel = speed(source("step_gravel_3202")[seconds(10 + index * 20):seconds(10 + index * 20 + 1.7)], 0.55)
        cloth = speed(source("curtain_0399")[seconds(4 + index * 8):seconds(4 + index * 8 + 2.2)], 0.7)
        drags.append(fade(loud(low(mix((gravel, 1.0), (cloth, 0.8)), 1700), 0.13), 0.15, 0.5))
    save("drag", drags, 0.8, 0.06)
    siren = source("alarm_3411")
    save("alarm", fade(loud(reverb(band(siren, 300, 4200), HALL, 0.35), 0.18), 0.01, 1.0), 0.85, 0.0)
    save("far_scream", [
        far(speed(source("zombie_2109")[:seconds(3)], 1.45), 2100, CAVE, 0.75, 0.6),
        far(speed(source("zombie_2106")[seconds(6):seconds(9)], 1.6), 1800, CAVE, 0.78, 0.6),
        far(warp(source("zombie_2110")[:seconds(3.2)], [1.2, 1.7, 1.5, 1.1]), 2000, CAVE, 0.75, 0.6),
    ], 0.9, 0.05)
    crawls = []
    for index in range(3):
        rng = np.random.default_rng(index)
        layers = []
        for i in range(6):
            step = picks("step_concrete_1319", 6, 0.25)[i]
            layers.append((low(through(step, metal_body(90 + index, 95, 14, 0.35), 0.75), 1100), 0.6 + 0.4 * rng.random(), 0.36 * i + 0.1 * rng.random()))
        layers.append((low(speed(source("curtain_0399")[seconds(3):seconds(5)], 0.8), 900), 0.35))
        crawls.append(fade(loud(mix(*layers), 0.15), 0.01, 0.4))
    save("vent_crawl", crawls, 0.9, 0.05)
    lids = []
    for index in range(2):
        clang = through(picks("drawer_0793", 2, 0.5, level=0.2)[index % 2], metal_body(95 + index, 130, 18, 0.55), 0.6)
        lids.append(fade(loud(mix((source("door_metal_0303"), 0.7), (clang, 1.0, 0.35)), 0.19), 0.002, 0.4))
    save("vent_open", lids, 0.95, 0.05)


# ---------------------------------------------------------------------- interface

@recipe
def interface():
    tap = high(picks("switch_0540", 1, 0.07, clean=1.2, level=0.1)[0], 700)
    tape_click = picks("cassette_0566", 1, 0.16, sensitivity=0.3, clean=1.2, level=0.12)[0]
    save("ui_hover", fade(low(tap, 5200) * 0.5, 0.001, 0.03), 0.35, 0.03)
    save("ui_click", mix((tape_click, 0.9), (tone(0.05, [220, 140]) * curve(0.05, [(0, 0), (0.004, 0.25), (0.05, 0)]), 0.6)), 0.6, 0.02)
    save("ui_back", speed(tape_click, 0.8) * 0.85, 0.55, 0.02)
    chord = mix((bell_tone(3.0, 440, 1.2, 1), 0.5), (bell_tone(3.0, 554.4, 1.2, 2), 0.4, 0.09), (bell_tone(3.0, 659.3, 1.4, 3), 0.4, 0.18))
    save("ui_achievement", fade(peak(reverb(chord, HALL, 0.35), 0.5), 0.003, 1.0), 0.7, 0.0)
    save("ping", fade(peak(mix((bell_tone(0.8, 784, 0.18, 4), 0.5), (bell_tone(0.8, 1174.7, 0.2, 5), 0.5, 0.09)), 0.4), 0.002, 0.2), 0.6, 0.0)

    def chimes(notes, seed):
        layers = [(bell_tone(2.0, note, 0.75, seed + i), 0.5, 0.42 * i) for i, note in enumerate(notes)]
        body = band(mix(*layers), 300, 4200)
        return fade(peak(reverb(np.tanh(body * 1.6), HALL, 0.3), 0.6), 0.002, 0.8)
    save("chime3", chimes([659.3, 830.6, 987.8], 20), 0.8, 0.0)
    save("chime2", chimes([659.3, 554.4], 30), 0.8, 0.0)


# ---------------------------------------------------------------------- sound beds

def wide(left, right):
    size = min(len(left), len(right))
    return np.stack([left[:size], right[:size]], axis=1)


def bed(name, builder, length=36.0, level=0.09, volume=1.0):
    """Stereo loop from two independent builds of the same recipe."""
    sides = [loud(builder(seed)[:seconds(length)], level) for seed in (1, 2)]
    middle = (sides[0] + sides[1]) * 0.5
    stereo = wide(sides[0] * 0.75 + middle * 0.4, sides[1] * 0.75 + middle * 0.4)
    save(name, loop(stereo, 3.0), volume, 0.0)


def patch_of(name, seed, length, start=1.0):
    """A stretch of a long recording, starting somewhere else for every side."""
    samples = source(name)
    room_left = len(samples) / RATE - start - length
    offset = start + (max(0.0, room_left) * (0.15 if seed == 1 else 0.75))
    return fit(samples[seconds(offset):], length)


@recipe
def beds():
    length = 36.0

    def office(seed):
        tubes = high(fit(source("neon_2119" if seed == 1 else "neon_2120"), length), 80) * slow(length, 0.5, 0.55, 1.0, seed)
        air = low(patch_of("aircon_1471", seed, length), 700)
        return mix((peak(tubes, 0.5), 0.34), (peak(air, 0.5), 0.75), (low(noise(length, 1.6, seed), 120), 0.35))

    def underground(seed):
        air = low(patch_of("vent_0174" if seed == 1 else "vent_3598", 1, length), 520)
        hollow = patch_of("cave_2135", seed, length)
        return mix((peak(air, 0.5), 0.5), (peak(low(hollow, 1500), 0.5), 0.55), (tone(length, 50) * 0.05 + tone(length, 100) * 0.02, 1.0))

    def pipes(seed):
        boiler = low(patch_of("compressor_1487", seed, length), 330)
        steam = band(patch_of("steam_0805", seed, length), 1200, 5200) * slow(length, 0.35, 0.05, 1.0, seed + 5)
        return mix((peak(boiler, 0.6), 0.8), (peak(steam, 0.4), 0.28), (low(noise(length, 1.7, seed + 8), 90), 0.6))

    def pools(seed):
        jets = low(patch_of("pool_1210", seed, length), 420)
        lap = band(patch_of("drain_0182", 1, length), 200, 2200) * slow(length, 0.4, 0.0, 0.5, seed + 2)
        hollow = patch_of("cave_2136", seed, length)
        return reverb(mix((peak(jets, 0.4), 0.5), (peak(lap, 0.3), 0.22), (peak(hollow, 0.5), 0.5)), CAVE, 0.45, tail=False)

    def hotel(seed):
        wind = low(patch_of("wind_0147", seed, length), 900)
        house = low(patch_of("wind_1714", seed, length), 260)
        return mix((peak(wind, 0.5), 0.6), (peak(house, 0.5), 0.45), (tone(length, 60) * slow(length, 0.2, 0.2, 1.0, seed) * 0.05, 1.0))

    def market(seed):
        cold = low(patch_of("fridge_1157", seed, length), 1600)
        tubes = fit(source("neon_2118"), length)
        return mix((peak(cold, 0.5), 0.55), (peak(tubes, 0.4), 0.2), (muzak(length, seed), 0.34))

    def metro(seed):
        draught = low(patch_of("wind_0155", 1, length), 420)
        rails = low(patch_of("metro_3040", seed, length), 170)
        return mix((peak(draught, 0.5), 0.5), (peak(rails, 0.6), 0.45), (tone(length, 100) * 0.03, 1.0))

    def suburb(seed):
        insects = patch_of("night_1469", seed, length)
        wind = low(patch_of("wind_0595", seed, length), 600)
        hum = tone(length, 100) * 0.02 + tone(length, 200) * 0.012
        return mix((peak(high(insects, 180), 0.5), 0.42), (peak(wind, 0.5), 0.5), (hum, 1.0))

    def threshold(seed):
        racks = low(patch_of("aircon_3597", seed, length), 900)
        core = sum(tone(length, round(f * length) / length) * slow(length, 0.25, 0.1, 1.0, int(f) + seed) for f in (36.7, 55, 73.4, 110.2, 146.6)) * 0.16
        return mix((peak(racks, 0.4), 0.4), (core, 1.0), (low(noise(length, 1.8, seed + 30), 70), 0.7))

    bed("amb_office", office, length, 0.085)
    bed("amb_underground", underground, length, 0.08)
    bed("amb_pipes", pipes, length, 0.1)
    bed("amb_pools", pools, length, 0.085)
    bed("amb_hotel", hotel, length, 0.08)
    bed("amb_market", market, length, 0.085)
    bed("amb_metro", metro, length, 0.085)
    bed("amb_suburb", suburb, length, 0.08)
    bed("amb_threshold", threshold, length, 0.1)

    def tension(seed):
        notes = [36.7, 38.9, 55, 58.3, 73.4]
        drone = sum(tone(length, round(f * length) / length) * slow(length, 0.3, 0.1, 1.0, int(f * 3) + seed) for f in notes) * 0.2
        breath = low(noise(length, 1.4, seed + 60), 240) * slow(length, 0.22, 0.1, 1.0, seed + 61)
        metal = low(speed(patch_of("cave_2135", seed, 10), 10 / length), 500)
        return mix((drone, 1.0), (breath, 0.8), (peak(metal, 0.4), 0.5))

    bed("amb_low", tension, length, 0.11)


def muzak(length, seed):
    """Tired supermarket music: slow electric piano over a walking bass, heard through old loudspeakers."""
    beat = length / 48.0
    chords = [
        (110.0, [261.6, 329.6, 392.0, 493.9]), (146.8, [261.6, 349.2, 440.0, 523.3]),
        (98.0, [246.9, 349.2, 392.0, 587.3]), (130.8, [246.9, 329.6, 392.0, 493.9]),
        (87.3, [220.0, 261.6, 329.6, 415.3]), (123.5, [220.0, 293.7, 349.2, 440.0]),
        (82.4, [207.7, 246.9, 293.7, 392.0]), (110.0, [220.0, 261.6, 329.6, 493.9]),
    ]
    out = np.zeros(seconds(length + 4), np.float32)

    def add(samples, start, gain):
        first = seconds(start)
        last = min(len(out), first + len(samples))
        out[first:last] += samples[:last - first] * gain

    def key(frequency, held):
        time = np.arange(seconds(held)) / RATE
        depth = 1.4 * np.exp(-time / 0.25)
        wave = np.sin(2 * np.pi * frequency * time + depth * np.sin(2 * np.pi * frequency * time * 1.0))
        return (wave * np.exp(-time / (held * 0.45)) * np.minimum(1, time / 0.006)).astype(np.float32)
    rng = np.random.default_rng(4)
    for bar in range(8):
        bass, notes = chords[bar]
        start = bar * 6 * beat
        for hit in (0, 2.5, 4):
            for note in notes:
                add(key(note, beat * 2.6), start + hit * beat, 0.09)
        for step in range(6):
            add(low(key(bass * (1.0 if step % 3 else 1.0) * (1.5 if step == 4 else 1.0), beat * 1.1), 500), start + step * beat, 0.24)
        for _ in range(3):
            note = notes[rng.integers(0, 4)] * 2
            add(key(note, beat * 2.2), start + rng.integers(0, 12) * beat / 2, 0.08)
    tuned = warp(out, 1 + 0.006 * np.sin(np.linspace(0, 40 + 3 * seed, 600)))
    tuned = np.pad(tuned, (0, max(0, seconds(length) - len(tuned))))
    body = band(np.tanh(tuned * 1.6), 260, 2900)
    return reverb(body, HALL, 0.55, tail=False)[:seconds(length)]


@recipe
def distant():
    slam = source("door_slam_0103")
    save("far_office", [
        far(slam[:seconds(2)], 900), far(picks("drawer_0773", 1, 1.4, level=0.2)[0], 1300), far(picks("step_wood_1515", 1, 0.4)[0], 1000),
        far(mix(*[(step, 1.0, 0.55 * i) for i, step in enumerate(picks("step_concrete_1318", 5, 0.3))]), 900),
        far(source("bulb_2146"), 2600, HALL, 0.6, 0.35), far(source("typewriter_2841")[seconds(4):seconds(7)], 1500, HALL, 0.8, 0.35),
    ], 0.8, 0.08)
    save("far_underground", [
        far(source("door_metal_0303"), 1200, CAVE), far(source("chain_0359"), 1700, CAVE, 0.75, 0.4), far(source("shutter_2473")[:seconds(2.4)], 1000, CAVE),
        far(picks("drip_1384", 1, 0.5, level=0.2)[0], 3400, CAVE, 0.7, 0.4), far(speed(slam[:seconds(2)], 0.7), 600, CAVE),
        far(source("dog_0112")[:seconds(1.4)], 700, CAVE, 0.85, 0.3),
    ], 0.85, 0.08)
    save("far_pipes", [
        far(through(bolt_click(i), metal_body(110 + i, 90 + 30 * i, 16, 0.8), 0.8), 1400, CAVE, 0.7, 0.55) for i in range(3)
    ] + [
        far(source("steam_0227")[:seconds(2.6)], 2600, CAVE, 0.6, 0.35), far(speed(source("door_metal_0304"), 0.4), 800, CAVE, 0.75, 0.5),
    ], 0.9, 0.09)
    save("far_pools", [
        far(picks("drip_1385", 1, 0.6, level=0.2)[0], 5000, CAVE, 0.65, 0.4), far(picks("drip_1386", 1, 0.6, level=0.2)[0], 5000, CAVE, 0.65, 0.4),
        far(source("splash_1521")[:seconds(1.8)], 1500, CAVE, 0.8, 0.45), far(source("bubbles_0150")[seconds(6):seconds(8.5)], 1200, CAVE, 0.7, 0.35),
        far(speed(source("ghost_2047")[seconds(1):seconds(5)], 0.55), 600, CAVE, 0.85, 0.3),
    ], 0.85, 0.08)
    lullaby = mix(*[(fade(source(f"musicbox_{n}"), 0.002, 0.8), 0.8, 0.62 * i) for i, n in enumerate([1870, 1869, 1867, 1868, 1867])])
    save("far_hotel", [
        far(source("door_creak_3207")[:seconds(4)], 1400), far(picks("deskbell_2531", 1, 2.0, sensitivity=0.3)[0], 3000, HALL, 0.75, 0.3),
        far(picks("step_stairs_3212", 1, 3.0, sensitivity=0.05, gap=1.2, shortest=0.4)[0], 900), far(warp(lullaby, [0.96, 1.0, 0.94, 0.88]), 2200, HALL, 0.8, 0.3),
        far(slam[:seconds(2)], 700), far(reverse(source("knock_0320")), 1200, HALL, 0.8, 0.35),
    ], 0.8, 0.05)
    save("far_market", [
        far(source("shutter_2475")[:seconds(2.6)], 1200), far(source("beep_1616"), 2500, HALL, 0.8, 0.25), far(source("chain_0359")[:seconds(2)], 2200, HALL, 0.8, 0.35),
        far(source("market_1417"), 3200, HALL, 0.75, 0.25), far(picks("cassette_0571", 1, 0.5, level=0.2)[0], 1700), far(source("glass_0771")[:seconds(2.4)], 2400, HALL, 0.8, 0.3),
    ], 0.8, 0.07)
    save("far_metro", [
        far(speed(source("trainhorn_2847")[:seconds(3.4)], 0.9), 900, CAVE, 0.85, 0.4), far(source("metro_3039")[seconds(16):seconds(23)], 420, CAVE, 0.7, 0.45),
        far(source("chain_0359"), 1300, CAVE, 0.8, 0.4), far(speed(source("door_creak_0616")[seconds(30):seconds(32.5)], 0.5), 700, CAVE, 0.8, 0.45),
        far(through(bolt_click(9), metal_body(130, 120, 16, 0.9), 0.8), 1200, CAVE, 0.75, 0.5),
    ], 0.9, 0.06)
    save("far_suburb", [
        far(source("dog_0112")[:seconds(2.6)], 1300, HALL, 0.55, 0.4), far(source("owl_0429")[seconds(2):seconds(6)], 2400, HALL, 0.45, 0.35),
        far(slam[:seconds(2)], 800, HALL, 0.5), far(source("door_metal_0303"), 1400, HALL, 0.5, 0.35),
        far(warp(lullaby, [1.0, 0.95, 0.9, 0.7]), 1800, HALL, 0.6, 0.25), far(source("dog_3537")[seconds(3):seconds(5)], 1000, HALL, 0.6, 0.3),
    ], 0.8, 0.05)
    save("far_threshold", [
        far(source("sonar_1920")[:seconds(3.5)], 1800, CAVE, 0.7, 0.35), far(reverse(source("whisper_3255")[seconds(5):seconds(8)]), 2400, CAVE, 0.8, 0.35),
        far(source("beep_2380"), 3000, CAVE, 0.75, 0.25), far(speed(source("door_metal_0304"), 0.3), 600, CAVE, 0.8, 0.5),
        far(reverse(bell_tone(3.0, 233, 1.4, 6)), 1500, CAVE, 0.6, 0.35),
    ], 0.9, 0.05)


# ---------------------------------------------------------------------- creatures

def growl(name, start, length, factor, top=5000):
    samples = source(name)[seconds(start):seconds(start + length)]
    return fade(band(speed(samples, factor), 60, top), 0.02, 0.18)


def ringed(samples, frequency, depth=0.6):
    carrier = tone(len(samples) / RATE + 0.05, frequency)[:len(samples)]
    return samples * (1 - depth) + samples * carrier * depth


@recipe
def creatures():
    # dinleyen: blind, clicks to hear the room, wet slow breath
    breath = low(speed(fit(source("breath_2195"), 14), 0.62), 1500)[:seconds(14)]
    rattle = band(speed(fit(source("growl_0486"), 14), 0.7), 60, 700)[:seconds(14)]
    save("dinleyen_loop", loop(loud(mix((peak(breath, 0.6), 1.0), (peak(rattle, 0.5), 0.35)), 0.12), 1.2), 0.85, 0.0)
    clicks = []
    for variant in range(4):
        rng = np.random.default_rng(variant)
        layers = []
        at = 0.0
        for i in range(9 + variant * 2):
            tick = band(noise(0.03, 0.2, variant * 40 + i), 900, 3200) * curve(0.03, [(0, 0), (0.0008, 1), (0.006, 0.2), (0.03, 0)])
            throat = tone(0.05, [190, 90]) * curve(0.05, [(0, 0), (0.002, 0.5), (0.05, 0)])
            layers.append((mix((tick, 1.6), (throat, 0.7)), 0.5 + 0.5 * rng.random(), at))
            at += 0.16 * (0.82 ** i) + 0.035
        clicks.append(fade(loud(reverb(mix(*layers), ROOM, 0.3), 0.15), 0.001, 0.3))
    save("dinleyen_idle", clicks, 0.8, 0.07)
    save("dinleyen_alert", [
        fade(loud(mix((growl("zombie_2109", 0, 2.6, 0.72), 1.0), (growl("zombie_2107", 1, 2.4, 0.5, 900), 0.8), (clicks[0], 0.5)), 0.24), 0.01, 0.4),
        fade(loud(mix((growl("zombie_2106", 3, 2.6, 0.7), 1.0), (growl("growl_0486", 2, 2.4, 0.6, 900), 0.8), (clicks[1], 0.5)), 0.24), 0.01, 0.4),
    ], 1.0, 0.05)
    save("dinleyen_attack", [
        fade(loud(mix((growl("zombie_2110", 0, 1.6, 0.85), 1.0), (source("punch_2460"), 8.0, 0.35)), 0.25), 0.004, 0.2),
        fade(loud(mix((growl("zombie_2112", 0, 1.4, 0.75), 1.0), (source("punch_2461"), 10.0, 0.3)), 0.25), 0.004, 0.2),
    ], 1.0, 0.05)

    # sonuk: an electrician with a lamp for a head
    hum = fit(source("transformer_2437"), 12)
    pulse = 0.55 + 0.45 * np.sin(2 * np.pi * np.arange(len(hum)) / RATE * 0.5)
    save("sonuk_loop", loop(loud(mix((low(hum, 1400) * pulse.astype(np.float32), 0.8), (low(fit(source("breath_2195"), 12), 700), 1.2)), 0.12), 1.0), 0.8, 0.0)
    save("sonuk_idle", [
        fade(loud(mix((source("bulb_2146"), 2.0), (growl("zombie_2108", 2 + i * 3, 1.8, 0.62, 1400), 0.6, 0.1)), 0.15), 0.01, 0.3) for i in range(3)
    ], 0.75, 0.05)
    save("sonuk_alert", [
        fade(loud(mix((ringed(growl("zombie_2108", 0, 2.4, 0.8), 100), 1.0), (high(source("arc_0952")[:seconds(1.6)], 600), 5.0, 0.1), (warp(hum[:seconds(2.4)], [0.6, 1.4, 1.0]), 0.3)), 0.24), 0.01, 0.4),
        fade(loud(mix((ringed(growl("zombie_2106", 9, 2.4, 0.85), 150), 1.0), (high(source("arc_0952")[seconds(3):seconds(4.6)], 600), 5.0)), 0.24), 0.01, 0.4),
    ], 1.0, 0.04)
    save("sonuk_attack", [
        fade(loud(mix((ringed(growl("zombie_2110", 0.5, 1.4, 1.0), 120), 1.0), (high(source("arc_0952")[seconds(1):seconds(1.8)], 500), 8.0, 0.1)), 0.25), 0.004, 0.2),
    ], 1.0, 0.05)

    # kurum: soot, crackle and a chest full of dust
    embers = high(fit(source("step_gravel_3202"), 12), 1500)
    chest = band(speed(fit(source("breath_1103"), 12), 0.6), 90, 1100)[:seconds(12)]
    save("kurum_loop", loop(loud(mix((embers, 1.2), (peak(chest, 0.5), 0.6)), 0.12), 1.0), 0.8, 0.0)
    save("kurum_idle", [
        fade(loud(mix((growl("growl_0486", 1 + i * 3.4, 2.0, 0.85, 1800), 1.0), (high(source("steam_1486")[seconds(i):seconds(i + 1.2)], 1800), 0.12, 0.3)), 0.15), 0.02, 0.4) for i in range(3)
    ], 0.8, 0.06)
    save("kurum_alert", [
        fade(loud(mix((growl("zombie_2107", 3, 2.4, 0.66), 1.0), (source("steam_3011")[:seconds(2.0)], 0.35, 0.05)), 0.24), 0.01, 0.4),
        fade(loud(mix((growl("zombie_2107", 7, 2.4, 0.6), 1.0), (source("steam_0227")[:seconds(2.0)], 0.4, 0.05)), 0.24), 0.01, 0.4),
    ], 1.0, 0.04)
    save("kurum_attack", fade(loud(mix((growl("zombie_2111", 0, 1.3, 0.75), 1.0), (source("steam_3011")[seconds(0.3):seconds(1.3)], 0.4)), 0.25), 0.004, 0.25), 1.0, 0.06)

    # durgun: wet stone that moves only unseen
    stone = low(noise(12, 1.6, 77), 210) * slow(12, 0.5, 0.15, 1.0, 5)
    drops = fit(source("drip_1387"), 12)
    save("durgun_loop", loop(loud(mix((stone, 1.0), (drops, 0.5)), 0.1), 1.0), 0.65, 0.0)
    scrapes = []
    for i in range(4):
        grit = band(speed(source("step_gravel_3202")[seconds(5 + i * 9):seconds(5 + i * 9 + 0.7)], 0.42), 110, 1500)
        thump = tone(0.35, [95, 48]) * curve(0.35, [(0, 0), (0.006, 1), (0.35, 0)])
        scrapes.append(fade(loud(reverb(mix((peak(grit, 0.7), 1.0), (thump, 0.5, len(grit) / RATE - 0.35)), ROOM, 0.25), 0.16), 0.02, 0.3))
    save("durgun_idle", scrapes, 0.85, 0.06)
    save("durgun_alert", [
        fade(loud(reverb(mix((scrapes[0], 1.0), (speed(scrapes[1], 0.7), 1.0, 0.5), (growl("ghost_2051", 1, 3, 0.35, 500), 1.2, 0.2)), CAVE, 0.4), 0.22), 0.02, 0.9),
    ], 1.0, 0.03)
    save("durgun_attack", fade(loud(mix((source("glass_0148"), 0.5, 0.05), (tone(0.6, [110, 36]) * curve(0.6, [(0, 0), (0.004, 1), (0.6, 0)]), 1.0), (scrapes[2], 1.4)), 0.26), 0.002, 0.3), 1.0, 0.05)

    # konuk: evening dress, a music box and manners
    silk = low(fit(source("curtain_0399"), 13), 2600) * slow(13, 1.2, 0.1, 1.0, 3)
    tune = np.zeros(seconds(13), np.float32)
    for i, number in enumerate([1867, 1869, 1870, 1869, 1867, 1868, 1867, 1870, 1869, 1868]):
        note = fade(speed(source(f"musicbox_{number}"), 0.75), 0.002, 1.0)
        first = seconds(0.4 + i * 1.15)
        last = min(len(tune), first + len(note))
        tune[first:last] += note[:last - first]
    save("konuk_loop", loop(loud(mix((peak(silk, 0.4), 0.45), (reverb(tune, ROOM, 0.3, tail=False), 0.7)), 0.11), 0.8), 0.75, 0.0)

    def hummed(notes, seed):
        layers = []
        at = 0.0
        for note, held in notes:
            wave = tone(held + 0.15, [note * 0.97, note, note, note * 0.985], "saw")
            vowel = band(wave, 180, 420) * 1.2 + band(wave, 900, 1300) * 0.25
            layers.append((vowel * curve(held + 0.15, [(0, 0), (0.12, 1), (held, 0.8), (held + 0.15, 0)]), 0.7, at))
            at += held
        return fade(loud(reverb(mix(*layers), HALL, 0.4), 0.13), 0.02, 0.8)
    save("konuk_idle", [
        hummed([(233, 0.7), (277, 0.5), (311, 0.9), (277, 0.6), (233, 1.2)], 1), hummed([(311, 0.6), (293, 0.6), (233, 1.4)], 2),
        hummed([(207, 0.8), (233, 0.5), (277, 0.5), (207, 1.3)], 3),
    ], 0.75, 0.02)
    save("konuk_alert", [
        fade(loud(reverb(mix((speed(source("laugh_2093"), 0.8), 1.0), (speed(source("laugh_2093"), 0.62), 0.6, 0.05)), HALL, 0.35), 0.22), 0.01, 0.8),
        fade(loud(reverb(mix((speed(source("laugh_0475"), 0.85), 1.0), (growl("zombie_2106", 12, 2.5, 0.6), 0.6)), HALL, 0.35), 0.22), 0.01, 0.8),
    ], 0.95, 0.03)
    save("konuk_attack", fade(loud(mix((growl("zombie_2109", 1, 1.6, 1.15), 1.0), (high(source("ghost_2054")[seconds(0.5):seconds(2)], 500), 0.35)), 0.25), 0.004, 0.3), 1.0, 0.04)

    # anonscu: shop dummy with a loudspeaker
    static = band(fit(source("noise_0432"), 12), 500, 3600) * slow(12, 2.2, 0.08, 0.6, 8)
    crackle = band(fit(source("radio_0312"), 12), 500, 4000)
    mains = tone(12, 100) * 0.1 + tone(12, 200) * 0.07 + tone(12, 300) * 0.05
    save("anonscu_loop", loop(loud(mix((static, 0.5), (crackle, 0.5), (mains, 0.5)), 0.1), 1.0), 0.8, 0.0)
    broken = []
    for index, line in enumerate([2, 4, 0]):
        path = OUT / "Voice" / f"announce.{line}_tr.wav"
        rate, spoken = read_wav(path)
        spoken = resample_poly(spoken, RATE, rate).astype(np.float32)
        piece = reverse(spoken[seconds(0.3):seconds(2.1)])
        stutter = np.concatenate([piece[:seconds(0.16)]] * 3 + [piece])
        broken.append(fade(loud(ringed(band(stutter, 420, 3800), 47, 0.5), 0.15), 0.01, 0.2))
    save("anonscu_idle", broken, 0.75, 0.04)
    squeals = []
    for index in range(2):
        howl = tone(2.2, [900, 1650 + 250 * index, 2350, 2300 + 90 * index]) * curve(2.2, [(0, 0), (0.5, 0.35), (1.5, 0.6), (2.2, 0)])
        squeals.append(fade(loud(reverb(np.tanh(mix((howl, 0.7), (broken[index], 1.4, 0.1), (tone(2.2, 100, "square"), 0.05)) * 1.6), HALL, 0.25), 0.2), 0.01, 0.6))
    save("anonscu_alert", squeals, 0.85, 0.03)
    save("anonscu_attack", fade(loud(np.tanh(mix((growl("zombie_2110", 1, 1.5, 0.9), 1.6), (tone(1.0, [2300, 1200]), 0.25)) * 2.0), 0.24), 0.004, 0.25), 1.0, 0.05)

    # yolcu: walks the tunnels with a lantern, sounds like rails
    rail = band(speed(fit(source("door_creak_0616"), 13), 0.45), 160, 1500)[:seconds(13)] * slow(13, 0.7, 0.0, 0.5, 2)
    lungs = low(speed(fit(source("breath_2195"), 13), 0.5), 900)[:seconds(13)]
    save("yolcu_loop", loop(loud(mix((peak(rail, 0.4), 0.4), (peak(lungs, 0.6), 1.0)), 0.11), 1.0), 0.8, 0.0)
    save("yolcu_idle", [
        fade(loud(reverb(mix((source("chain_0359")[seconds(i):seconds(i + 1.7)], 3.0), (growl("growl_0486", 4 + i * 2, 1.8, 0.55, 700), 0.8)), HALL, 0.3), 0.14), 0.02, 0.5) for i in range(3)
    ], 0.8, 0.05)
    horn = speed(source("trainhorn_2847")[:seconds(2.2)], 0.62)
    save("yolcu_alert", fade(loud(reverb(np.tanh(mix((horn, 2.0), (growl("zombie_2106", 5, 3, 0.55), 1.0)) * 1.4), HALL, 0.3), 0.23), 0.03, 0.8), 1.0, 0.03)
    save("yolcu_attack", fade(loud(mix((growl("zombie_2109", 2, 1.6, 0.8), 1.0), (source("chain_0359")[:seconds(0.9)], 3.0)), 0.25), 0.004, 0.25), 1.0, 0.05)

    # the neighbours: too cheerful, too even
    for kind, notes, factor in (("komsu_e", [(131, 0.5), (147, 0.4), (165, 0.4), (131, 0.8)], 0.8), ("komsu_k", [(262, 0.5), (294, 0.4), (330, 0.4), (262, 0.8)], 1.05)):
        calm = low(speed(fit(source("breath_2195"), 14), factor), 1200)[:seconds(12)]
        save(kind + "_loop", loop(loud(calm, 0.08), 1.0), 0.5, 0.0)
        save(kind + "_idle", [hummed(notes, 4), hummed(notes[::-1], 5)], 0.6, 0.02)
        smile = speed(source("laugh_0490")[:seconds(2.4)], factor * 0.95)
        save(kind + "_alert", fade(loud(reverb(mix((smile, 1.0), (reverse(smile), 0.5, 0.2), (ghost_pad(2.6, [185, 196, 277], 9, 2600), 0.6)), HALL, 0.3), 0.21), 0.01, 0.7), 0.95, 0.03)
        save(kind + "_attack", fade(loud(growl("zombie_2109", 0.4, 1.7, 0.95 * factor), 0.25), 0.004, 0.25), 1.0, 0.05)

    # esik: your own shape, sound running backwards
    back = reverse(fit(source("breath_1103"), 12))
    save("esik_loop", loop(loud(mix((band(back, 120, 2600), 1.0), (tone(12, 55) * 0.12, 1.0)), 0.11), 1.0), 0.8, 0.0)
    save("esik_idle", [
        fade(loud(reverb(reverse(denoise(source("whisper_3256")[seconds(2 + 4 * i):seconds(4 + 4 * i)], 0.6)), HALL, 0.4), 0.13), 0.1, 0.5) for i in range(3)
    ], 0.8, 0.05)
    save("esik_alert", fade(loud(mix((reverse(reverb(growl("zombie_2109", 0, 2.4, 1.0), CAVE, 0.6)), 1.0), (growl("zombie_2109", 0, 2.0, 0.9), 0.9, 2.0)), 0.23), 0.3, 0.4), 1.0, 0.03)
    save("esik_attack", fade(loud(mix((reverse(growl("zombie_2110", 0, 1.2, 0.9)), 1.0), (growl("zombie_2111", 0, 1.2, 0.9), 1.0, 0.7)), 0.25), 0.05, 0.2), 1.0, 0.04)


# ---------------------------------------------------------------------- trains, music

@recipe
def trains():
    arrive = source("metro_3039")
    save("train_arrive", fade(loud(low(arrive[:seconds(26)], 6500), 0.17), 1.5, 1.5), 1.0, 0.0)
    save("train_leave", fade(loud(low(arrive[seconds(38):seconds(64)], 6500), 0.17), 1.0, 3.0), 1.0, 0.0)
    save("train_roll", loop(loud(source("metro_3040")[seconds(20):seconds(46)], 0.17), 2.0), 0.9, 0.0)
    warning = source("metro_2153")
    save("train_bell", fade(loud(band(warning, 300, 6000), 0.15), 0.004, 0.2), 0.7, 0.0)
    save("train_doors", fade(loud(mix((source("steam_3011")[:seconds(0.9)], 0.25), (picks("door_metal_0303", 1, 1.0)[0], 0.7, 0.3), (picks("switch_3062", 1, 0.8, level=0.2)[0], 0.8, 1.1)), 0.16), 0.004, 0.3), 0.85, 0.03)
    save("train_horn", fade(loud(reverb(source("trainhorn_2847")[:seconds(4)], CAVE, 0.35), 0.2), 0.02, 1.4), 1.0, 0.02)
    save("train_pass", fade(loud(reverb(low(source("metro_3041")[seconds(4):seconds(20)], 3200), CAVE, 0.3), 0.19), 1.8, 3.0), 1.0, 0.02)
    save("register", [fade(loud(source("market_1417"), 0.14), 0.002, 0.03), fade(loud(source("market_3527"), 0.14), 0.002, 0.03)], 0.6, 0.0)
    save("splutter", fade(loud(source("tv_1784"), 0.14), 0.002, 0.05), 0.6, 0.03)


@recipe
def music():
    """Menu theme: a slow piano figure that never resolves, over a bed of bowed strings."""
    length = 64.0
    out = np.zeros(seconds(length + 6), np.float32)

    def add(samples, start, gain):
        first = seconds(start)
        last = min(len(out), first + len(samples))
        if last > first:
            out[first:last] += samples[:last - first] * gain

    def piano(frequency, held, hardness):
        time = np.arange(seconds(held)) / RATE
        wave = np.zeros(len(time))
        for partial in range(1, 11):
            stretched = frequency * partial * np.sqrt(1 + 0.0004 * partial * partial)
            if stretched > 9000:
                break
            gain = hardness ** (partial - 1) / partial ** 0.6
            wave += gain * np.sin(2 * np.pi * stretched * time + partial) * np.exp(-time * (0.55 + 0.32 * partial) * (frequency / 220) ** 0.35)
        hammer = np.random.default_rng(int(frequency)).standard_normal(len(time)) * np.exp(-time * 160) * 0.1
        return ((wave + hammer) * np.minimum(1, time / 0.003)).astype(np.float32)

    bars = [
        (73.4, [293.7, 349.2, 440.0, 415.3]), (69.3, [277.2, 349.2, 415.3, 440.0]),
        (58.3, [233.1, 293.7, 349.2, 466.2]), (65.4, [261.6, 311.1, 392.0, 370.0]),
        (73.4, [293.7, 349.2, 523.3, 466.2]), (55.0, [220.0, 261.6, 329.6, 311.1]),
        (58.3, [233.1, 277.2, 349.2, 440.0]), (69.3, [277.2, 329.6, 415.3, 392.0]),
    ]
    bar_length = length / len(bars)
    rng = np.random.default_rng(3)
    for index, (bass, notes) in enumerate(bars):
        start = index * bar_length
        add(piano(bass, 9.0, 0.62), start, 0.5)
        add(piano(bass * 2, 8.0, 0.5), start + 0.03, 0.22)
        for step, note in enumerate(notes):
            add(piano(note, 6.0, 0.42), start + 1.0 + step * 1.35 + rng.random() * 0.05, 0.3 - 0.03 * step)
        if index % 2 == 1:
            add(piano(notes[3] * 2, 5.0, 0.35), start + 6.6, 0.13)
    hall = space(4.5, 4200, seed=31, early=10, predelay=0.03, stereo=True)
    wet = reverb(out[:seconds(length + 3)], hall, 0.42)[:seconds(length + 3)]
    pads = []
    for seed in (1, 2):
        pad = np.zeros(seconds(length + 3), np.float32)
        for index, (bass, notes) in enumerate(bars):
            piece = ghost_pad(bar_length + 3.0, [bass, bass * 1.5, notes[0], notes[1]], seed * 10 + index, 760, 0.003)
            piece *= curve(bar_length + 3.0, [(0, 0), (2.6, 1), (bar_length, 1), (bar_length + 3.0, 0)])
            first = seconds(index * bar_length)
            last = min(len(pad), first + len(piece))
            pad[first:last] += piece[:last - first]
        pads.append(pad)
    bed_layer = np.stack(pads, axis=1)
    crackle = np.stack([high(noise(length + 3, 0.6, s), 2500) for s in (5, 6)], axis=1)
    total = wet * 0.75 + bed_layer[:len(wet)] * 0.3 + crackle[:len(wet)] * 0.02
    total = total / np.abs(total).max() * 0.72
    save("music_menu", loop(total.astype(np.float32), 3.0), 0.8, 0.0)
    ending = np.zeros(seconds(26), np.float32)
    for step, (note, at) in enumerate([(146.8, 0), (293.7, 1.4), (349.2, 2.8), (440.0, 4.2), (587.3, 5.6), (554.4, 7.4), (440.0, 9.4), (349.2, 11.6), (293.7, 14.0), (146.8, 16.4)]):
        piece = piano(note, 9.0, 0.45)
        first = seconds(at)
        last = min(len(ending), first + len(piece))
        ending[first:last] += piece[:last - first] * 0.4
    closing = reverb(ending, hall, 0.5)
    save("music_end", fade_stereo(closing / np.abs(closing).max() * 0.75, 4.0), 0.9, 0.0)


def fade_stereo(samples, release):
    count = min(len(samples), seconds(release))
    samples = samples.copy()
    samples[-count:] *= np.linspace(1, 0, count, dtype=np.float32)[:, None] ** 2
    return samples.astype(np.float32)


def write_list(extra=None):
    merged = {}
    target = RESOURCES / "audio.txt"
    if target.exists():
        for line in target.read_text(encoding="utf-8").splitlines():
            parts = line.split()
            if len(parts) >= 4:
                merged[parts[0]] = (int(parts[1]), float(parts[2]), float(parts[3]))
    merged.update(REGISTER)
    merged.update(extra or {})
    target.write_text("\n".join(f"{k} {v[0]} {v[1]:g} {v[2]:g}" for k, v in sorted(merged.items())) + "\n", encoding="utf-8")


def build(names=None):
    failures = {}
    for function in RECIPES:
        if names and function.__name__ not in names:
            continue
        try:
            function()
        except Exception as error:
            import traceback
            failures[function.__name__] = traceback.format_exc()[-900:]
    write_list()
    return failures


if __name__ == "__main__":
    print(build(sys.argv[1:] or None))
