"""Small audio toolbox used to prepare the game sounds."""
import struct
from pathlib import Path

import numpy as np
from scipy.signal import butter, fftconvolve, resample_poly, sosfilt, sosfiltfilt

RATE = 44100
SOURCES = Path(__file__).resolve().parent.parent / "dl" / "sound" / "wav"
_cache = {}


def read_wav(path):
    data = Path(path).read_bytes()
    position = 12
    channels, rate = 1, RATE
    samples = np.zeros(1, np.float32)
    while position + 8 <= len(data):
        tag = data[position:position + 4]
        size = struct.unpack("<I", data[position + 4:position + 8])[0]
        body = data[position + 8:position + 8 + size]
        if tag == b"fmt ":
            _, channels, rate = struct.unpack("<HHI", body[:8])
        elif tag == b"data":
            usable = len(body) - len(body) % 2
            samples = np.frombuffer(body[:usable], dtype="<i2").astype(np.float32) / 32768.0
            break
        position += 8 + size + (size & 1)
    if channels > 1:
        samples = samples[:len(samples) // channels * channels].reshape(-1, channels).mean(axis=1)
    return rate, samples


def write_wav(path, samples, rate=RATE):
    samples = np.asarray(samples)
    channels = 1 if samples.ndim == 1 else samples.shape[1]
    noise = (np.random.random(samples.shape) - np.random.random(samples.shape)) / 32768.0
    pcm = (np.clip(samples + noise, -1.0, 1.0) * 32767.0).astype("<i2").tobytes()
    head = struct.pack("<IHHIIHH", 16, 1, channels, rate, rate * channels * 2, channels * 2, 16)
    data = b"RIFF" + struct.pack("<I", 36 + len(pcm)) + b"WAVEfmt " + head + b"data" + struct.pack("<I", len(pcm)) + pcm
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)


def source(name):
    """Loads one recording by file stem, resampled to the common rate."""
    if name not in _cache:
        rate, samples = read_wav(SOURCES / (name + ".wav"))
        if rate != RATE:
            samples = resample_poly(samples, RATE, rate).astype(np.float32)
        _cache[name] = samples - samples.mean()
    return _cache[name].copy()


def seconds(value):
    return int(round(value * RATE))


def span(name, start, length):
    samples = source(name)
    first = seconds(start)
    return samples[first:first + seconds(length)].copy()


def low(samples, cutoff, order=2):
    return sosfilt(butter(order, min(cutoff, 21000), "low", fs=RATE, output="sos"), samples).astype(np.float32)


def high(samples, cutoff, order=2):
    return sosfilt(butter(order, cutoff, "high", fs=RATE, output="sos"), samples).astype(np.float32)


def band(samples, bottom, top, order=2):
    return high(low(samples, top, order), bottom, order)


