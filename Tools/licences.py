"""Writes the list of sources and licences next to the art and for the delivery folder."""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "Aralik" / "Assets"
EXTRA = ROOT / "dl" / "extra"
RECORDS = json.loads((ROOT / "dl" / "licenses.json").read_text(encoding="utf-8"))
SOUNDS = json.loads((ROOT / "dl" / "sound" / "catalog.json").read_text(encoding="utf-8"))

VOICES = [
    ("kk_KZ-issai-high", "Türkçe anlatım (Kazakça model, Türkçe sesbirimlerle)", "ISSAI Kazakh TTS", "CC BY 4.0", "https://github.com/IS2AI/Kazakh_TTS"),
    ("en_US-norman-medium", "İngilizce anlatım", "LibriVox kayıtları, Bryce Beattie", "Kamu malı", "https://librivox.org"),
    ("en_US-john-medium", "İngilizce anlatım", "LibriVox kayıtları, Bryce Beattie", "Kamu malı", "https://librivox.org"),
    ("en_US-kristin-medium", "İngilizce anlatım", "LibriVox kayıtları, Bryce Beattie", "Kamu malı", "https://librivox.org"),
    ("en_US-bryce-medium", "İngilizce anlatım", "Bryce Beattie", "Kamu malı", "https://brycebeattie.com/files/tts/"),
    ("en_US-ljspeech-high", "İngilizce anlatım", "LJ Speech", "Kamu malı", "https://keithito.com/LJ-Speech-Dataset/"),
]


def used_sounds():
    """Recordings that really went into the game: every name found in the two sound scripts."""
    source = "".join((ROOT / "tools" / name).read_text(encoding="utf-8") for name in ("sounds.py", "voice.py"))
    used = [stem for stem in SOUNDS if re.search(re.escape(stem) + r"\b", source)]
    for stem in SOUNDS:
        if stem.startswith("musicbox_") and stem not in used:
            used.append(stem)
    return sorted(used)


def used_portraits():
    path = EXTRA / "portraits" / "records.json"
    return json.loads(path.read_text(encoding="utf-8"))


def table(rows, head):
    lines = ["| " + " | ".join(head) + " |", "|" + "---|" * len(head)]
    for row in rows:
        lines.append("| " + " | ".join(str(cell).replace("|", "/").replace("\n", " ").strip() for cell in row) + " |")
    return "\n".join(lines)


