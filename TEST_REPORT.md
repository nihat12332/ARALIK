# NO RETURN 0.11.2 — Windows kabul testi

**Teslim paketi:** 0.11.2, ağ protokolü 13. Önemli ayrım: aşağıdaki kısa kabul testleri son ikili dosyada, iki ayrı bir saatlik test ise önceki 0.11.1 ikili dosyasında yapıldı. Son derleme Unity 6000.7.0f1 / URP 17.7.0, Windows x64, D3D11, Mono, LZ4HC; 305 saniye, 0 hata, 23 uyarı.

| Son Windows paketinde sınanan | Gözlenen |
|---|---|
| Gerçek UDP kesintisi | Farklı host ve istemci süreçleri arasındaki loopback UDP trafiği iki yönde 38 s kesildi. Kesinti başlangıcından 38,8 s sonra gerçek yeni oturum, ilk otomatik deneme, aynı oyuncu 1, aynı konum (0,0 m fark), çantada iki hap. Yer Altı ve Boru Tünelleri tamamlandı. Host ve istemci `RESULT PASSED errors 0`. |
| Yeni sürümde harita eşitliği | Kabul çiftinde Yer Altı `9D513BA9A5CB3783`, Boru Tünelleri `5A2C939B2905A0B7`; her iki süreç aynı değerleri yazdı. |
| Dekor düzeltme regresyonu | Host dekoru özellikle yuvarlama sınırına taşıdı; gerçek otorite ve istemci verileri karşılaştırıldı. İki süreç, iki bölüm, 14 kararlı ortak örnek: entity, dekor, su seviyesi, yerdeki eşya, kendi çantası ve tren/durum uyuşmazlığı 0. |
| Dolu oda | 1 grafik host + 7 başsız istemci. Otel → Market → Metro, üç harita aynı; yedi istemcinin her biri 16 kararlı ortak örnek verdi (112 istemci-örnek). İncelenen durum alanlarında 0 uyuşmazlık. Host ve 7 istemcinin süreç testleri geçti. Bu 8 farklı bilgisayar değildir. |
| UI | Son Windows paketinde TR/EN turu geçti. 118 kare alındı; ana menü, yerel lobi ve İngilizce ayarlar örneklem üzerinden görsel olarak incelendi. |
| Ses | 38 s kesintili kabul sonunda host 2.325.120, istemci 2.369.280 sentetik Opus örneği çözdü. Fiziksel mikrofon ve insan sesli radyo/mesafe deneyimi sınanmadı. |
| Görünürlük | Editörün gerçek grid ve keypad bileşeninde kapalı kapı 3, açık kapı 8 hücre gösterdi. Aynı kamera konumunda kapı durumu görünürlüğü yeniledi. Gizli panelin renderer'ı çizilmedi; collider/etkileşim kaldı, panel kapalıyken değişen durum geri görünür olduğunda korundu. Ofis 1987 örneğinde 1296 açık hücrenin 29'u bu bakış noktasında görünürdü; bu değer FPS kazancı değildir. |
| İçerik | Dokuz bölüm türü, sekiz tohum ve iki oyuncu/zorluk kombinasyonu: 144 üretim, 0 nihai başarısızlık. Denetim görev sırası ve geçilebilirlik içindir. 14 karakter dosyasında dört LOD, kemik/indeks sınırları ve normalize ağırlıklar incelendi. |
| Paket | 214 oyun dosyası + 3 belge. ZIP CRC ve teslim kopyası SHA-256 doğrulandı. `c70733973255114afe5a0522453b05a71679fff1f8b1bcecd4c5039be70f52c9` |

**Sınır:** ayrı internet ağları, Unity Relay sunucusu, Radmin'in gerçek adaptörü ve UHD 730 bu testlerde yok. Önceki 5 negatif bağlantı testi aşağıda; son paketteki referans ağ sürümü 13'tür. Eklerdeki önceki ZIP parmak izi ve ağ sürümleri tarihsel verilerdir.

---
## Önceki 0.11.1 sürümü — tarihsel karşılaştırma ve ham test yöntemleri

# NO RETURN 0.11.1 — Windows kabul testi

