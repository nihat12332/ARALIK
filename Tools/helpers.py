"""Oyun önizleme, derleme ve test yardımcıları. `from helpers import *` ile yüklenir."""
import re
import subprocess
import threading
import time
from pathlib import Path

from PIL import Image, ImageDraw

from session import *
import u as umod

W = work
BUILD = W / "build" / "win"
background = {}


def run_background(label, *lines, timeout=560):
    """Editör komutunu ayrı iş parçacığında çalıştırır; sonuç background[label] içine yazılır."""
    def work_item():
        started = time.time()
        background[label] = None
        output = umod.u(*lines, timeout=timeout)
        background[label] = f"[{time.time() - started:.0f} sn] {output}"
    thread = threading.Thread(target=work_item, daemon=True)
    thread.start()
    return thread


def compile_all():
    """Önce Roslyn ile hızlı denetim, hata yoksa Unity içinde derleme."""
    first = check(assembly="runtime")
    if ", 0 hata" not in first:
        return first
    second = check(assembly="editor")
    if ", 0 hata" not in second:
        return second
    return umod.compile(600)


def build_level(biome, seed=5, preset=3, limit=240):
    for attempt in range(2):
        result = umod.u(f"Aralik.EditorTools.Preview.Build | {biome} | {seed} | {preset}", timeout=limit)
        if result != "TIMEOUT":
            break
    return result


def preview_level(biome, seed=5, preset=3, count=6, torch=1, width=960, height=540, name=None, tour_seed=3, limit=240):
    folder = W / "shots" / "level"
    label = name or f"b{biome + 1}_{seed}"
    for old in folder.glob(f"{label}_*.jpg"):
        old.unlink()
    for attempt in range(2):
        result = umod.u(
            f"Aralik.EditorTools.Preview.Build | {biome} | {seed} | {preset}",
            f"Aralik.EditorTools.Preview.Tour | {folder} | {label} | {count} | {tour_seed} | {torch} | {width} | {height}",
            timeout=limit)
        if result != "TIMEOUT":
            break
    return result, sorted(folder.glob(f"{label}_*.*"))


def shot(name, x, y, z, yaw, pitch=0, torch=0, width=960, height=540, limit=120):
    """Yüklü önizleme bölümünden tek görüntü."""
    path = W / "shots" / "level" / f"{name}.jpg"
    result = umod.u(f"Aralik.EditorTools.Preview.Shot | {path} | {x} | {y} | {z} | {yaw} | {pitch} | {width} | {height} | {torch}", timeout=limit)
    return result.strip()[-300:], path


def shots_of(views, torch=0, width=960, height=540, limit=300):
    """Birden çok görüntü: views = [(ad, x, y, z, yaw, pitch), ...]."""
    lines = []
    paths = []
    for view in views:
        name, x, y, z, yaw, pitch = view[:6]
        light = view[6] if len(view) > 6 else torch
        path = W / "shots" / "level" / f"{name}.jpg"
        lines.append(f"Aralik.EditorTools.Preview.Shot | {path} | {x} | {y} | {z} | {yaw} | {pitch} | {width} | {height} | {light}")
        paths.append(path)
    return umod.u(*lines, timeout=limit), paths


def at(kind, index=0, distance=2.0, side=0.0, torch=0, name=None, width=960, height=540, limit=120):
    """Bir varlığın önünden görüntü."""
    path = W / "shots" / "level" / f"{name or kind + str(index)}.jpg"
    result = umod.u(f"Aralik.EditorTools.Preview.At | {path} | {kind} | {index} | {distance} | {side} | {width} | {height} | {torch}", timeout=limit)
    return result.strip()[-300:], path