def build():
    props = sorted(folder.name for folder in (ASSETS / "Art" / "Props").iterdir() if folder.is_dir())
    models = [(name, r["ad"], r["yazar"], f"{r['kaynak']}, {r['lisans']}", r["url"]) for name, r in sorted(RECORDS.items()) if name in props]
    raw = [(name, r["ad"], r["yazar"], f"{r['kaynak']}, {r['lisans']}", r["url"]) for name, r in sorted(RECORDS.items()) if name == "cali"]
    own = [name for name in props if name not in RECORDS]
    surfaces = [(name[6:], r["ad"], r["yazar"], f"{r['kaynak']}, {r['lisans']}", r["url"]) for name, r in sorted(RECORDS.items()) if name.startswith("yuzey_")]
    sounds = used_sounds()
    count = {}
    for row in models:
        count[row[3]] = count.get(row[3], 0) + 1
    overview = ", ".join(f"{key}: {value}" for key, value in sorted(count.items(), key=lambda pair: -pair[1]))
    parts = [
        "# ARALIK - Kaynaklar ve lisanslar",
        "",
        "Bu dosya oyunda kullanılan dış kaynakların tamamını listeler. Liste, varlık hattının indirme kayıtlarından üretilmiştir.",
        "(This file lists every external source used in the game. Names of works, authors and licences are given as published.)",
        "",
        "## Dikkat edilecekler",
        "",
        "- **BlenderKit Royalty Free** modeller oyunun içinde, ticari olarak da kullanılabilir; model olarak yeniden satılamaz veya dağıtılamaz."
        " Bu yüzden Unity proje klasörünü (içindeki FBX ve dokularla) herkese açık bir depoya koymayın. Derlenmiş oyunu paylaşmak serbesttir.",
        "- **CC BY 4.0** yalnız Türkçe konuşma sesinin eğitildiği veri kümesinde geçer; ad verme şartı bu dosyayla ve oyundaki jenerikle karşılanır.",
        "- Diğer modeller, kaplamalar, sesler ve portreler CC0 / kamu malıdır, ad verme zorunluluğu yoktur; yine de aşağıda yazılıdır.",
        "- **BigSoundBank** ses dosyalarını CC0 ile yayımlar ama betikle toplu indirme istemez. Buradaki kayıtlar geliştirme sırasında otomatik indirildi."
        " Siteyle temiz bir ilişki isterseniz ücretsiz hesapla aşağıdaki sayfaları favorilere ekleyip tek paket ve imzalı lisans belgesi alabilirsiniz.",
        "",
        f"## 3B modeller ({len(models)})",
        "",
        overview + ". Modeller Blender'da gerçek ölçüsüne getirildi, sadeleştirildi (LOD0-3) ve tek PBR doku setine pişirildi.",
        "",
        table(models, ("Oyundaki ad", "Özgün ad", "Yazar", "Kaynak ve lisans", "Bağlantı")),
        "",
        "Ağaç ve çit bitkilerinin yaprak dokusu:",
        "",
        table(raw, ("Oyundaki ad", "Özgün ad", "Yazar", "Kaynak ve lisans", "Bağlantı")),
        "",
        f"## Bu oyun için modellenenler ({len(own)})",
        "",
        "Hazır karşılığı bulunamayan veya oyun ölçüsüne uymayan parçalar Blender'da bu oyun için yapıldı. Üzerlerindeki etiketler ve markalar kurgudur.",
        "",
        ", ".join(own) + ".",
        "",
        f"## Yüzey kaplamaları ({len(surfaces)})",
        "",
        table(surfaces, ("Oyundaki ad", "Özgün ad", "Yazar", "Kaynak ve lisans", "Bağlantı")),
        "",
        "## İnsan gövdesi, iskelet ve hareketler",
        "",
        table([
            ("Erkek ve kadın gövde ağı", "Human Base Meshes v1.4.1", "Blender Studio ve topluluk", "CC0 1.0", "https://www.blender.org/download/demo-files/"),
            ("İskelet ve hareketler", "Mesh2Motion", "Mesh2Motion projesi ve katkıda bulunanlar", "CC0 1.0 (modeller, iskeletler, hareketler)", "https://mesh2motion.org/"),
        ], ("Oyunda", "Özgün ad", "Yazar", "Lisans", "Bağlantı")),
        "",
        "Giysiler, yüzler ve yaratık biçimleri bu oyun için üretildi.",
        "",
        "## Konuşma",
        "",
        "Bant kayıtları, anonslar ve yaratık çağrıları Piper (MIT) ile sentezlendi, sonra bant/hoparlör/oda işlemesinden geçirildi. Gerçek kişi sesi yoktur.",
        "",
        table(VOICES, ("Ses modeli", "Oyunda", "Veri", "Lisans", "Bağlantı")),
        "",
        f"## Otel portreleri ({len(used_portraits())} indirildi)",
        "",
        table([(r["title"], r["license"], r["url"]) for r in used_portraits()], ("Eser", "Lisans", "Bağlantı")),
        "",
        "## Yazı tipleri",
        "",
        table([
            ("Barlow, Barlow Condensed", "Jeremy Tribby", "SIL Open Font License 1.1"),
            ("Caveat", "Impallari Type", "SIL Open Font License 1.1"),
            ("Courier Prime", "Quote-Unquote Apps", "SIL Open Font License 1.1"),
            ("Special Elite (yalnız basılı etiket görsellerinde)", "Astigmatic", "Apache License 2.0"),
        ], ("Yazı tipi", "Yazar", "Lisans")),
        "",
        "## Yazılım",
        "",
        table([
            ("Unity 6 motoru, URP, Input System, Transport, Burst, Collections, Mathematics", "Unity Technologies", "Unity Companion License"),
            ("Concentus 2.2.3 (Opus ses kodeği)", "Logan Stromberg, Xiph.Org, Skype, CSIRO, Microsoft", "BSD 3-Clause (metni aşağıda)"),
            ("Unity Gaming Services: Core, Authentication, Multiplayer (Relay), QoS, Wire, Deployment", "Unity Technologies", "Unity Terms of Service, https://unity.com/legal"),
            ("Newtonsoft.Json (Unity paketi 3.2.2)", "James Newton-King, Unity Technologies", "Unity Companion License (paket), MIT (kitaplık)"),
        ], ("Bileşen", "Yazar", "Lisans")),
        "",
        f"## Ses kayıtları ({len(sounds)})",
        "",
        "BigSoundBank.com, Joseph Sardin ve katkıda bulunanlar. Lisans: CC0 (public domain), \"Free and royalty-free\". Oyundaki sesler bu kayıtların"
        " kesilmiş, süzülmüş ve üst üste bindirilmiş hâlleri ile sentezle üretilen seslerdir.",
        "",
        table([(SOUNDS[stem]["title"], stem, SOUNDS[stem]["page"]) for stem in sounds], ("Kayıt", "Dosya", "Sayfa")),
        "",
        "## Lisans metinleri",
        "",
        "### Concentus",
        "",
        "```",
        concentus(),
        "```",
        "",
        "### SIL Open Font License 1.1",
        "",
    ]
    for name in ("Barlow", "Caveat", "CourierPrime"):
        text = (EXTRA / "libs" / "fonts" / f"OFL-{name}.txt").read_text(encoding="utf-8", errors="replace")
        if name == "Barlow":
            parts += ["```", text.strip(), "```", ""]
        else:
            parts += [text.strip().split("\n")[0], ""]
    return "\n".join(parts), {"models": len(models), "own": len(own), "surfaces": len(surfaces), "sounds": len(sounds)}


def concentus():
    import zipfile
    with zipfile.ZipFile(EXTRA / "libs" / "concentus.2.2.3.nupkg") as package:
        return package.read("LICENSE").decode("utf-8", "replace").strip()


def write(*targets):
    text, counts = build()
    for target in targets:
        Path(target).parent.mkdir(parents=True, exist_ok=True)
        Path(target).write_text(text, encoding="utf-8", newline="\n")
    return counts, len(text)


if __name__ == "__main__":
    print(write(ASSETS / "Art" / "LICENSES.md"))
