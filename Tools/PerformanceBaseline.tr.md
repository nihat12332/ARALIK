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

**Yardımcı doğrulama yükleri:** Birinci uzun koşuda editörün 144 harita denetimi ve kaynak arşivleme kısa süreli ek CPU/disk yükü oluşturdu. Negatif ağ testleri 2026-12-29T19:17:54+03:00 ile 2026-12-29T19:18:33+03:00 arasında aynı bilgisayarda başsız çalıştı. Özellikle bu pencereleri tek başına performans regresyonu saymayın.
