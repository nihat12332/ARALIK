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