## Ne test edildi?
Unity Editor yerine Windows yayın build'i: aynı PC üzerinde grafik çıkışlı bir kurucu ve ikinci, başsız bir istemci. Tohum 1987, zorluk 1, iki oyuncu, yerel UDP. İstemci trafiğine test katmanında 35 ms gecikme, değişken gecikme ve güvenilmez paketlere %2 kayıp eklendi. UDP yönlendiricisi iki yönü de 38 saniye kesti. Taşıma sürücüsü bu sırada çalışmaya devam etti. Bu bir WAN veya Relay testi değildir.

| Denetim | Sonuç |
|---|---|
| Windows build | Unity 6000.7.0f1, 0 hata, 23 uyarı; build 142 s. Uyarılar arasında eski URP API kullanımları ve Cloud proje bağlantısının eksikliği var. |
| Geçici kesinti ve gerçek dönüş | İstemci kesintiyi 9,1. saniyede başlattı; 47,9. saniyede başka bir Session örneği, aynı levelSerial 1, oyuncu 1, 2 hap, 0,0 m konum farkı. 30 s sessizlik algılandı; ilk otomatik deneme başarılı. |
| Haritalar | Yer Altı her iki süreçte 9D513BA9A5CB3783; Boru Tünelleri her iki süreçte 2843759AC623E28C. |
| Görev ve geçiş | Host iki katın çözüm planını bitirdi, istemci kat geçişine eşlik etti. İki katta da görev robotu için zorunlu kurtarma müdahalesi 0. Yanına koşan istemci bazı geçici yürüyüş hedeflerinde süreyi doldurdu; genel navigasyon hatasız kabul edilmedi. |
| Durumlar | Dönüşten sonraki ortak simülasyon saatlerinde, iki oyuncu bağlı ve durum en az 0,6 saniyedir değişmemişken 27 karşılaştırma; toplu entity durum özetinde 0 uyuşmazlık. Anlık geçişlerde aynı karede eşitlik beklenmez. Özet; kapı/etkileşim durumlarını kapsar, her olası eylem dizisine kanıt değildir. |
| Yaratıklar | Aynı kararlı örneklerin iki tarafta mevcut yaratıkları için en büyük yatay konum farkı yaklaşık 0,14 m (kayıtlar 0,1 m hassasiyetinde). |
| Ses | Sentetik konuşma üretimi, Opus ile gönderim ve çözme. Son satırlarda host 2.398.080, istemci 2.447.040 çözülmüş örnek. Gerçek mikrofon, radyo tuşu ve oda yankısı kulakla doğrulanmadı. |
| Sonuç | Kurucu 199,7 s ve istemci 197,7 s; ikisi de `RESULT PASSED errors 0`. |
| Paket | Windows ZIP'i 214 build dosyası ve 3 doküman içerir; arşiv CRC, dosya boyutları, çalıştırılabilir dosya ve kaynak/teslim SHA-256 eşleşmesi kontrol edildi. SHA-256: `9b0db47b2b0f2512c78685a9c9d54c56cee9b70d1b1f01fbe31f472c3aab8891`. |

İlk denemede veri kesintisinden sonra bekleyen paket eski oturumu kısa süre canlı göstermişti. Bu testin yeşil sonucu kabul edilmedi. Yeni referans, güncel seri ve çanta şartı eklendi; yukarıdaki değerler düzeltme sonrası tekrardan gelir. Kanıt: teslimde `Kabul-host.log` ve `Kabul-guest.log`. Test oyuncularının kayıtları salt okunur; kullanıcının ilerlemesinin üzerine yazılmaz.

## Sınırlar
Kullanıcının iki bilgisayarından kopma günlükleri yok. Bildirilen hatanın bütün olası nedenleri tek bir sebebe indirgenemez. Radmin kurulu iki makine, iki farklı internet, canlı Relay, host taşıma, fiziksel mikrofonlar, sekiz gerçek kişi ve UHD 730 bu kabulün dışında. Önceki sürümün sekiz süreçli denemesi bu sürümün yeni testi değildir.