def fade(samples, attack=0.004, release=0.03):
    samples = np.array(samples, dtype=np.float32)
    a = min(len(samples) // 2, seconds(attack))
    r = min(len(samples) // 2, seconds(release))
    if a > 0:
        samples[:a] *= np.linspace(0, 1, a, dtype=np.float32) ** 2
    if r > 0:
        samples[-r:] *= np.linspace(1, 0, r, dtype=np.float32) ** 2
    return samples


def peak(samples, level=0.9):
    top = float(np.abs(samples).max()) if len(samples) else 0.0
    return samples * (level / top) if top > 1e-6 else samples


def loud(samples, rms=0.12, ceiling=0.95):
    """Brings the loud part of a sound to a common level, then limits the peaks softly."""
    energy = np.sqrt(np.convolve(samples.astype(np.float64) ** 2, np.ones(2205) / 2205, "same"))
    level = np.percentile(energy, 90)
    if level < 1e-6:
        return samples
    return soft(samples * (rms / level), ceiling)


def soft(samples, ceiling=0.95):
    knee = 0.6 * ceiling
    size = np.abs(samples)
    over = size > knee
    shaped = samples.copy()
    room = ceiling - knee
    shaped[over] = np.sign(samples[over]) * (knee + room * np.tanh((size[over] - knee) / room))
    return shaped.astype(np.float32)


def speed(samples, factor):
    """Plays a sound faster (higher) or slower (lower)."""
    count = max(1, int(len(samples) / factor))
    return np.interp(np.arange(count) * factor, np.arange(len(samples)), samples).astype(np.float32)


def warp(samples, curve):
    """Variable speed: curve is an array of speed factors of any length."""
    rate = np.interp(np.linspace(0, 1, len(samples)), np.linspace(0, 1, len(curve)), curve)
    position = np.cumsum(rate)
    position = position[position < len(samples) - 1]
    return np.interp(position, np.arange(len(samples)), samples).astype(np.float32)


def stretch(samples, factor, window=0.09):
    """Overlap add time stretch with waveform matching, pitch stays."""
    size = seconds(window)
    hop = size // 2
    shape = np.hanning(size)
    count = int(len(samples) * factor / hop)
    out = np.zeros(count * hop + size, np.float32)
    weight = np.zeros_like(out)
    seek = size // 4
    last = 0
    for i in range(count):
        ideal = int(i * hop / factor)
        if ideal + size + seek >= len(samples):
            break
        best = ideal
        if i > 0:
            target = samples[last + hop:last + hop + size // 2]
            area = samples[max(0, ideal - seek):ideal + seek + size // 2]
            if len(target) == size // 2 and len(area) > size // 2:
                score = np.correlate(area[::4], target[::4], "valid")
                best = max(0, ideal - seek) + int(np.argmax(score)) * 4
        piece = samples[best:best + size]
        if len(piece) < size:
            break
        out[i * hop:i * hop + size] += piece * shape
        weight[i * hop:i * hop + size] += shape
        last = best
    weight[weight < 1e-3] = 1
    return (out / weight)[:int(len(samples) * factor)]


def loop(samples, crossfade=1.5):
    """Seamless loop: the tail is blended over the head with equal power."""
    fade_length = min(seconds(crossfade), len(samples) // 3)
    body = samples[:-fade_length].copy()
    tail = samples[-fade_length:]
    ramp = np.linspace(0, np.pi / 2, fade_length, dtype=np.float32)
    if samples.ndim == 2:
        ramp = ramp[:, None]
    body[:fade_length] = body[:fade_length] * np.sin(ramp) + tail * np.cos(ramp)
    return body.astype(np.float32)


def noise(length, colour=0.0, seed=0):
    """Noise with a spectrum of 1/f^colour (0 white, 1 pink, 2 brown)."""
    count = seconds(length)
    rng = np.random.default_rng(seed)
    spectrum = np.fft.rfft(rng.standard_normal(count))
    frequency = np.maximum(np.fft.rfftfreq(count, 1 / RATE), 20.0)
    spectrum *= (frequency / 1000.0) ** (-colour / 2)
    samples = np.fft.irfft(spectrum, count)
    return (samples / np.std(samples) * 0.2).astype(np.float32)


def tone(length, frequency, shape="sine", phase=0.0):
    count = seconds(length)
    if np.ndim(frequency) > 0:
        curve = np.interp(np.linspace(0, 1, count), np.linspace(0, 1, len(frequency)), frequency)
    else:
        curve = np.full(count, float(frequency))
    angle = 2 * np.pi * np.cumsum(curve) / RATE + phase
    if shape == "saw":
        return ((angle / np.pi) % 2 - 1).astype(np.float32)
    if shape == "square":
        return np.sign(np.sin(angle)).astype(np.float32)
    if shape == "triangle":
        return (2 / np.pi * np.arcsin(np.sin(angle))).astype(np.float32)
    return np.sin(angle).astype(np.float32)


def curve(length, points):
    """Envelope through (seconds, value) points."""
    count = seconds(length)
    times = [p[0] for p in points]
    values = [p[1] for p in points]
    return np.interp(np.arange(count) / RATE, times, values).astype(np.float32)


def slow(length, rate_hz, low_value, high_value, seed=0):
    """Slow random movement between two values, repeating seamlessly over the length."""
    count = seconds(length)
    steps = max(3, int(round(length * rate_hz)))
    rng = np.random.default_rng(seed)
    points = rng.random(steps)
    points = np.append(points, points[0])
    position = np.linspace(0, steps, count, endpoint=False)
    index = position.astype(int)
    part = position - index
    part = part * part * (3 - 2 * part)
    values = points[index] * (1 - part) + points[index + 1] * part
    return (low_value + (high_value - low_value) * values).astype(np.float32)


def space(length=1.5, brightness=5000, seed=0, early=6, predelay=0.012, stereo=False):
    """Synthetic impulse response of a room."""
    def one(offset):
        rng = np.random.default_rng(seed + offset)
        count = seconds(length)
        time = np.arange(count) / RATE
        body = rng.standard_normal(count) * np.exp(-6.9 * time / length)
        dark = low(body, brightness * 0.35) * 1.6
        blend = np.clip(time / length * 2.2, 0, 1)
        body = low(body, brightness) * (1 - blend) + dark * blend
        response = np.zeros(count + seconds(predelay), np.float32)
        response[seconds(predelay):] = body * 0.35
        for _ in range(early):
            at = seconds(predelay * 0.4 + rng.random() * 0.07)
            response[at] += (rng.random() - 0.3) * 1.6
        return response / np.sqrt(np.sum(response ** 2))
    return np.stack([one(0), one(77)], axis=1) if stereo else one(0)


def reverb(samples, response, wet=0.5, tail=True):
    if response.ndim == 2:
        left = fftconvolve(samples, response[:, 0])
        right = fftconvolve(samples, response[:, 1])
        dry = np.concatenate([samples, np.zeros(len(left) - len(samples))])
        out = np.stack([dry * (1 - wet) + left * wet, dry * (1 - wet) + right * wet], axis=1)
    else:
        wetted = fftconvolve(samples, response)
        dry = np.concatenate([samples, np.zeros(len(wetted) - len(samples))])
        out = dry * (1 - wet) + wetted * wet
    return (out if tail else out[:len(samples)]).astype(np.float32)


def mix(*layers):
    """Adds sounds: each layer is samples, (samples, gain) or (samples, gain, start seconds)."""
    prepared = []
    for layer in layers:
        if not isinstance(layer, tuple):
            layer = (layer,)
        samples = layer[0]
        gain = layer[1] if len(layer) > 1 else 1.0
        start = seconds(layer[2]) if len(layer) > 2 else 0
        prepared.append((samples, gain, start))
    size = max(start + len(samples) for samples, _, start in prepared)
    out = np.zeros(size, np.float32)
    for samples, gain, start in prepared:
        out[start:start + len(samples)] += samples * gain
    return out


def fit(samples, length):
    """Repeats or cuts a sound to a length, repeats are blended."""
    count = seconds(length)
    if len(samples) >= count:
        return samples[:count].copy()
    piece = loop(samples, min(1.0, len(samples) / RATE / 4))
    times = count // len(piece) + 1
    return np.tile(piece, times)[:count]


def events(samples, sensitivity=0.18, gap=0.12, shortest=0.05, before=0.012, longest=None):
    """Splits a recording into its separate noises. Returns (start, end) sample pairs."""
    step = 220
    count = len(samples) // step
    energy = np.sqrt(np.mean(samples[:count * step].reshape(count, step) ** 2, axis=1))
    top = np.percentile(energy, 99.5)
    floor = np.percentile(energy, 20)
    threshold = floor + (top - floor) * sensitivity
    active = energy > threshold
    result = []
    start = None
    quiet = 0
    for i, is_loud in enumerate(active):
        if is_loud:
            if start is None:
                start = i
            quiet = 0
        elif start is not None:
            quiet += 1
            if quiet * step > gap * RATE:
                result.append((start, i - quiet))
                start = None
                quiet = 0
    if start is not None:
        result.append((start, count - 1))
    pairs = []
    for first, last in result:
        a = max(0, first * step - seconds(before))
        b = min(len(samples), last * step + seconds(gap))
        if longest is not None:
            b = min(b, a + seconds(longest))
        if (last - first) * step >= shortest * RATE:
            pairs.append((a, b))
    return pairs


def denoise(samples, amount=1.0, quiet=20):
    """Spectral gate against steady background noise."""
    size, hop = 1024, 256
    window = np.hanning(size)
    count = 1 + max(0, (len(samples) - size) // hop)
    if count < 8:
        return samples
    frames = np.stack([samples[i * hop:i * hop + size] * window for i in range(count)])
    spectrum = np.fft.rfft(frames, axis=1)
    magnitude = np.abs(spectrum)
    level = magnitude.mean(axis=1)
    quietest = magnitude[level <= np.percentile(level, quiet)]
    profile = quietest.mean(axis=0) * 1.6 * amount
    gain = np.clip((magnitude - profile) / np.maximum(magnitude, 1e-9), 0.03, 1.0)
    kernel = np.ones(3) / 3
    gain = np.apply_along_axis(lambda row: np.convolve(row, kernel, "same"), 0, gain)
    clean = np.fft.irfft(spectrum * gain, size, axis=1) * window
    out = np.zeros(len(samples), np.float32)
    weight = np.zeros(len(samples), np.float32)
    for i in range(count):
        out[i * hop:i * hop + size] += clean[i]
        weight[i * hop:i * hop + size] += window ** 2
    weight[weight < 1e-3] = 1.0
    return out / weight
