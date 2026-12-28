# ARALIK

Backrooms esintili, birinci şahıs, tek kişilik ya da 2–8 kişilik co-op psikolojik korku ve hayatta kalma oyunu (Unity 6 + URP).

> **Özel depo.** Bazı 3B modeller BlenderKit "Royalty Free" lisanslıdır: oyunun içinde kullanılabilir, ama model olarak yeniden dağıtılamaz. Bu depoyu herkese açık yapmayın. Ayrıntılar: [LISANSLAR.md](LISANSLAR.md)

## Açma

- Unity **6000.7.0f1** ile `Unity Hub > Add project from disk` üzerinden bu klasörü açın. `Library` klasörü ilk açılışta yeniden oluşturulur; bu birkaç dakika sürer.
- Başlangıç sahnesi `Assets/Scenes/Boot.unity`. Bölümler çalışma anında prosedürel olarak üretilir.
- Windows sürümü: `File > Build Profiles > Windows`, ya da editör betiğinden çağrılan `Aralik.EditorTools.Builder.Windows(string folder, int final)` metodu.
- Hazır derlenmiş Windows sürümü bu deponun [**Releases**](https://github.com/nihat12332/ARALIK/releases) bölümünde.

## Klasörler

| Yol | İçerik |
|---|---|
| `Assets/Scripts/Runtime` | Oyun kodu: dünya üretimi, yaratık yapay zekâsı, ağ, arayüz, ses, testler |
| `Assets/Scripts/Editor`, `EditorServer` | Derleme, önizleme, LOD denetimi, içerik içe aktarma |
| `Assets/Art` | Modeller (LOD0–3, PBR), yüzeyler, karakterler, `LICENSES.md` |
| `Assets/Resources` | Sesler, metinler (TR/EN), levhalar, arayüz |
| `Tools` | Blender ve Python varlık hattı (model, doku, karakter, ses, konuşma) ve kaynak kayıtları |
| `PROGRESS.md` | Geliştirme ilerlemesi, testler, açık işler |

Oyun için gereken işlenmiş varlıklar projeye dahildir. `Tools` isteğe bağlı geliştirme araçlarıdır; yeniden üretim için dış kaynak dosyaları, Blender ve ek Python paketleri gerekebilir. Ham indirme önbelleği depoda yoktur.

## Otomatik testler (derlenmiş oyunda)

```
ARALIK.exe -autotest 1 -from 1 -to 9 -seed 100 -difficulty 2 -optional 1
ARALIK.exe -host 1 -players 4 -level 7 -loopback -netlag 80 -netloss 3      (+ istemciler: -join 127.0.0.1)
ARALIK.exe -benchmark 0+2 -levels 1+6+7 -seconds 40
ARALIK.exe -uitour tr+en
```

Bilinen sınırlar ve doğrulanmamış hedefler `PROGRESS.md` içinde listelenmiştir (ör. Intel UHD 730 ölçümü yapılmadı).
