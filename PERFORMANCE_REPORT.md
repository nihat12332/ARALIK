# NO RETURN 0.11.1 — Performans incelemesi

**Amaç:** 1080p Yüksek ayarında beş dakika civarındaki yük artışını, sınırsız kare üretimini ve bölüm değiştirirken kalıcı nesne büyümesini ayrı ayrı ölçmek. Donanım: Ryzen 7 7435HS, RTX 4060 Laptop (8 GB), 32 GB RAM, Windows, Direct3D 11. Unity Editor ölçümü değil; gerçek Windows player. GPU yükü ve watt, tüm adaptörün değerleridir. Süreç bazlı CPU, özel bellek ve GPU belleği ayrıca izlenir. İşlemci yüzdesi tüm mantıksal işlemcilere normalize edilir.

## Aynı build, FPS sınırlı / sınırsız
Aynı prosedürel menü, aynı preset, çözünürlük, tohum ve kamera rotası; iki ayrı 75 saniyelik açılış. İlk 20 saniye hariç örneklerin medyanı. Sistemin güç eğrisi, başka işler ve sürücü frekansı denetimli laboratuvar koşullarında sabitlenmemiştir.

| 0.11.1, 1080p Yüksek | Sınırsız | 60 sınırı |
|---|---:|---:|
| FPS / %1 düşük | 501,35 / 235,70 | 60,00 / 59,15 |
| CPU / GPU kare ms | 1,32 / 1,77 | 0,46 / 0,94 |
| Oyun CPU / **tüm kart** GPU kullanımı | %13,07 / %91 | %1,79 / %40,5 |
| Kart gücü / sıcaklığı | 109,72 W / 81,83 °C | 66,08 W / 69,27 °C |
| Süreç ayrılmış / paylaşılan GPU belleği | 288 / 8 MiB | 264 / 8 MiB |

## Önce / sonra, sınır kapalı
Aynı menü senaryosunun 20–75. saniyelerindeki 10 saniyelik pencerelerin medyanı: önceki yerel NO RETURN build'inde **837,75 FPS**, %1 düşük **457,40**, GPU **0,93 ms**, kullanılan Unity belleği **604 MiB**. Son build'de **501,35 FPS**, %1 düşük **235,70**, GPU **1,77 ms**, kullanılan bellek **588,5 MiB**. Draw call medyanları da 57,5 ve 88: gerçekleşen görüş yükleri ve makine koşulları aynı değil. Bu bir FPS kazancı değildir; düşüşün tamamını tek bir değişikliğe mal etmek veya FPS sınırının etkisini motor optimizasyonu olarak göstermek doğru olmaz. Ölçüm açıkken her iki sürüm de sayaç topladı. Normal oyun için ihtiyaca bağlı profiler getirildi; bunun etkisi için sabit kamera, benzer termal durum ve tekrarlı A/B hâlâ gerekli.

## Beşinci dakika gözlemi
- Mevcut önceki 12 dakikalık sınırsız menü kaydında 30–180 s: kart yükü %76, kart gücü 95,13 W, süreç CPU %13,8 ve özel bellek 1137 MiB (medyanlar). 300–360 s: %91,5, 111,52 W, %14,5, 1140 MiB. 600–720 s: %93,5, 110,58 W, %13,8, 1141 MiB. Nesne sayısı yaklaşık 250. saniyede 972'ye ulaşıp 670. saniyeye dek bu seviyede kaldı; materyal, texture ve render texture sayıları ilgili dakika örneklerinde sabitti. Yük artışı gözlendi; bu koşuda CPU'nun %90'a çıktığı veya sürekli bellek sızıntısı olduğu gösterilmedi.
- Eski 15 dk Ofis turunda ilk 30–180 s kart yükü %75,5; 300–360 s %68. Ortalama 494,9 FPS / %1 düşük 215,1. Yani beşinci dakikada her sahnede tetiklenen sabit bir olay saptanmadı. Farklı sahneler ve kamera, sınırsız üretim ve GPU saat/güç/termal değişimi olası etkenlerdir; kullanıcının kendi sistemindeki olayın tek kesin nedeni bulunmadı.
- 0.11.1'de FPS sınırının yanı sıra profiler kaynağı yaşam döngüsü ve istemci gönderim kuyruğuna üst sınır eklendi. Yeni sunucu simülasyonu render görünürlüğüne bağlı değil. Kapalı hücreler için grid ışınları, çevre havuzları, dört detay seviyesi ile yakın/orta/uzak yaratık güncelleme aralıkları kodda mevcut; karşılaştırmalı culling açık/kapalı FPS kazancı, baked occlusion veya her LOD geçişi bu sürümde ayrıca onaylanmadı.

