# Dördüncü Karakter (Script Hook V eklentisi)

Karakter tekerleğinin (Alt basılı) dördüncü slotu olan **GTA Online** seçeneğini hikaye modunda bir dördüncü karaktere çevirir. Varsayılan karakter Amanda.

- **Geçiş:** Alt'a basılı tut, fareyi aşağı (dördüncü slot) çek, bırak → oyunun kendi gökyüzü kamerasıyla Amanda'ya geçilir. Amanda kayıtlı yerinde belirir; ilk sefer De Santa evinde.
- **Geri dönüş:** Amanda'yken tekerlekten bir karakter seç. O karakter dünyada duruyorsa ona geçilir; yoksa güvenli evinde yenisi çıkar.
- **Bırakılan karakter dünyada kalır:** Geçişten sonra eski karakter (Michael/Franklin/Trevor ya da Amanda) olduğu yerde görünür, çarpışmalı bir yaya olarak kalır ve dolaşır (araçtaysa sürücüyse etrafta sürer). Ona geri geçince yenisi yaratılmaz, aynı kişiye geçilir.
- **Temizlik:** Bırakılan karakter `BirakmaMesafesi` (300 m) kadar uzakta 15 sn kalırsa oyuna bırakılır, oyun onu kendisi kaldırır. Amanda bırakılmadan önce yeri kaydedilir, bir dahaki sefere orada çıkar. Bırakılan Amanda ölürse kayıt silinir, evde yeniden çıkar. Oyun kendi tekerleğiyle bırakılan bir hikaye karakterine geçerse ikinci kopya silinir.
- **Renk:** Amanda'nın rengi pembe. Kendi tekerlekte her karakter kendi rengiyle gösterilir (Michael mavi, Franklin yeşil, Trevor turuncu, Amanda pembe). Amanda'yken haritadaki oyuncu oku da pembe olur.
- **Ev:** Amanda'yken haritada pembe bir ev simgesi çıkar (`EvX/EvY/EvZ`, varsayılan De Santa evi).
- **Gardırop:** Evdeki pembe işarete gir ve **E**'ye bas. Yukarı/Aşağı ile parçayı seç, Sol/Sağ ile değiştir, Boşluk ile rengini değiştir, Enter ya da Backspace ile kaydet. Kıyafet ini'ye kaydedilir; Amanda her yeniden çıktığında aynı kıyafetle gelir.
- **Kayıt:** Amanda'nın yeri ve canı `DorduncuKarakter.ini` dosyasına kaydedilir. Oyun kapansa da kalır.
- **Engeller:** Görev, ara sahne ya da aranma sırasında geçiş yapılmaz; oyunun kendi kuralı da böyle.
- **GTA Online:** Tekerlekten Online'a girilemez. Mod yüklüyken zaten girilmemeli.

## Kurulum
`DorduncuKarakter.asi` oyun klasörüne konur. Gerekenler:
- Script Hook V (`ScriptHookV.dll`),
- bir ASI yükleyici: mods sisteminin `xinput1_4.dll`'i bu iş için yeterli.

## Ayarlar (`DorduncuKarakter.ini`, ilk açılışta oluşur)
| Bölüm | Anahtar | Anlamı |
|---|---|---|
| Karakter | Ad / Model | Görünen ad ve model (örn. `ig_amandatownley`, `ig_jimmydisanto`, `ig_tracydisanto`, `ig_lamardavis`) |
| Karakter | EvX/EvY/EvZ/EvYon | İlk ortaya çıkış yeri |
| Karakter | DolapX/DolapY/DolapZ | Gardırop işaretinin yeri (varsayılan Michael'ın yatak odası dolabı) |
| Karakter | HaritaRengi | Ev ve oyuncu simgesinin rengi (blip rengi, 8 = pembe) |
| Kiyafet | … | Kayıtlı kıyafet (program yazar) |
| Ayarlar | GecisTuru | 0 otomatik, 1 uzun (gökyüzü), 2 orta, 3 kısa |
| Ayarlar | BirakilanDavranis | Bırakılan karakter: 0 olduğu yerde durur, 1 dolaşır (varsayılan) |
| Ayarlar | BirakmaMesafesi | Bırakılan karakter bu kadar metre uzakta kalınca oyuna bırakılır (varsayılan 300, en az 50) |
| Durum | … | Kayıtlı yer ve can (program yazar) |

## Derleme
```powershell
g++ -std=c++20 -O2 -shared -s -o build\mods\DorduncuKarakter.asi mods\DorduncuKarakter\main.cpp -static -static-libgcc -static-libstdc++
```
Script Hook V fonksiyonları çalışma anında dışa aktarılan adlarıyla bulunur, SDK gerekmez. Native hash'leri alloc8or NativeDB ile doğrulandı.

## Bilinen sınırlar
- Tekerlekteki dördüncü slotun resmi hâlâ Online karakterininki. Slot Amanda'ya geçiyor ama resmi değişmiyor.
- Eklenti tekerleği engellemez. Alt basılıyken farenin / sağ çubuğun yönünü izler; tekerlek aşağı yöndeyken bırakılınca Amanda'ya geçer. Her bırakış `DorduncuKarakter.log` dosyasına yazılır (yön ve karar), sorun olursa bu dosyaya bakılır.
