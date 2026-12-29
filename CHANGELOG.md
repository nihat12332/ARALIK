# NO RETURN · 0.11.2 · Windows x64

- Dekor taşınırken host konumunu yayın biçimiyle aynı hassasiyete getirdik. Geç katılan oyuncuya gönderilen snapshot da aynı koordinatı taşır. Tüm katılımcılar 0.11.2 kullanmalı; ağ protokolü 13.
- Kararlı ortak oyun saati örneklerinde host/istemci karşılaştırma aracı; yuvarlama sınırı regresyonu, sekiz süreç ve Türkçe/İngilizce arayüz kontrolleri eklendi.
- Özel Unity Cloud projesi olmadan internet sürümü üretmeyi engelleyen editör komutu, gerçek kapı/panel görünürlük ve seed denetimleri korunuyor. Hesaba bağlı olmayan bu Windows paketine Relay çalışıyor etiketi verilmedi.

## Temel sürümün değişiklikleri

# NO RETURN · 0.11.1 · Windows x64

## Bağlantı
- Unity Transport üzerindeki mevcut protokol, Unity Authentication 3.9.1 ve Multiplayer Services 2.6.0 Relay yolu korundu. Unity Cloud bağlantısı olmayan build, LAN kodunu internet kodu olarak sunmaz ve sebebini kurucuya söyler.
- Relay kodu artık allocation cevabıyla değil transport sunucuya bağlanmayı doğrulayınca görünür. Eski bir odadaki async isteğin tamamlanması yeni odanın isteğini bloke etmez. Kaybolan Relay bağlantısı alternatif taşıma yoluyla tekrar denenebilir. Bu değişikliklerin bulut ucu henüz test edilmiyor: Project ID yok.
- Yerel koda üç aday sığarken fiziksel LAN ve VPN için ayrı yer ayrıldı. Kurucunun uygun diğer adresleri de doğrudan bağlantı için gösterilir. UDP ve DNS/Relay hazırlığındaki zaman aşımı ayrı gösterilir. Relay istemcisi bind veya connect başarısızlığını yutmaz.
- Sıralı gönderme kuyruğu alıcı başına 512 KiB ile sınırlı; sınırda sessizce görev güncellemesi kaybetmek yerine sebebi kayıtlı yeniden eşitleme gerektirir. Eski kopma bilgileri serbest bırakılır, kapanışta olay abonelikleri kaldırılır. Uyku/askıya alma sonrası eski paketlerin yeni bağlantı gibi algılanmasını engelleyen denetim eklendi.
- Dosya kilitli olduğunda geçmiş ağ günlüklerinin döndürülmesi yeni süreçte günlük yazımını kapatmaz. Eksik güvenlik duvarı betiğine yönlendiren mesajlar kaldırıldı. Hizmet istisnalarının serbest metni yerine hata türü/hizmet kodu kaydedilir.

## Oyun ve kayıt
- Mevcut ARALIK projesi üzerine NO RETURN adı, Türkçe/İngilizce slogan, açılış, logo, ikon ve Windows ürün bilgileri. İsim geçişi kopyalama temelli: hedef yokken eski ayarlar, ilerleme ve yedek taşınır; kaynak silinmez. İlerleme yazılırken geçici dosya mevcut kayıtla atomik olarak değiştirilir.
- Çalışma ağacındaki hazır model uyarlamaları, Gözcü, Kapı Bekçisi, Kuklacı ve Kukla karakterleri ve host tarafındaki davranışları pakete dahil edildi. Diğer adlar için mevcut türlerin görsel/davranış karşılıkları bulunuyor; hepsini yeni eklenmiş, dengelemesi bitmiş bağımsız türler olarak saymıyoruz.
- Eski sekiz ana bölüm ve Eşik Odası korunuyor. Yeni on iki harita bu sürümde yok.

## Ölçüm ve altyapı
- ProfilerRecorder, ayrıntılı zaman ölçümü ve kare süresi toplama artık performans göstergesi veya ölçüm koşusu açıkken etkin. Gösterim kapanınca sayaçlar bırakılır. Tek oyunculuda boş takım HUD'ını sürekli temizleme kaldırıldı.
- Varsayılan oyun sınırı 60; menünün ayrı 30/60 sınırı ve 30/60/75/90/120/144/165/240/sınırsız seçimleri var. Test komut satırı ayarları kullanıcı kayıtlarına yazılmaz.
- Ayrı Windows süreçleriyle gerçek yeniden bağlanmayı ayırt eden kabul testi; aynı kimlik/çanta ve yeni oturum şart. Zaman damgaları, host otoritesindeki durum ve yaratık konumları karşılaştırılır. Uzun süreli testlerin ham CSV'leri ile olumsuz sonuçlar da saklanır.
- Build: Unity 6000.7.0f1, URP 17.7.0, D3D11, Mono, LZ4HC. Son build 0 hata, 23 uyarı. Uyarısız build olarak sunulmuyor.

**Yayın güvenlik kontrolü:** Unity editörüne internet yayını için ayrı menü ve CI giriş noktası eklendi. Eşleştirilmemiş projede denetim binarileri üretmeden durur. Test edilen LAN Windows dosyaları bu editör değişikliğinden etkilenmez.
