# NO RETURN — İlerleme kaydı

## 0.11.2 · teslim
Son oynanabilir Windows sürümü: 0.11.2 / protokol 13. 0.11.1 birer saatlik iki koşuyu bitirdi; uzun eşitleme incelemesi dekor pozisyon farkını ortaya çıkardı. Düzeltme, 0.11.2 yayın dosyasında gerçek iki ve sekiz süreçte doğrulandı. Kesinti sonrası dönüş, çanta, bölüm geçişi, sentetik ses, 118 karelik TR/EN UI turu geçti. 0.11.2 üzerinde tam birer saatlik koşular, canlı Relay ve fiziksel düşük donanım testi hâlâ açık. GitHub’a bu sürüm yüklenmedi.


## 29 Aralık 2026 · 0.11.1 (ağ 12)
- Aynı proje düzenlendi. İki yerel geri dönüş noktası: `v0.10.0-aralik` ve `nr-local-checkpoint-20261229`. Önceden var olan çalışma ağacındaki modeller/haritalar silinmedi. Yeni sürüm özel GitHub deposuna gönderilmedi.
- **Hazır:** yeni ürün kimliği ve sekiz ana bölüm + gizli bölüm ile Windows build; ağ ve kayıt yaşam döngüsü düzeltmeleri; eski ve ek karakterlerin kaynak kayıtları; çalıştırılabilir testler. Paket dışına Unity debug/backup klasörleri çıkarıldı, ZIP CRC ve SHA-256 kontrolü yapıldı.
- **Doğrulandı:** aynı PC'de gerçek host ve istemci, tam UDP kesintisi ardından yeni oturum, aynı oyuncu ve çanta, bölüm geçişi ve sentetik ses trafiği. İlk testin eskimiş paketi “geri döndü” sanacağı görüldü; kabul koşulu sıkılaştırılıp yeni build üzerinde tekrarlandı.
- **Açık:** Unity Cloud proje bağlantısı ve iki internet hattı, fiziksel Radmin/mikrofonlar ve UHD 730. Uzun test durumu ile ham örnekler performans raporunda; koşu tamamlanmadan onay verilmez. Yeni genişleme bölümleri, araştırma ekipmanları, altı zorluk ve gerçek son teslim edilmedi.
- Bkz. [değişiklikler](CHANGELOG.md), [testler](TEST_REPORT.md), [performans](PERFORMANCE_REPORT.md), [sınırlar](KNOWN_ISSUES.md), [lisanslar](ASSET_LICENSES.md), [devam planı](ROADMAP.md).

---
## ARALIK: önceki sürümler (tarihsel kayıt; güncel sürüm beyanı değildir)

## Çok oyunculu yenileme, sürüm 0.10.0 (28 Aralık 2026, ağ sürümü 11)
- [x] Davet kodu bütün uygun adaptörleri taşır (varsayılan rota, VPN, LAN); istemci hepsini aynı anda dener. Oda duyurusu her adaptörden yapılır.
- [x] Red, zaman aşımı, sürüm farkı, dolu oda, yanlış parola, ulaşılamayan adres ayrı ayrı Türkçe/İngilizce gösterilir. Günlük: `baglanti-gunlukleri`.
- [x] 30 sn sessizlik sınırı, kendiliğinden 8 deneme, aynı kimlik/çanta/can/konumla dönüş, "Son odaya dön".
- [x] Eşitleme: yüklenirken gelen mesajlar, oynayan mobilya, sprey, su seviyesi, yer eşyaları, poz sayacı, çift basış.
- [x] Çıkışta beklerken arkadaşın bağlantısı düşünce 45 sn boşuna bekleme düzeltildi (`LevelLogic.RecountExit`).
- [x] Sınama (aynı makinede ayrı süreçler, 60 ms, %2 kayıp): 2, 4, 8 oyuncu; B1–B8; 8/40/75 sn gerçek UDP kesintisi (`Tools/udp_proxy.py`), istemci ve kurucu çökmesi; 192.168.x ve Radmin adresiyle katılma. Tek oyunculu B1–B8 robot turu geçti.
- [x] Unity Relay + adsız giriş kodu yazıldı ve oyuna derlendi. **Gerçek Relay sunucusuyla hiç denenmedi** (proje kimliği yok).
- [ ] Farklı bilgisayar, farklı internet ağı, UPnP, gerçek mikrofon ve yönetici onaylı `Guvenlik-Duvari-Izni.bat` denenmedi.

Unity 6000.7.0f1, URP 17.7, C#. Proje: `.`
Araçlar (Python): `Tools` (`helpers.py`: derleme, önizleme, test)

## Tamamlanan ve doğrulanan
- [x] Proje mimarisi, 5 kalite düzeyi (Patates, Düşük, Orta, Yüksek, Ultra) + Özel, özel shader'lar
- [x] 36 yüzey, 230'dan fazla hazır/özel model (LOD0-3, tek collider), 11 karakter, 82 animasyon klibi
- [x] Ses: 350'den fazla oyun sesi, 16 ses bandı (TR/EN), 20 anons, menü ve son müziği
- [x] Birinci şahıs eller ve 21 eşyanın tutuşu
- [x] Bölüm 1 Sonsuz Ofis, 2 Yer Altı, 3 Boru Tünelleri, 4 Su Labirenti, 5 Kayıp Otel
- [x] Bölüm 6 Sonsuz Market: alışveriş listesi, ekip sepeti, kasa, doğru/sahte anonslar, değişen reyonlar, soğuk depo, kapısız anons kabini
- [x] Bölüm 7 Kayıp Metro: üç trafo, makas kolu, içine binilen hareketli tren, hayalet tren, canlı ray, girilebilen terk edilmiş vagon
- [x] Bölüm 8 Sahte Dünya: tek plandan evler, üç yanlış ev, dengeleyiciler, gerçeklik yarıkları, "ev" kapısı (kötü son)
- [x] Bölüm 9 Eşik Odası (gizli, sekiz çapa ister): sekiz anı odası, bant okuyucu, üç denge konsolu, çekirdek (gizli son)
- [x] Sonsuz mod: her katta üç çapa, çöküş süresi, üç katta bir artan zorluk
- [x] Harita doğrulama: hücre düzeyi çözüm + gerçek gövdeyle yürünebilirlik. 8 bölüm x 4 ayar x 40 tohum = 1280 haritada 0 başarısız