## Uzun testler
`Tools/Endurance-Windows.ps1` gerçek zamanla ardışık çalışır: aynı sahnede menü sınırsız/60 karşılaştırması, ardından tek oyunculu döngü, ardından 1 host + 1 istemci. Durum ve zaman damgalı ham ölçümler teslimde `Olcumler` altındadır. Saat ölçeği hızlandırılmaz. Ayrıntılar PERFORMANCE_REPORT.md içinde.

## Editör yayın kapısı ve harita geçilebilirliği
Unity 6000.7.0f1 batch editöründe `Aralik.EditorTools.Builder.CheckRelease` sonucu PASSED. Kimlik boşken internet yayımlama komutu derlemeye başlamadan beklenen hatayla durdu (cloud_bound=False, unlinked_release_blocked=True). Pozitif bulut dalı için sahibinin UGS projesi gerekiyor.

Sekiz ana bölüm ve gizli Eşik için 1987–1994 tohumları, 1 oyuncu / zorluk 1 ve 8 oyuncu / zorluk 3 kombinasyonlarında sınandı: 144 üretim, 0 nihai ret. Her kabulde görev sırası, gerekli eşyalar, kapılar ve mobilyalarla navigasyon denetimi açık. En zor örnekte geçerli yerleşim 12. denemede bulundu. Bu sonuç 144 insan oynanışı, çevrimiçi oturum ya da yaratık dengesi testi değildir. Ham çıktı teslimde Harita-Denetimi.txt dosyasında.

## Olumsuz bağlantı senaryoları — son Windows paketi

Ayrı Windows süreçleri, loopback, sentetik parola; kurucu yalnız sınama boyunca açık. Hata testi yalnız bir metin görünmesini değil, beklenen neden anahtarı ve başarılı test çıkışını denetledi.

| Senaryo | Gözlenen sebep |
|---|---|
| Yanlış parola | Parola yanlış. |
| Protokol farkı | Oyun sürümleri farklı (kurucunun ağ sürümü 12, seninki 14). İkinizin de aynı ZIP'i kullanması gerekiyor. |
| Relay kodu, proje bağlı değil | Bu sürüm bir Unity projesine bağlı değil, internet kodu kullanılamaz. Aynı ağ, Radmin VPN veya adresle bağlanabilirsiniz. |
| Geçersiz port | Kod ya da adres anlaşılamadı. Kurucunun lobide gördüğü kodu ya da adresini yaz, örnek: 26.10.20.30 veya 192.168.1.5:27870. |
| Yanıtsız adres | Kurucuya ulaşılamadı: 127.0.0.1:30829 yanıt vermedi. |

Beş senaryonun beşi geçti. Bağlantının neden koptuğu protokol tarafından bildirilmiyorsa oyun ağ/servis ihtimallerini ayrı tutar; kayıt olmadan asıl sebebi varsaymaz.

## Karakter verisi / LOD

Yayın kaynaklarının 14 karakter dosyası ikili biçimden okunarak doğrulandı: hiyerarşi, 66 kemik, sonlu koordinatlar, normalize ağırlıklar, indeks sınırları ve monoton azalan dört LOD. Eşik kopyası oyuncu meshini kullanır. Bu sayısal kontrol ekranda geçiş kalitesini veya animasyonun korkutuculuğunu ölçmez.

| Anahtar | LOD0 | LOD1 | LOD2 | LOD3 (üçgen) |
|---|---:|---:|---:|---:|
| anonscu | 15999 | 7499 | 3199 | 1300 |
| bekci | 16999 | 7999 | 3399 | 1300 |
| dinleyen | 15000 | 7000 | 3000 | 1200 |
| durgun | 15999 | 7999 | 3400 | 1400 |
| gozcu | 12000 | 5999 | 2599 | 1099 |
| komsu_e | 15000 | 7499 | 3200 | 1299 |
| komsu_k | 15000 | 7500 | 3199 | 1300 |
| konuk | 14998 | 7499 | 3199 | 1300 |
| kukla | 6999 | 3598 | 1599 | 700 |
| kuklaci | 15999 | 7499 | 3200 | 1502 |
| kurum | 15000 | 7000 | 3000 | 1200 |
| oyuncu | 16000 | 7599 | 3200 | 1299 |
| sonuk | 14999 | 7000 | 3000 | 1199 |
| yolcu | 14999 | 7499 | 3199 | 1300 |
