# NO RETURN 0.11.2 — sürüm doğrulaması ve uzun testin sonuçları

**Bir saatlik ölçümün sürümü 0.11.1'dir.** Tek oyunculu 3643,4 s ve 9 ölüm/yeniden başlatma döngüsünden sonra normal çıktı. Co-op 3612 s host, 3600 s istemci çalışma penceresiyle tamamlandı; dokuz bölüm yüklemesinde harita özetleri eşleşti. Süreç bitiş kodları başarılı olsa da eşitleme sonradan karşılaştırıldığında 697 kararlı örneğin 89'unda dekor konumu özeti farklıydı. Önceki derlemenin uzun co-op testi bu nedenle koşulsuz onay değildir.

**Düzeltme:** eski kurucu tam hassasiyetli konumu kullanıyor, istemci ağın 1/64 m adımlı konumunu alıyordu. 0.11.2, kalıcı hareketli dekor konumunu ağdaki değere yuvarlayıp hem host hem snapshot hem normal yayında aynı konumu kullanır. Son pakette 2 ve 8 süreçli regresyonlar geçti; bu düzeltmeden sonra tam birer saatlik seri tekrarlanmadı. Son paketin 38 sn kesinti testi de geçti.

**Bellek ve takılmalar:** 0.11.1 solo 5/30/60 dk süreç özel belleği sırasıyla 1110/1511/1614 MiB; paylaşılan GPU belleği 11/11/15 MiB. İlk ve son anlar aynı kaynak kümesinin aynı anda yüklendiği noktalar değil. Menüde yaklaşık 791/2411/2831. saniyelerde 1022/1017/1022 nesne, 47/47/47 ses kaynağı ve 25/25/25 RenderTexture ölçüldü. Nesne/ses havuzları bu örneklerde başlangıca yakın seviyeye dönüyor fakat özel bellek artışı ve yavaş kareler var; bellek sızıntısı yoktur veya 60 FPS sabittir iddiası çıkmaz. 60. dakika solo penceresi 57 FPS, %1 düşük 21,7 FPS. Şüpheli kaynaklar için aynı seed üzerinde ısınmış başlangıca karşı Memory Profiler snapshot karşılaştırması açık iştir.

**Ölçüm koşulları:** aşağıdaki 0.11.1 bir saatlik co-op koşusunun son bölümünde düzeltme build'i ve kısa görünürlük/editör kontrolü de bu makinede çalıştı. İşletim sistemi ve tüm-kart yüküne etkilerini tek süreç performansı diye yorumlamayın. RTX 4060 Laptop ve UHD 730 birbirinin yerine kullanılmaz.

---
## Kaydedilmiş ölçüm tablosu ve yöntem (0.11.1, 0/5/10/15/30/60 dakika)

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

## Gerçek ölçüm durumu — 2026-12-29 20:42:15

Test dizisi: **TAMAMLANDI. Süre ve eşitleme kayıtları ayrı incelenmeli.**

### solo60

Son örnek: 3641 saniye. Süreç sonucu: 3643,4 RESULT PASSED errors 0 (sonuç satırı yoksa tamamlanmamıştır).

| dk (hedef) | gerçek s | sahne/kat | FPS / %1 düşük | CPU/GPU ms | draw / SetPass / üçgen | AI / fizik ms | nesne / ses kaynağı / yaratık | süreç özel MiB | CPU% / kart GPU% | süreç VRAM / paylaşılan MiB | kart °C / W | gelen / giden KiB |
|---:|---:|---|---|---|---|---|---|---:|---|---|---|---|
| 0 | 11 | Playing/1 | 47.4 / 2.3 | 3.82 / 1.43 | 77 / 33 / 8301 | 0.144 / 0.155 | 1138 / 46 / 2 | 1053 | 5.9 / 40 | 279 / 10 | 65.15 / 51.51 | 0 / 0 |
| 5 | 301 | Playing/1 | 60.0 / 59.6 | 0.40 / 1.05 | 190 / 49 / 83303 | 0.016 / 0.127 | 1774 / 46 / 2 | 1110 | 1.69 / 36 | 369 / 11 | 58.12 / 47.67 | 0 / 0 |
| 10 | 601 | Playing/2 | 60.0 / 59.4 | 0.60 / 1.85 | 208 / 51 / 86251 | 0.024 / 0.128 | 1737 / 46 / 2 | 1354 | 2.52 / 34 | 483 / 12 | 60.21 / 47.09 | 0 / 0 |
| 15 | 901 | Playing/3 | 60.0 / 58.2 | 0.55 / 1.51 | 96 / 37 / 22376 | 0.025 / 0.144 | 921 / 57 / 2 | 1353 | 2.65 / 46 | 453 / 11 | 68.68 / 64.78 | 0 / 0 |
| 30 | 1801 | Playing/5 | 60.0 / 58.1 | 0.58 / 3.54 | 95 / 36 / 37040 | 0.020 / 0.137 | 2604 / 45 / 2 | 1511 | 2.72 / 28 | 581 / 11 | 49.23 / 18.13 | 0 / 0 |
| 60 | 3601 | Playing/1 | 57.0 / 21.7 | 2.08 / 4.23 | 84 / 41 / 6821 | 0.035 / 1.305 | 2193 / 47 / 2 | 1614 | 3.88 / 33 | 609 / 15 | 49.37 / 13.13 | 0 / 0 |

