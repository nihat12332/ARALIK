"""Oturum yardımcıları: yeni Python oturumunda `from session import *` ile geri yüklenir."""
import ctypes
import json
import re
import struct
import subprocess
import sys
import time
from pathlib import Path

import numpy as np
from PIL import Image

work = Path(__file__).resolve().parents[1]
project = work
assets = project / "Assets"
runtime = assets / "Scripts" / "Runtime"
editor = assets / "Scripts" / "Editor"
shaders = assets / "Shaders"
deliver = work / "Builds"


class MemoryStatus(ctypes.Structure):
    _fields_ = [
        ("length", ctypes.c_ulong), ("load", ctypes.c_ulong), ("total", ctypes.c_ulonglong),
        ("free", ctypes.c_ulonglong), ("commit_total", ctypes.c_ulonglong), ("commit_free", ctypes.c_ulonglong),
        ("virtual_total", ctypes.c_ulonglong), ("virtual_free", ctypes.c_ulonglong), ("extended", ctypes.c_ulonglong),
    ]


def mem():
    """Boş RAM ve boş taahhüt belleği (GB)."""
    status = MemoryStatus()
    status.length = ctypes.sizeof(status)
    ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(status))
    return {"ram": round(status.free / 2**30, 2), "commit": round(status.commit_free / 2**30, 2)}


def put(relative, content, root=runtime):
    """Kaynak dosyayı yazar; içerik aynıysa dokunmaz."""
    path = Path(root) / relative
    path.parent.mkdir(parents=True, exist_ok=True)
    content = content.strip("\n") + "\n"
    if path.exists() and path.read_text(encoding="utf-8") == content:
        return "aynı"
    path.write_text(content, encoding="utf-8", newline="\n")
    return f"{path.name}: {len(content)} karakter"


def patch(relative, *pairs, root=runtime):
    """Dosyada (eski, yeni) metin değişimlerini uygular; bulunamayanı bildirir."""
    path = Path(root) / relative
    source = path.read_text(encoding="utf-8")
    missing = []
    for old, new in pairs:
        if old not in source:
            missing.append(old.strip().splitlines()[0][:90])
            continue
        source = source.replace(old, new, 1)
    path.write_text(source, encoding="utf-8", newline="\n")
    return f"{path.name}: tamam" if not missing else f"{path.name}: BULUNAMADI {missing}"


def grep(folder, pattern, globs=("*.cs",), limit=40):
    """Klasörde düzenli ifade arar."""
    found = []
    for glob in globs:
        for path in Path(folder).rglob(glob):
            for number, line in enumerate(path.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
                if re.search(pattern, line):
                    found.append(f"{path.name}:{number}: {line.strip()[:170]}")
                    if len(found) >= limit:
                        return "\n".join(found)
    return "\n".join(found)


def contact_sheet(keys, kinds=("on", "yan", "yuz"), height=560):
    """Karakter önizlemelerini tek görselde birleştirir."""
    rows = []
    for key in keys:
        cells = []
        for kind in kinds:
            path = work / "shots" / "chars" / f"{key}_{kind}.jpg"
            if path.exists():
                picture = Image.open(path).convert("RGB")
                ratio = height / picture.height
                cells.append(picture.resize((int(picture.width * ratio), height)))
        if cells:
            rows.append(cells)
    width = max(sum(c.width for c in row) for row in rows)
    canvas = Image.new("RGB", (width, height * len(rows)), (20, 20, 20))
    for index, row in enumerate(rows):
        x = 0
        for cell in row:
            canvas.paste(cell, (x, index * height))
            x += cell.width
    return canvas



def check(limit=45, assembly="runtime"):
    """Unity açmadan Roslyn ile derleme denetimi yapar."""
    data = Path(r"C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Data")
    dotnet = data / "DotNetSdk/dotnet.exe"
    csc = next(data.glob("DotNetSdk/sdk/*/Roslyn/bincore/csc.dll"))
    script = project / "Library/ScriptAssemblies"
    refs = [data / "NetStandard/ref/2.1.0/netstandard.dll"]
    refs += list((data / "NetStandard/compat/2.1.0/shims/netstandard").glob("*.dll"))
    refs += list((data / "NetStandard/compat/2.1.0/shims/netfx").glob("*.dll"))
    refs += [p for p in (data / "Managed/UnityEngine").glob("UnityEngine*.dll")]
    refs += [p for p in script.glob("Unity.*.dll") if "Editor" not in p.name and "Test" not in p.name]
    refs += list((assets / "Plugins").glob("*.dll"))
    sources = list(runtime.rglob("*.cs"))
    output = work / "check" / "Aralik.Runtime.dll"
    if assembly == "editor":
        refs += [p for p in (data / "Managed/UnityEngine").glob("UnityEditor*.dll")]
        refs += [p for p in script.glob("Unity.*Editor*.dll")]
        refs.append(output)
        sources = list(editor.rglob("*.cs")) + list((assets / "Scripts/EditorServer").rglob("*.cs"))
        output = work / "check" / "Aralik.Editor.dll"
    output.parent.mkdir(exist_ok=True)
    defines = "UNITY_6000_0_OR_NEWER;UNITY_6000_3_OR_NEWER;UNITY_6000_7;UNITY_STANDALONE;UNITY_STANDALONE_WIN;UNITY_64;ENABLE_INPUT_SYSTEM;UNITY_2022_2_OR_NEWER;NETSTANDARD2_1;NET_STANDARD_2_1"
    lines = ["-target:library", "-nologo", "-unsafe+", "-langversion:latest", "-nostdlib+", "-noconfig", "-debug-", "-optimize-", "-nowarn:0169,0649,0414,1701,1702,0067,0618", f"-define:{defines}", f'-out:"{output}"']
    lines += [f'-r:"{r}"' for r in refs]
    lines += [f'"{s}"' for s in sources]
    response = work / "check" / "args.rsp"
    response.write_text("\n".join(lines), encoding="utf-8")
    result = subprocess.run([str(dotnet), str(csc), f"@{response}"], capture_output=True, text=True, encoding="utf-8", errors="replace")
    found = [l for l in result.stdout.splitlines() if ": error" in l or ": warning" in l]
    errors = [l for l in found if ": error" in l]
    shown = []
    for line in errors[:limit]:
        shown.append(re.sub(r"^.*\\\\", "", line).replace(str(assets), ""))
    return f"{len(sources)} dosya, {len(errors)} hata, {len(found) - len(errors)} uyarı\n" + "\n".join(shown) + ("" if result.returncode == 0 or errors else result.stdout[-1500:] + result.stderr[-1500:])


sys.path.insert(0, str(work / "Tools"))
import u as umod
