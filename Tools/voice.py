"""Recorded voices of the story: speech synthesis, then tape, loudspeaker and radio treatment."""
import json
import re
import subprocess
from pathlib import Path

import numpy as np

from dsp import *

ROOT = Path(__file__).resolve().parent.parent
TTS = ROOT / "dl" / "extra" / "tts"
PIPER = TTS / "piper" / "piper.exe"
OUT = ROOT / "Assets" / "Resources" / "Audio"
TEXT = ROOT / "Assets" / "Resources" / "Text"
WORK = ROOT / "dl" / "extra" / "voice"
WORK.mkdir(parents=True, exist_ok=True)

KK = (TTS / "kk_KZ-issai-high.onnx", TTS / "tr_text.json")


def english(name):
    """English voices trained only on public domain recordings (LibriVox, LJ Speech)."""
    return TTS / f"en_US-{name}.onnx", TTS / f"en_US-{name}.onnx.json", None, False



VOWELS = "aeıioöuüâîû"
LETTER = {
    "a": "ɑ", "e": "e", "ı": "ə", "i": "ɪ", "o": "o", "ö": "ɵ", "u": "ʊ", "ü": "u", "â": "ɑ", "î": "ɪ", "û": "ʊ",
    "b": "b", "c": "dʒ", "ç": "tʃ", "d": "d", "f": "f", "g": "ɡ", "h": "h", "j": "ʒ", "k": "k", "l": "ɫ", "m": "m",
    "n": "n", "p": "p", "r": "ɾ", "s": "s", "ş": "ʃ", "t": "t", "v": "v", "y": "j", "z": "z", "q": "k", "w": "v", "x": "ks",
}
FIRST_STRESS = {
    "nasıl", "şimdi", "yalnızca", "yalnız", "sanırım", "belki", "henüz", "bugün", "ama", "ancak", "hangi", "sekiz",
    "nihan", "selim", "deniz", "aras", "lütfen",
}
CLITIC = {"mi", "mı", "mu", "mü", "de", "da", "ki", "ve", "ya", "bir", "o"}


def lower_tr(value):
    return value.replace("I", "ı").replace("İ", "i").lower()


def word_to_phonemes(word):
    stress = None
    if "'" in word:
        stress = word.index("'")
        word = word.replace("'", "")
    vowels = [i for i, letter in enumerate(word) if letter in VOWELS]
    if stress is not None:
        stress = min((p for p in vowels if p >= stress), default=vowels[-1] if vowels else None)
    elif vowels and word not in CLITIC:
        if word in FIRST_STRESS:
            stress = vowels[0]
        elif re.search(r"yor(um|sun|uz|sunuz|lar)?$", word):
            before = [p for p in vowels if p < word.rindex("yor")]
            stress = before[-1] if before else vowels[0]
        else:
            stress = vowels[-1]
    output = []
    for i, letter in enumerate(word):
        if letter == "ğ":
            previous = word[i - 1] if i else ""
            following = word[i + 1] if i + 1 < len(word) else ""
            if previous in "ei" and following:
                output.append("j")
            elif not following or following not in VOWELS:
                output.append(LETTER.get(previous, ""))
            continue
        if letter not in LETTER:
            continue
        if stress == i:
            output.append("ˈ")
        output.append(LETTER[letter])
    return "".join(output)


def turkish(sentence, final_glide):
    parts = re.findall(r"[A-Za-zÇĞİÖŞÜçğıöşüâîûÂ']+|[.,?!:;]", sentence)
    result = ""
    for part in parts:
        if part in ".,?!:;":
            result = result.rstrip() + part + " "
        else:
            result += word_to_phonemes(lower_tr(part)) + " "
    result = result.strip()
    return re.sub(r"ɪ(?=[ .,?!]|$)", "ɪj", result) if final_glide else result


def say(line, language, voice, name, length=1.12, noise=0.45, noise_w=0.6):
    """One sentence as samples at the common rate."""
    model, config, speaker, glide = voice
    text = turkish(line, glide) if language == "tr" else line
    target = WORK / (name + ".wav")
    command = [
        str(PIPER), "-m", str(model), "-c", str(config), "-f", str(target),
        "--length_scale", str(length), "--noise_scale", str(noise), "--noise_w", str(noise_w), "--sentence_silence", "0.1",
    ]
    if speaker is not None:
        command += ["--speaker", str(speaker)]
    outcome = subprocess.run(command, input=text.encode("utf-8"), capture_output=True, timeout=300)
    if outcome.returncode != 0:
        raise RuntimeError(outcome.stderr.decode("utf-8", "replace")[-600:])
    rate, samples = read_wav(target)
    samples = resample_poly(samples, RATE, rate).astype(np.float32)
    return trim(samples)


def trim(samples, level=0.012):
    loud_at = np.flatnonzero(np.abs(samples) > level)
    if len(loud_at) == 0:
        return samples
    return fade(samples[max(0, loud_at[0] - 400):loud_at[-1] + 1500], 0.005, 0.02)