## Uzun çalışma yöntemi
`Tools/Endurance-Windows.ps1` önce tek başına, sonra ayrı kurucu + başsız istemciyle; 1920×1080, Yüksek, 60 sınırı. Solo: tur, ölüm, yeniden doğma, menü ve farklı bölüm döngüsü. Co-op: ses trafiği, hareket ve düzenli bölüm değişimi; oynanış kabul testindeki kopma/çanta senaryosu ayrıca TEST_REPORT.md'de. İki uzun deney eşzamanlı değil. İlk örnek ~10 s, diğer kilometre taşları gerçek geçen zamana en yakın CSV penceresidir. Gelecekteki zamanlara veri doldurulmaz. Ortalama FPS ve %1 düşük her örneğin kendi penceresini ifade eder; bütün saatin medyanı olarak okunmamalıdır. Nesne sayımı yaklaşık dakikada bir; CPU/GPU süreleri, draw, SetPass, üçgenler, AI/fizik/net/arayı̈z zamanı, özel RAM, paylaşılan VRAM vb. alanlar ham CSV'de. `gc` tahsis baytı değil koleksiyon sayacıdır; `gc_alloc_last_frame_bytes=-1` veya `gfx_mb=-1` ölçülemiyor demektir. Eksik alanlar sıfır değildir. Başsız istemcinin GPU süresi gerçek ekran çizimi sayılmaz.

Memory Profiler heap snapshot ve Frame Debugger kare kaydı alınmadı; native sızıntı, termal neden veya uzun ömürlü kaynaklar yalnız bu sayaçlarla kesin olarak elenemez. Intel UHD 730 / i5-12400 / 8 GB gerçek cihazı yok; 720p, 900p veya 1080p için 60 FPS iddiası yok.

## Gerçek ölçüm durumu — 2026-12-29 19:12:49

Test dizisi: **Çalışıyor: solo, 60 dakika**

### solo60

Son örnek: 1921 saniye. Süreç sonucu:  (sonuç satırı yoksa tamamlanmamıştır).

| dk (hedef) | gerçek s | sahne/kat | FPS / %1 düşük | CPU/GPU ms | draw / SetPass / üçgen | AI / fizik ms | nesne / ses kaynağı / yaratık | süreç özel MiB | CPU% / kart GPU% | süreç VRAM / paylaşılan MiB | kart °C / W | gelen / giden KiB |
|---:|---:|---|---|---|---|---|---|---:|---|---|---|---|
| 0 | 11 | Playing/1 | 47.4 / 2.3 | 3.82 / 1.43 | 77 / 33 / 8301 | 0.144 / 0.155 | 1138 / 46 / 2 | 1053 | 5.9 / 40 | 279 / 10 | 65.15 / 51.51 | 0 / 0 |
| 5 | 301 | Playing/1 | 60.0 / 59.6 | 0.40 / 1.05 | 190 / 49 / 83303 | 0.016 / 0.127 | 1774 / 46 / 2 | 1110 | 1.69 / 36 | 369 / 11 | 58.12 / 47.67 | 0 / 0 |
| 10 | 601 | Playing/2 | 60.0 / 59.4 | 0.60 / 1.85 | 208 / 51 / 86251 | 0.024 / 0.128 | 1737 / 46 / 2 | 1354 | 2.52 / 34 | 483 / 12 | 60.21 / 47.09 | 0 / 0 |
| 15 | 901 | Playing/3 | 60.0 / 58.2 | 0.55 / 1.51 | 96 / 37 / 22376 | 0.025 / 0.144 | 921 / 57 / 2 | 1353 | 2.65 / 46 | 453 / 11 | 68.68 / 64.78 | 0 / 0 |
| 30 | 1801 | Playing/5 | 60.0 / 58.1 | 0.58 / 3.54 | 95 / 36 / 37040 | 0.020 / 0.137 | 2604 / 45 / 2 | 1511 | 2.72 / 28 | 581 / 11 | 49.23 / 18.13 | 0 / 0 |

Kayıt sonu: 1209,7 round 3 level 4 · 1577,3 died: Ended · 1611,8 round 4 level 5

### coop60host

Bu süreçten henüz örnek yok.

### coop60guest

Bu süreçten henüz örnek yok.
