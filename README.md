# NO RETURN

*There is no way back. / Geri dönüş yok.*

Backrooms esintili, birinci şahıs, tek kişilik ya da 2–8 kişilik co-op psikolojik korku ve hayatta kalma oyunu (Unity 6 + URP).

> **Özel depo.** Bazı 3B modeller BlenderKit "Royalty Free" lisanslıdır: oyunun içinde kullanılabilir, ama model olarak yeniden dağıtılamaz. Bu depoyu herkese açık yapmayın. Ayrıntılar: [LISANSLAR.md](LISANSLAR.md)

## Güncel teslim: NO RETURN 0.11.2

Windows x64 · ağ protokolü 13. Arkadaşların yalnız Windows oyun ZIP’ini kullanmalı. Kaynak paketi özeldir. Geçici kesintiden dönüş ve 8 süreçli oda son build üzerinde doğrulandı. Unity Cloud proje bağlantısı olmadığı için bu build farklı evler arasında Relay kodu üretmez. Services üzerinden kendi projeni bağladıktan sonra **NO RETURN → Yayın → İnternet için Windows paketi** ile yeni build oluştur; iki ayrı internet hattında test et. [Test kapsamı](TEST_REPORT.md) · [Performans](PERFORMANCE_REPORT.md) · [Eksikler](KNOWN_ISSUES.md).

## Açma

- Unity **6000.7.0f1** ile `Unity Hub > Add project from disk` üzerinden bu klasörü açın. `Library` klasörü ilk açılışta yeniden oluşturulur; bu birkaç dakika sürer.
- Başlangıç sahnesi `Assets/Scenes/Boot.unity`. Bölümler çalışma anında prosedürel olarak üretilir.
- Windows sürümü: `File > Build Profiles > Windows`, ya da editör betiğinden çağrılan `Aralik.EditorTools.Builder.Windows(string folder, int final)` metodu.
- Bu sürüm yerel Windows ZIP paketi olarak teslim edildi. Önceki ARALIK GitHub sürümleri bu build değildir. Bu pakette internet Relay kodu için Cloud bağlantısı eksik; [bilinen sorunları](KNOWN_ISSUES.md) okuyun.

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
"NO RETURN.exe" -autotest 1 -from 1 -to 9 -seed 100 -difficulty 2 -optional 1
"NO RETURN.exe" -host 1 -players 4 -level 7 -loopback -netlag 80 -netloss 3      (+ istemciler: -join 127.0.0.1)
"NO RETURN.exe" -benchmark 0+2 -levels 1+6+7 -seconds 40
"NO RETURN.exe" -uitour tr+en
```

Bilinen sınırlar ve doğrulanmamış hedefler `PROGRESS.md` içinde listelenmiştir (ör. Intel UHD 730 ölçümü yapılmadı).