VOICES = {
    "tr": {
        "halit": (*KK, 1, True), "operator": (*KK, 0, True), "announcer": (*KK, 4, False), "nihan": (*KK, 2, False),
        "neighbour_m": (*KK, 0, True), "neighbour_f": (*KK, 3, False),
    },
    "en": {
        "halit": english("norman-medium"), "operator": english("john-medium"), "announcer": english("ljspeech-high"),
        "nihan": english("kristin-medium"), "neighbour_m": english("bryce-medium"), "neighbour_f": english("ljspeech-high"),
    },
}
TAPES = {1: "halit", 2: "halit", 3: "operator", 4: "halit", 5: "halit", 6: "announcer", 7: "halit", 8: "nihan"}


def body(language, key):
    text = (TEXT / f"docs_{language}.txt").read_text(encoding="utf-8")
    start = text.find("# doc." + key + "\n")
    end = text.find("\n# doc.", start + 5)
    lines = text[start:end if end > 0 else len(text)].strip().split("\n")
    return [line.strip() for line in lines[2:] if line.strip()]


def tape(samples, seed):
    """Worn cassette: narrow band, wow and flutter, saturation, hiss, mains hum and dropouts."""
    length = len(samples) / RATE
    rng = np.random.default_rng(seed)
    time = np.linspace(0, length, max(8, int(length * 60)))
    flutter = 1 + 0.004 * np.sin(2 * np.pi * 0.7 * time + rng.random() * 6) + 0.0016 * np.sin(2 * np.pi * 6.3 * time)
    flutter += 0.003 * np.interp(time, np.linspace(0, length, max(4, int(length))), rng.standard_normal(max(4, int(length))))
    voice = warp(samples, flutter * 0.965)
    voice = band(loud(voice, 0.2), 210, 3900, 2)
    voice = np.tanh(voice * 2.4) / 2.0
    count = len(voice)
    gain = np.ones(count, np.float32)
    for _ in range(int(length / 5)):
        at = rng.integers(0, max(1, count - 6000))
        size = int(rng.integers(900, 5200))
        gain[at:at + size] *= 0.25 + 0.4 * rng.random()
    gain = low(gain, 40)
    hiss = high(noise(count / RATE + 0.1, 0.4, seed)[:count], 1800) * 0.055
    hum = (tone(count / RATE + 0.1, 100)[:count] * 0.012) + (tone(count / RATE + 0.1, 50)[:count] * 0.016)
    return soft(voice * gain * 0.95 + hiss + hum, 0.92)


def loudspeaker(samples, seed, wrong):
    """Ceiling loudspeakers of a hall. False messages drift out of tune."""
    if wrong:
        length = len(samples) / RATE
        time = np.linspace(0, 1, 64)
        rng = np.random.default_rng(seed)
        drift = 0.93 - 0.07 * time ** 3 + 0.02 * np.interp(time, np.linspace(0, 1, 9), rng.standard_normal(9))
        samples = warp(samples, drift)
        carrier = tone(len(samples) / RATE + 0.1, 31)[:len(samples)]
        samples = samples * (0.86 + 0.14 * carrier)
    voice = band(loud(samples, 0.2), 320, 5200, 2)
    voice = np.tanh(voice * 2.0) / 1.7
    hall = space(2.1, 3400, seed=5, early=10, predelay=0.03)
    out = reverb(voice, hall, 0.2)
    late = np.concatenate([np.zeros(seconds(0.19), np.float32), out * 0.22])
    out = mix(out, late)
    return fade(peak(low(out, 6500), 0.85), 0.01, 0.4)