## Doğrulama ve teslim (28 Aralık 2026)
- [x] Windows x64 yayın sürümü (LZ4HC, Direct3D11, 716 MB): `ARALIK-Windows`
- [x] Robot oynanışı (gerçek sürüm, ölümsüz robot): tohum 100 / zor ile B1–B9 geçti. Tohum 412 / kâbus ile B6–B8 geçti; kapı kanadı yol bulmaya eklendikten sonra B7–B8'de kurtarma 3 ve 6'dan 0'a indi.
- [x] Çok oyunculu (aynı makinede ayrı süreçler, yapay gecikme/kayıp): 2 oyuncu Market→Metro (60 ms, %3, iki kez kopma/geri bağlanma), 4 oyuncu Metro (80 ms, %3; dört oyuncu da trene bindi), 8 oyuncu Yer Altı (60 ms, %2; 1 grafikli sunucu + 7 başsız istemci). 8 kişilik testte ortak saatte 133 durum karşılaştırması 0 uyuşmazlık verdi; yaratık konumlarındaki en büyük fark 0,2 m oldu. İki kişilik testte Metro’da trene binerken robot istemci NullReferenceException verdi. Kod düzeltildikten sonra dört kişilik Metro testi başarıyla tamamlandı.
- [x] Düzeltilen ağ hatası: kopma sırasında `UtpLink.Poll` iç içe çağrılıyor ve liste değişim istisnası atıyordu (yeniden girişe karşı korundu).
- [x] Geri dönen oyuncunun çantası yalnız geri dönüşte ve aynı bölümde ise iade ediliyor; kayıtlı oyun bölüm başı çantayı da saklıyor. Ağ sürümü 10.
- [x] UPnP artık isteğe bağlı (Arkadaşlarla oyna > "UPnP ile port aç"), parolalar maskeli. Testler `-loopback` ile yalnız 127.0.0.1'de dinliyor.
- [x] Arayüz turu (`-uitour tr+en`): 118 otomatik ekran kaydı, örneklem üzerinden görsel inceleme. Düzeltmeler: devam satırı, kaydırıcılar, düğme yazı hizası, tuş takımı, menülere ve sonlara sızan altyazı, duraklatmada HUD, çanta açıklaması, bildirimler sağa, modal açıkken altyazı üste, menüde E/Esc ile kağıt kapatma, ayrı saat belgesi başlıkları, bölüm yükleme arka planları, oyun simgesi.
- [x] LOD denetimi (`LodCheck`, beş açıdan silüet): 231 modelden 95'inde bozuk LOD vardı (abajur LOD1'de %85 kayıp). `Assets/Art/DetailLimits.csv` ile bozuk seviyeler devre dışı; denetimden sonra en büyük silüet kaybı %21.
- [x] Performans (RTX 4060 Laptop, 1280x720, 40 sn robot turu): Patates B1 725 / B6 555 / B7 597 ort. FPS (en kötü %1: 280/242/245); Orta 529/411/488 (209/71/216).
- [x] İngilizce bant/anons/çağrılar yalnız kamu malı verisiyle eğitilmiş seslerle yeniden üretildi; Whisper ile içerik doğrulandı.
- [x] Lisanslar: `Assets/Art/LICENSES.md` ve teslimde `LISANSLAR.md` (175 hazır model, 58 özel model, 37 yüzey, 153 BigSoundBank kaydı, sesler, portreler, yazı tipleri, yazılım).
- [x] Belgeler: `BENIOKU.md`, `Performans-Testi.bat`, ekran görüntüleri, kaynak paketi `ARALIK-Kaynak.zip`.

## Açık doğrulamalar ve bilinen sınırlar
- Intel UHD 730 / i5-12400 / 8 GB üzerinde Patates 60 FPS ölçülmedi. `Performans-Testi.bat` bu makinede çalıştırılmalı.
- Farklı bilgisayarlar arasında, internet üzerinden ve gerçek mikrofonla deneme yapılmadı; Steam entegrasyonu yok (doğrudan IP/davet kodu, LAN araması, isteğe bağlı UPnP).
- Robot ölümsüz oynadı: yaratık zorluğu ve korku dengesi insan oyuncuyla sınanmadı. Sesler kulakla değil analiz/Whisper ile denetlendi.
- Sahte Dünya'daki `eski_yatak` modelinin yırtık kumaşı saydamlığını kaybetmiş (beyaz üçgenler); Blender'da yeniden işlenmeli.
- BigSoundBank kayıtları geliştirme sırasında betikle indirildi; site toplu indirmeyi istemiyor (lisans CC0). İmzalı lisans için kayıt sayfaları `LISANSLAR.md` içinde.
- Sketchfab ve Unity Asset Store hesap gerektirdiği için kullanılmadı.