Kayıt sonu: 3245,8 round 8 level 1 · 3608,9 died: Ended · 3643,4 RESULT PASSED errors 0

### coop60host

Son örnek: 3611 saniye. Süreç sonucu: 3619,3 RESULT PASSED errors 0 (sonuç satırı yoksa tamamlanmamıştır).

| dk (hedef) | gerçek s | sahne/kat | FPS / %1 düşük | CPU/GPU ms | draw / SetPass / üçgen | AI / fizik ms | nesne / ses kaynağı / yaratık | süreç özel MiB | CPU% / kart GPU% | süreç VRAM / paylaşılan MiB | kart °C / W | gelen / giden KiB |
|---:|---:|---|---|---|---|---|---|---:|---|---|---|---|
| 0 | 11 | Playing/1 | 39.6 / 1.3 | 8.06 / 1.39 | 122 / 56 / 65983 | 0.240 / 0.143 | 1167 / 48 / 2 | 1121 | 5.38 / 35 | 318 / 10 | 53.24 / 32.22 | 6 / 10 |
| 5 | 301 | Playing/1 | 51.4 / 13.4 | 4.70 / 3.13 | 101 / 53 / 45791 | 0.038 / 1.538 | 1615 / 48 / 2 | 1135 | 4.25 / 27 | 351 / 10 | 56.71 / 22.82 | 670 / 873 |
| 10 | 601 | Playing/2 | 57.9 / 17.8 | 1.47 / 2.72 | 70 / 40 / 70873 | 0.049 / 0.445 | 1339 / 47 / 2 | 1295 | 3.6 / 26 | 462 / 12 | 57.23 / 28.19 | 1356 / 1766 |
| 15 | 901 | Playing/3 | 59.9 / 57.9 | 0.61 / 3.22 | 83 / 43 / 60309 | 0.024 / 0.159 | 712 / 58 / 2 | 1336 | 3.14 / 30 | 434 / 10 | 54.45 / 25.56 | 2042 / 2659 |
| 30 | 1801 | Playing/5 | 59.8 / 48.4 | 0.72 / 2.97 | 90 / 45 / 77486 | 0.019 / 0.154 | 2016 / 46 / 2 | 1496 | 3.74 / 40 | 538 / 9 | 63.17 / 58.31 | 4102 / 5260 |
| 60 | 3601 | Playing/1 | 60.0 / 58.7 | 0.64 / 3.05 | 121 / 57 / 60407 | 0.016 / 0.148 | 1109 / 48 / 2 | 1614 | 3.3 / 36 | 571 / 12 | 54.45 / 29.54 | 8191 / 10724 |

Kayıt sonu: 3619,3 SOAK end seconds 3612 levels 9 intervals 362 voices 56289600 · 3619,3 RESULT PASSED errors 0

### coop60guest

Son örnek: 3601 saniye. Süreç sonucu: 3605,7 RESULT PASSED errors 0 (sonuç satırı yoksa tamamlanmamıştır).

| dk (hedef) | gerçek s | sahne/kat | FPS / %1 düşük | CPU/GPU ms | draw / SetPass / üçgen | AI / fizik ms | nesne / ses kaynağı / yaratık | süreç özel MiB | CPU% / kart GPU% | süreç VRAM / paylaşılan MiB | kart °C / W | gelen / giden KiB |
|---:|---:|---|---|---|---|---|---|---:|---|---|---|---|
| 0 | 11 | Playing/1 | 47.5 / 2.6 | 68.17 / 0.00 | 0 / 0 / 0 | 0.000 / 0.194 | 1207 / 48 / 2 |  |  /  |  /  |  /  | 17 / 12 |
| 5 | 301 | Playing/1 | 54.5 / 16.4 | 10.76 / 0.00 | 0 / 0 / 0 | 0.000 / 1.485 | 1611 / 48 / 2 |  |  /  |  /  |  /  | 880 / 689 |
| 10 | 601 | Playing/2 | 58.0 / 21.4 | 18.57 / 0.00 | 0 / 0 / 0 | 0.000 / 0.490 | 1339 / 47 / 2 |  |  /  |  /  |  /  | 1773 / 1390 |
| 15 | 901 | Playing/3 | 60.0 / 58.7 | 1.79 / 0.00 | 0 / 0 / 0 | 0.000 / 0.172 | 693 / 58 / 2 |  |  /  |  /  |  /  | 2666 / 2090 |
| 30 | 1801 | Playing/5 | 59.9 / 53.9 | 4.22 / 0.00 | 0 / 0 / 0 | 0.000 / 0.188 | 2064 / 46 / 2 |  |  /  |  /  |  /  | 5267 / 4191 |
| 60 | 3601 | Playing/1 | 60.0 / 57.4 | 0.00 / 0.00 | 0 / 0 / 0 | 0.000 / 0.175 |  /  / 2 |  |  /  |  /  |  /  | 10731 / 8361 |

Kayıt sonu: 3605,7 SOAK end seconds 3600 levels 9 intervals 360 voices 57415680 · 3605,7 RESULT PASSED errors 0