def tapes(languages=("tr", "en"), levels=tuple(TAPES)):
    report = []
    for language in languages:
        for level, who in TAPES.items():
            if level not in levels:
                continue
            voice = VOICES[language][who]
            pieces = [np.zeros(seconds(0.9), np.float32)]
            for index, line in enumerate(body(language, f"l{level}.tape")):
                for sentence in re.split(r"(?<=[.?!])\s+", line):
                    slow_down = 1.2 if who == "halit" and language == "tr" else 1.15
                    pieces.append(say(sentence, language, voice, f"tape{level}_{language}", slow_down))
                    pieces.append(np.zeros(seconds(0.42), np.float32))
                pieces.append(np.zeros(seconds(0.5), np.float32))
            speech = np.concatenate(pieces)
            if who == "halit":
                speech = speed(speech, 0.955)
            finished = tape(speech, level * 10 + (language == "en"))
            click_on = peak(source("cassette_2174")[:seconds(0.9)], 0.5)
            click_off = peak(source("cassette_2690")[:seconds(1.2)], 0.45)
            total = mix(finished, (click_on, 0.9, 0.0), (click_off, 0.9, len(finished) / RATE - 0.35))
            write_wav(OUT / "Voice" / f"l{level}.tape_{language}.wav", resample_poly(total, 1, 2), RATE // 2)
            report.append((language, level, round(len(total) / RATE, 1)))
    return report


def announcements(languages=("tr", "en")):
    report = []
    for language in languages:
        text = (TEXT / f"{language}.txt").read_text(encoding="utf-8")
        for index in range(10):
            line = re.search(rf"^announce\.{index} = (.+)$", text, re.M).group(1)
            pieces = []
            for sentence in re.split(r"(?<=[.?!])\s+", line):
                pieces.append(say(sentence, language, VOICES[language]["announcer"], "announce", 1.18))
                pieces.append(np.zeros(seconds(0.35), np.float32))
            finished = loudspeaker(np.concatenate(pieces), 40 + index, index < 6)
            write_wav(OUT / "Voice" / f"announce.{index}_{language}.wav", resample_poly(finished, 1, 2), RATE // 2)
            report.append((language, index, round(len(finished) / RATE, 1)))
    return report


CALLS = {
    "tr": ["Buradayım.", "Yardım edin!", "Buraya gel!", "Neredesin?", "Çıkışı buldum.", "Beni bırakma."],
    "en": ["I am over here.", "Help me!", "Come here!", "Where are you?", "I found the exit.", "Do not leave me."],
}
GREETINGS = {
    "komsu_e": ("neighbour_m", {"tr": ["Günaydın komşu.", "Eve hoş geldin."], "en": ["Good morning, neighbour.", "Welcome home."]}),
    "komsu_k": ("neighbour_f", {"tr": ["Günaydın komşu.", "Yemek hazır."], "en": ["Good morning, neighbour.", "Dinner is ready."]}),
}


def calls(languages=("tr", "en")):
    """Stolen calls and the greetings of the neighbours, a little too slow and slightly wrong."""
    made = {}
    corridor = space(1.3, 3000, seed=3, early=8)
    for language, lines in CALLS.items():
        if language not in languages:
            continue
        people = [VOICES[language]["operator"], VOICES[language]["nihan"], VOICES[language]["neighbour_m"]]
        for index, line in enumerate(lines):
            voice = loud(say(line, language, people[index % 3], "call", 1.25), 0.18)
            voice = warp(voice, [1.0, 0.99, 0.97, 0.9, 0.84])
            ghost = speed(voice, 0.985)
            blend = mix((voice, 0.75), (ghost, 0.45, 0.021))
            write_wav(OUT / f"mimic_call_{language}_{index + 1}.wav", peak(reverb(band(blend, 160, 5200), corridor, 0.22), 0.85))
        made[f"mimic_call_{language}"] = len(lines)
    for kind, (who, texts) in GREETINGS.items():
        for language, lines in texts.items():
            if language not in languages:
                continue
            for index, line in enumerate(lines):
                voice = loud(say(line, language, VOICES[language][who], "greet", 1.3), 0.18)
                double = speed(voice, 1.012)
                blend = mix((warp(voice, [0.98, 1.0, 0.97, 0.93]), 0.7), (double, 0.5, 0.012))
                write_wav(OUT / f"{kind}_greet_{language}_{index + 1}.wav", peak(reverb(blend, corridor, 0.12), 0.8))
            made[f"{kind}_greet_{language}"] = len(lines)
    return made


def murmurs():
    """Talk behind several walls: invented syllables, so nobody can make out a word in any language."""
    rng = np.random.default_rng(8)
    onset = ["b", "d", "m", "n", "s", "ʃ", "t", "k", "l", "j", "v", "ɡ"]
    vowel = ["ɑ", "e", "ə", "ɪ", "o", "ʊ", "u", "ɵ"]
    hall = space(2.6, 1600, seed=21, early=10, predelay=0.04)
    count = 4
    for index in range(count):
        talkers = []
        for speaker, start in ((index % 6, 0.0), ((index + 3) % 6, 1.7)):
            lines = []
            for _ in range(3):
                words = []
                for _ in range(rng.integers(3, 6)):
                    syllables = ["".join([rng.choice(onset), rng.choice(vowel)]) for _ in range(rng.integers(1, 4))]
                    syllables[-1] = "ˈ" + syllables[-1]
                    words.append("".join(syllables))
                lines.append(" ".join(words).replace("l", "ɫ") + ".")
            target = WORK / "murmur.wav"
            command = [
                str(PIPER), "-m", str(KK[0]), "-c", str(KK[1]), "-f", str(target), "--length_scale", "1.15",
                "--speaker", str(speaker), "--sentence_silence", "0.35",
            ]
            subprocess.run(command, input="\n".join(lines).encode("utf-8"), capture_output=True, timeout=300, check=True)
            rate, samples = read_wav(target)
            talkers.append((loud(resample_poly(samples, RATE, rate).astype(np.float32), 0.15), 0.8, start))
        talk = low(low(mix(*talkers), 720), 1000)
        write_wav(OUT / f"murmur_{index + 1}.wav", fade(peak(reverb(talk, hall, 0.72), 0.6), 0.2, 1.2))
    return {"murmur": count}


if __name__ == "__main__":
    print(tapes())
    print(announcements())
    print(json.dumps(calls()))