def grid(paths, columns=2, width=760):
    """Görselleri tek tabloda birleştirir."""
    pictures = [Image.open(p).convert("RGB") for p in paths if Path(p).exists()]
    if not pictures:
        return Image.new("RGB", (64, 64))
    height = int(width * pictures[0].height / pictures[0].width)
    rows = (len(pictures) + columns - 1) // columns
    canvas = Image.new("RGB", (columns * width, rows * height), (10, 10, 10))
    for index, picture in enumerate(pictures):
        canvas.paste(picture.resize((width, height)), ((index % columns) * width, (index // columns) * height))
    return canvas


def props_sheet(keys, columns=6, size=(300, 260)):
    """Model önizlemelerini adlarıyla birlikte tek görselde toplar."""
    rows = (len(keys) + columns - 1) // columns
    canvas = Image.new("RGB", (columns * size[0], rows * size[1]), (30, 30, 30))
    drawer = ImageDraw.Draw(canvas)
    for index, key in enumerate(keys):
        path = W / "shots" / "props" / f"{key}.jpg"
        x = (index % columns) * size[0]
        y = (index // columns) * size[1]
        if path.exists():
            picture = Image.open(path).convert("RGB")
            picture.thumbnail((size[0] - 6, size[1] - 20))
            canvas.paste(picture, (x + 3, y + 16))
        drawer.text((x + 4, y + 2), key, fill=(255, 220, 120))
    return canvas


def seeds(biome, first=1, count=60, difficulty=1, players=1, limit=580):
    return umod.u(f"Aralik.EditorTools.Preview.Seeds | {biome} | {first} | {count} | {difficulty} | {players}", timeout=limit)


def log_tail(count=40, name="editor.log", pattern=None):
    path = W / "logs" / name
    lines = path.read_text(encoding="utf-8", errors="replace").splitlines()
    if pattern:
        lines = [line for line in lines if re.search(pattern, line)]
    return "\n".join(lines[-count:])


def add_text(entries):
    """entries: {anahtar: (tr, en)}. Var olan anahtar güncellenir, yoksa sona eklenir."""
    folder = assets / "Resources" / "Text"
    report = []
    for index, language in enumerate(("tr", "en")):
        path = folder / f"{language}.txt"
        lines = path.read_text(encoding="utf-8").splitlines()
        where = {}
        for number, line in enumerate(lines):
            match = re.match(r"([\w.]+)\s*=", line)
            if match:
                where[match.group(1)] = number
        for key, values in entries.items():
            line = f"{key} = {values[index]}"
            if key in where:
                lines[where[key]] = line
            else:
                lines.append(line)
        path.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
        report.append(f"{language}: {len(entries)}")
    return ", ".join(report)


def build(mode=1):
    """Windows derlemesini başlatır (0 tam, 1 LZ4HC son, -1 yalnız betik); wait_build ile beklenir."""
    BUILD.mkdir(parents=True, exist_ok=True)
    return run_background("build", f"Aralik.EditorTools.Builder.Windows | {BUILD} | {mode}", timeout=5400)


def wait_build(limit=560):
    end = time.time() + limit
    while time.time() < end:
        if background.get("build") is not None:
            return background["build"][-3000:]
        time.sleep(2)
    return "SÜRÜYOR"


def launch(*arguments, name="solo", width=1280, height=720):
    """Oyunu pencereli ve arka planda başlatır. Çıktı klasörü W/tests/<name>."""
    folder = W / "tests" / name
    folder.mkdir(parents=True, exist_ok=True)
    command = [str(BUILD / "ARALIK.exe"), "-screen-fullscreen", "0", "-screen-width", str(width), "-screen-height", str(height),
               "-logFile", str(folder / f"player_{name}.log"), "-out", str(folder), "-name", name]
    command += [str(argument) for argument in arguments]
    startup = subprocess.STARTUPINFO()
    startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
    startup.wShowWindow = 4         # etkinleştirmeden göster
    return subprocess.Popen(command, startupinfo=startup, creationflags=subprocess.BELOW_NORMAL_PRIORITY_CLASS), folder, name


def finish(running, timeout=560):
    """Oyunun bitmesini bekler ve test günlüğünü döndürür."""
    process, folder, name = running
    try:
        process.wait(timeout)
        state = f"çıkış {process.returncode}"
    except subprocess.TimeoutExpired:
        state = "SÜRÜYOR"
    log = folder / f"test_{name}.log"
    return state, log.read_text(encoding="utf-8", errors="replace") if log.exists() else "günlük yok"


def playtest(groups, *extra, limit=560, width=640, height=360, show=70):
    """Bölümleri paralel olarak oynatır. groups = {ad: (ilk, son)}. Özet metin döndürür."""
    started = {}
    for name, (first, last) in groups.items():
        started[name] = launch("-autotest", "1", "-from", first, "-to", last, *extra, name=name, width=width, height=height)
    deadline = time.time() + limit
    while time.time() < deadline and any(item[0].poll() is None for item in started.values()):
        time.sleep(3)
    return summary(started, show)


def summary(started, show=70):
    """Çalışan veya bitmiş testlerin günlüklerinden önemli satırlar."""
    report = []
    for name, (process, folder, _) in started.items():
        log = folder / f"test_{name}.log"
        lines = log.read_text(encoding="utf-8", errors="replace").splitlines() if log.exists() else []
        state = "sürüyor" if process.poll() is None else f"bitti {process.returncode}"
        keep = [line[:230] for line in lines if re.search(r"LEVEL|FLOOR|FAILED|TIMEOUT|STUCK|NO PATH|aim problem|Exception|\[Error|RESULT|aboard|EXCEPTION|DOWN|LOST", line)]
        report.append(f"== {name}: {state}, {len(lines)} satır")
        report.extend(keep[:show])
        if lines and process.poll() is None:
            report.append("   son: " + lines[-1][:200])
    return "\n".join(report)


def stop(started):
    """Kendi başlattığım oyun süreçlerini kapatır."""
    for process, _, _ in started.values():
        if process.poll() is None:
            process.kill()


def stop_all():
    """Yalnız kendi derleme klasörümdeki ARALIK.exe süreçlerini kapatır."""
    command = ("Get-Process ARALIK -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '" + str(BUILD) + "*' } | Stop-Process -Force")
    subprocess.run(["powershell", "-NoProfile", "-Command", command], capture_output=True)
    time.sleep(1.0)


def rebuild(mode=-1, limit=560):
    """Açık testleri kapatır, denetler, derler."""
    stop_all()
    state = compile_all()
    if "ERRORS" in state or " hata" in state:
        return state
    build(mode)
    result = wait_build(limit)
    if "complete player export" in result:
        build(0)
        result = wait_build(limit)
    return state + " | " + result[-90:].strip()


def read_tests(names, show=60):
    """Test günlüklerinden önemli satırlar."""
    report = []
    for name in names:
        log = W / "tests" / name / f"test_{name}.log"
        lines = log.read_text(encoding="utf-8", errors="replace").splitlines() if log.exists() else []
        keep = [line[:260] for line in lines if re.search(r"LEVEL|FLOOR|FAILED|TIMEOUT|STUCK|NO PATH|aim problem|Exception|\[Error|RESULT|aboard|EXCEPTION|not operated", line) and "train state" not in line]
        report.append(f"== {name}: {len(lines)} satır, son: {lines[-1][:120] if lines else ''}")
        report.extend(keep[:show])
    return "\n".join(report)


def run_tests(jobs, *common, limit=440, width=640, height=360):
    """jobs = {ad: (seçenekler)}. Paralel çalıştırır, bitince ya da süre dolunca özet döndürür."""
    started = {}
    for name, options in jobs.items():
        started[name] = launch(*options, *common, name=name, width=width, height=height)
    deadline = time.time() + limit
    while time.time() < deadline and any(item[0].poll() is None for item in started.values()):
        time.sleep(2)
    return read_tests(list(started))
