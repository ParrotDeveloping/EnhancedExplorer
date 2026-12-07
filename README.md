# Enhanced Explorer

GTA V **Enhanced** için OpenIV tarzı dosya gezgini ve düzenleyici. Oyunun `.rpf` arşivlerini açar, içinde gezinir, dosyaları görüntüler, dışa aktarır ve **düzenleme modunda** arşivlere dosya ekleyip değiştirir.

> Sürüm 0.8. Program normalde **salt okunurdur**. Oyun dosyalarına yalnızca "Düzenleme modu" açıkken yazar.

**Arayüz (v0.6):** OpenIV düzenine benzer:
- üstte geri/ileri düğmeleri, tıklanabilir yol çubuğu (boş yerine tıklayınca yol yazılabilir), **Düzenleme modu** düğmesi ve arama kutusu;
- altında Dosya / Düzen / Görünüm / Araçlar / Yardım menüsü ve simgeli araç çubuğu (düzenleme simgeleri yalnızca düzenleme modunda etkin);
- solda klasör ağacı (`mods` mor, `update` mavi, `x64` turkuaz), sağda **türe göre gruplanmış** liste (grup başlığına tıklayınca daralır);
- altta durum çubuğu: öğe sayısı, seçim, mods durumu.

**Koyu tema** varsayılandır; **Görünüm → Tema** menüsünden Açık ya da Windows ayarı seçilebilir (yeniden başlatınca uygulanır). **Araçlar → ASI Yöneticisi** mods yükleyicisini parça parça kurar / kaldırır.

## İndirme

Hazır sürüm: [Releases](https://github.com/ParrotDeveloping/EnhancedExplorer/releases) sayfasından
- `EnhancedExplorer-Setup-vX.Y.Z.exe`: kurulum dosyası (yönetici izni istemez, kullanıcı klasörüne kurar, Başlat menüsü kısayolu ve kaldırıcı ekler), ya da
- `EnhancedExplorer-vX.Y.Z-win-x64.zip`: taşınabilir sürüm; bir klasöre açıp `EnhancedExplorer.exe`'yi çalıştırın.

.NET 10 Desktop Runtime (x64) gerekir. Sürüm dosyalarını üretmek için: `installer/build.ps1` (Inno Setup 6 gerekir).

**Otomatik güncelleme:** program açılışta (günde en fazla bir kez) GitHub'daki son sürümü denetler; **Yardım → Güncellemeleri denetle** ile elle de denetlenebilir. Yeni sürüm varsa sürüm notlarını gösterir; **Güncelle** zip'i indirir, program kapanınca dosyaları program klasörüne kopyalar ve yeniden başlatır. Ayarlar `%APPDATA%\EnhancedExplorer` içinde kalır. Açılış denetimi `settings.json` içindeki `CheckForUpdates` ile kapatılabilir.

## Kaynaktan derleme

```powershell
git clone --recursive https://github.com/ParrotDeveloping/EnhancedExplorer.git
```

`external/CodeWalker` ve `external/RageOpenV` git submodule'üdür (`git submodule update --init --recursive`).

## Çalıştırma

```powershell
dotnet run --project src\EnhancedExplorer -c Release
```

veya derlenmiş hâli: `src\EnhancedExplorer\bin\Release\net10.0-windows\EnhancedExplorer.exe`

Program oyun klasörünü kayıt defterinden (Epic / Steam / Rockstar) otomatik bulur. Bulamazsa **Oyun klasörü…** ile `GTA5_Enhanced.exe` dosyasının bulunduğu klasörü seçin.
`--game <klasör>` ile başlatılırsa o klasör yalnızca o seferlik açılır, ayarlara kaydedilmez.

## Kullanım

| İşlem | Nasıl |
|---|---|
| Arşive / klasöre gir | Soldaki ağaçta aç veya listede çift tıkla |
| Dosyayı görüntüle | Listede çift tıkla (veya `Enter`) |
| Metin / hex olarak görüntüle | Sağ tık → **Metin / hex olarak görüntüle** |
| Üst klasöre çık | `Backspace` veya araç çubuğundaki ↑ |
| Geri / ileri | `Alt+←` / `Alt+→` veya üstteki yuvarlak düğmeler |
| Yenile | `F5` |
| Bu klasörde ara | `Ctrl+F`, sonra adı yaz |
| Dışa aktar | Seç → `Ctrl+E` veya sağ tık → **Dışa aktar…** |
| Yolu kopyala | Sağ tık → **Yolu kopyala** |

- Kaynak dosyaları (`.ytd`, `.ydr`, `.yft` …) OpenIV/CodeWalker'ın "raw" biçiminde (RSC7 başlıklı) çıkarılır, yani diğer araçlarla açılabilir.
- `.meta` / `.xml` gibi şifreli dosyalar çözülmüş, okunabilir hâlde çıkar.

## 3D model görüntüleyici (v0.6)

`.ydr`, `.ydd` ve `.yft` dosyalarına çift tıklayınca açılır. OpenIV'nin model görüntüleyicisine benzer:
- **Solda:** parça listesi, her parçanın yanında onay kutusu. Yaya parçaları `head_000_r`, `hair_001_u` gibi adlarla görünür. "Çoklu görüntüleme" kapatılınca yalnızca seçili parça gösterilir; "Tümünü seç / Hiçbirini seçme" düğmeleri de burada.
- **Ortada:** ızgara ve kırmızı/yeşil eksen çizgileri olan 3D sahne.
  - Sol tık ile döndür, sağ/orta tık ile kaydır, tekerlekle yakınlaştır. Çift tık ya da `R` kamerayı sıfırlar.
  - Araçlarda tekerlekler ve fizik parçaları yerlerine konur.
- **Sağ üstteki ayarlar:** ızgara, geometri, dokular, arka yüzler ve ayrıntı düzeyi (Yüksek/Orta/Düşük/Çok düşük). Sol üstte FPS, çokgen ve köşe sayıları görünür.
- **Sağ alt, dokular:**
  - Dokular modelin içinden ve yanındaki aynı adlı `.ytd` dosyalarından (örn. `adder.ytd`, `a_f_y_beach_01.ytd`) otomatik yüklenir.
  - **[+] Doku ekle** ile aynı klasörden ya da bilgisayardan başka bir `.ytd` eklenebilir.
  - Dokusu bulunamayan parçalar turuncu görünür.
- Ekran kartıyla çizilir (WPF 3D); ek paket gerekmez.

## Legacy → Enhanced dönüştürücü (v0.7)

GTA V Legacy için yapılmış modlar (örneğin Michael'ın modelini değiştiren bir mod) Enhanced'da doğrudan çalışmaz. Enhanced'ın modelleri ve dokuları yeni bir kaynak biçiminde (gen9) okuması bunun sebebi.

**Açmak:** Araçlar → **Legacy → Enhanced dönüştürücü** veya araç çubuğundaki **Dönüştürücü**.

| Dosya | Legacy sürümü | Enhanced sürümü | Ne yapılır |
|---|---|---|---|
| `.ydr` / `.ydd` | 165 | 159 | dönüştürülür (shader'lar ve köşe biçimleri dahil) |
| `.yft` | 162 | 171 | dönüştürülür |
| `.ytd` | 13 | 5 | dönüştürülür (doku biçimleri dahil) |
| `.ypt` | 68 | 71 | dönüştürülür |
| `.rpf` | — | — | kopyalanır, içindeki Legacy dosyalar dönüştürülür (iç içe arşivler dahil) |
| `.oiv` / `.zip` | — | — | açılır, içindekiler dönüştürülür; `assembly.xml` okunur |
| diğerleri (meta, ymap, ytyp, ybn …) | aynı | aynı | olduğu gibi kopyalanır |

- Dönüştürülen her dosya Enhanced biçiminde yeniden okunarak doğrulanır.
- **OpenIV paketleri (.oiv):** "Oyuna kur" düğmesi paketi mods klasörüne kurar.
  - Hedef arşiv bir kez mods klasörüne kopyalanır, eksik klasörler oluşturulur, dosyalar doğru adlarıyla eklenir.
  - Paketteki `xml` düzenlemeleri, silmeler ve yeni arşiv oluşturma adımları otomatik yapılmaz; günlükte listelenir.
- **Ana pencerede:** Legacy dosyaları bir arşive sürüklenirse ya da "Dosyadan değiştir" ile seçilirse program önce dönüştürmeyi önerir. `.oiv` sürüklenirse dönüştürücü açılır.
- Legacy anahtarıyla şifrelenmiş arşivler açılamaz. İçindekileri OpenIV ile çıkarıp klasörü dönüştürün. Mod arşivleri genelde şifresizdir (OPEN).
- Komut satırı:
  - `ee convert <girdi> <çıktı klasörü>` dönüştürür.
  - `ee oivinstall <paket.oiv> <çalışma klasörü>` dönüştürüp kurar.

Dönüşüm motoru CodeWalker'ın gen9 dönüştürücüsüdür (MIT). Bu proje onu dosya, arşiv ve paket akışlarına ve kuruluma bağlar.

## Silme, yeniden adlandırma, sürükle-bırak

- **Sil** (`Del`) ve **Yeniden adlandır** (`F2`) hem arşiv içinde hem diskteki klasörlerde (oyun klasörü, `mods`) çalışır.
  - Diskten silinenler Geri Dönüşüm Kutusu'na gider.
  - Orijinal oyun dosyaları için ayrıca uyarı çıkar.
- Düzenleme modu kapalıyken bir düzenleme düğmesine basılırsa program düzenleme modunu açmayı önerir.
- Windows Gezgini'nden dosyalar listeye sürüklenebilir:
  - arşiv klasörüne bırakılırsa arşive eklenir;
  - disk klasörüne bırakılırsa kopyalanır;
  - listedeki bir klasörün üzerine bırakılırsa o klasöre gider.
- Listeden masaüstüne / Gezgin'e sürüklenen arşiv dosyaları önce çıkarılıp sonra bırakılır.

## Görüntüleyiciler

**Doku görüntüleyici** (`.ytd`, ayrıca `.ydr` / `.ydd` / `.yft` içindeki gömülü dokular)
- Doku listesi ve önizleme var. Saydam pikseller dama deseni üzerinde görünür.
- Mip seviyesi, gerçek boyut (%100) ve saydamlık açılıp kapatılabilir.
- **PNG kaydet** / **DDS kaydet** seçili dokuyu kaydeder. **Tümünü dışa aktar** hepsini kaydeder.

**Metin görüntüleyici**
- Metin dosyalarını olduğu gibi gösterir.
- İkili oyun biçimlerini okunabilir XML'e çevirir: `.ymt`, `.ymap`, `.ytyp`, `.ynd`, `.ynv`, `.ybn`, `.ycd`, `.rel`, `.cut`, RBF/PSO `.meta`, modeller.
- `Ctrl+F` / `F3` ile arama yapılır. **Hex** düğmesi ham baytları gösterir.

## Düzenleme modu (3. aşama)

Araç çubuğunda **✎ Düzenleme modu**'nu açın (bir uyarı çıkar). Sonra:

| İşlem | Nasıl |
|---|---|
| Dosya ekle | **Dosya ekle…**, **Klasör ekle…** ya da dosyaları listeye **sürükle-bırak** (aynı ad varsa değiştirir) |
| Dosyayı değiştir | Sağ tık → **Dosyadan değiştir…** |
| Metin/meta düzenle | Dosyayı aç, metni düzenle, **💾 Arşive kaydet** (`Ctrl+S`) |
| Dokuyu değiştir | `.ytd`'yi aç, dokuyu seç, **🖌 Dokuyu değiştir…** (DDS, PNG, JPG, BMP) |
| Yeni klasör / yeniden adlandır / sil | Araç çubuğu, `F2`, `Delete` |
| Geri al | **Yedekler…** → arşivi seç → **Geri yükle** |

**Yazma yöntemleri (v0.4)**

Program her değişikliği önce arşivin düzenini bozmadan yazmaya çalışır ve sonucu durum çubuğunda söyler:

| Sonuç | Ne oldu | Oyunda |
|---|---|---|
| **arşiv düzeni birebir korundu** | Dosya aynı yerde, aynı boyutta ve aynı şifrelemeyle yazıldı. Başlık, arşiv boyutu ve sondaki veri değişmedi. | ✅ Çalıştığı doğrulandı |
| **boyut girdisi değişti** | Dosya kendi yerine sığdı ama boyutu değişti. İçerik tablosunda yalnızca o dosyanın 16 baytlık girişi değişti, arşiv boyutu aynı. | ❌ Hikaye modu yüklenirken çöktü (3. test). Program ayrıca sorar. |
| **arşiv düzeni değişti** | Dosya ekleme, silme, yeniden adlandırma, klasör oluşturma, ya da yeni içerik eski yerine sığmıyor. Arşiv yeniden düzenlenir. | ❌ Oyun çökmüştü. Program yazmadan önce ayrıca sorar, varsayılan cevap "Hayır". |

- **Doku değiştirme:** Yeni DDS orijinalle **aynı biçim, boyut ve mip sayısındaysa** yalnızca dokunun piksel baytları değiştirilir. `.ytd` (ya da `.ydr/.yft` içindeki gömülü doku) yeniden kurulmaz ve genelde eski yerine sığar. PNG/JPG veya farklı biçimde DDS seçilirse `.ytd` yeniden kurulur. Bu da büyük ihtimalle arşiv düzenini değiştirir.
- **Metin/meta:** Metin otomatik olarak **orijinal bayt uzunluğuna** getirilir. Kısaysa sona boşluk eklenir, uzunsa XML satır başı girintileri kısaltılır. Böylece dosyanın tablo girdisi (ve ona bağlı NG anahtarı) aynı kalır. Birkaç sayıyı değiştirmek her zaman sığar, uzun eklemeler sığmayabilir.

**Neden içerik tablosu hiç değişmemeli? (3 oyun testinin sonucu)**
1. Arşiv yeniden düzenlendi → oyun açılışta ("System Init") çöktü.
2. Dosya yerinde, aynı boyutta yazıldı, tablo birebir aynı kaldı → ✅ çalıştı, değişiklik oyunda etkili oldu.
3. Dosya yerinde ama farklı boyutta yazıldı, tabloda yalnızca 16 bayt değişti → hikaye modu dosyayı yüklerken çöktü.

En olası açıklama: oyun, Epic kurulumuyla gelen `rpf.cache` dosyasındaki (önceden hesaplanmış) arşiv bilgisini kullanıyor, arşivin kendi tablosunu değil. Bu doğruysa, `rpf.cache`'i güncellemek ya da oyunun onu yeniden oluşturmasını sağlamak bütün düzenleme türlerinin önünü açar.

4. Test 3'teki düzenlemenin aynısı yapıldı ve `rpf.cache` kaldırıldı (adı değiştirildi) → oyun açılışta ("System Init") **"ERR_STR_MISSING — Corrupt game data"** hatasını verip kapandı. Yeni bir `rpf.cache` oluşturmadı. Yani oyun bu dosya olmadan açılmıyor ve onu kendisi yeniden üretmiyor. Bu test, hatanın önbelleğin yokluğundan mı yoksa değiştirilmiş arşivden mi geldiğini ayırmıyor. Ayırmak için sıradaki test: arşiv orijinalken `rpf.cache`'i kaldırmak.
5. Bütün arşivler orijinalken yalnızca `rpf.cache` kaldırıldı → aynı **"Corrupt game data"** hatası. Sonuç: oyun `rpf.cache` olmadan hiç açılmıyor, test 4'teki hatanın sebebi de buydu. Test 3'te önbellek yerindeydi ve oyun bu hatayı vermeden, ancak hikaye modu yüklenirken çöktü. Bu da oyunun arşiv bilgisini (boyut/konum) önbellekten okuduğu teorisine uyuyor. Bundan sonraki iş oyun testi değil: `rpf.cache`'in formatını dosya üzerinden çözmek.

**Güvenlik önlemleri**
- **Otomatik yedek:** Bir arşiv ilk kez değiştirilmeden önce orijinali `<oyun klasörü>_EnhancedExplorer_Yedek` klasörüne kopyalanır (örneğin `D:\Epic\GTAVEnhanced_EnhancedExplorer_Yedek`). Yalnızca ilk, orijinal kopya tutulur. "Geri yükle" arşivi bayt bayt oyunun kendi hâline döndürür.
- **Orijinal şifreleme korunur:** Enhanced'in bütün arşivleri NG şifrelidir. Düzenlenen arşivler yine NG ile yazılır, OpenIV'nin kullandığı gibi "OPEN" (şifresiz) arşive çevrilmez. Gerekli şifreleme tabloları ilk düzenlemede bir kez hesaplanır (yaklaşık 1,5 dakika) ve `%LOCALAPPDATA%\EnhancedExplorer\keys` içinde saklanır.
- **Her yazmadan sonra doğrulama:** Arşiv diskten sıfırdan okunur. Okunamazsa yedekten otomatik geri yüklenir.
- **Oyun açıkken yazma yapılmaz.**
- Arşiv içi adlarda Türkçe/özel karakter kabul edilmez (oyun bunları okuyamaz).

**Biçim notları**
- Metin dosyaları UTF-8 olarak kaydedilir.
- XML'e dönüştürülmüş ikili dosyalar (`.ymt`, `.ymap`, `.ytyp`, `.ynd`, PSO/RBF `.meta` …) kaydederken geri ikili biçime çevrilir.
- Model XML'leri (`.ydr`, `.yft` …) yalnızca görüntülenir, metinden kaydedilmez (gömülü dokular kaybolurdu).
- PNG/JPG/BMP ile değiştirilen dokular sıkıştırılmamış (A8R8G8B8) ve mip seviyeleri otomatik üretilmiş olarak yazılır. Bu yüzden DXT'ye göre yaklaşık 4 kat yer kaplar. En iyi sonuç için orijinalle aynı boyutta, 2'nin kuvveti (256, 512, 1024…) görüntü kullanın. Sıkıştırılmış doku isterseniz DDS (BC1/BC3/BC7) verin.

> ⛔ **Oyun içi test sonucu (29.11.2026): ÇÖKTÜ.** `update.rpf` içindeki `handling.meta` düzenlendikten sonra GTA V Enhanced açılışta ("System Init") çöktü. Çökme `GTA5_Enhanced.exe+0x1100AE` noktasında, iki denemede de aynı yerde yazma erişim ihlaliydi. Arşiv bu programda ve CodeWalker'da sorunsuz okunuyor, yani oyun değiştirilmiş arşivi kendisi reddediyor.
> Şüpheliler: arşiv boyutunun değişmesi, arşiv sonundaki imza olabilecek verinin üzerine yazılması, ya da içeriklerin bir hash listesiyle (`rpf.cache`) doğrulanması.
> Yedekten geri yükleme sonrasında oyun dosyası orijinalle bayt bayt aynı. **Bu çözülene kadar düzenleme modunu gerçek oyun klasöründe kullanmayın.**
>
> ✅ **İkinci oyun içi test (29.11.2026): ÇALIŞTI.** Aynı `handling.meta` değişikliği bu sefer "yerinde" yazıldı: dosya aynı konumda kaldı, boyutu aynı (sıfırla doldurularak), NG şifreli. Arşivin başlığı, toplam boyutu ve sonundaki veri orijinalle bayt bayt aynıydı. Oyun açıldı ve değişiklik oyunda etkili oldu (Buffalo S çok hızlandı).
> **Sonuç:** Enhanced, değiştirilmiş *içeriği* kabul ediyor. Çökmeye arşivin *düzeninin* değişmesi yol açıyor: boyut büyümesi, başlığın yeniden yazılması ya da sondaki verinin ezilmesi.
> v0.4'te düzenleyici bu "yerinde yazma" yöntemine göre yeniden yazıldı (yukarıdaki "Yazma yöntemleri" tablosu).

## mods klasörü (v0.5, 4. aşama)

OpenIV.asi'nin yaptığının aynısı: oyun bir dosyayı açarken önce `mods\` klasörüne bakar, orada bir kopyası varsa onu okur. Orijinal oyun dosyaları hiç değişmez. Modu kaldırmak için kopyayı silmek yeter.

> ✅ **Oyun içi test (29.11.2026): ÇALIŞTI.** `mods\update\update.rpf` içinde boyutu değiştirilmiş `handling.meta` (Buffalo hızlanma 2.0, azami hız 300) oyunda yüklendi, araba gerçekten hızlandı. Aynı değişiklik orijinal arşivde yapıldığında oyun çökmüştü. Yani mods klasörüyle düzen sınırı kalkıyor.

**Nasıl çalışıyor:**
- `xinput1_4.dll`: [Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader) x64 v10.0.5 (MIT), `dinput8.dll` adı değiştirilerek kullanılıyor. Oyun bu DLL'i başlangıçta yükler, o da `*.asi` dosyalarını doğru zamanda yükler.
- `RageOpenV.asi`: resmi [RageOpenV](https://github.com/Chiheb-Bacha/RageOpenV) v1.0 (GPL-3.0). Açık kaynak bir OpenIV.asi/OpenRPF.asi alternatifi. Yaptıkları:
  - oyunun dosya açma, boyut ve tarih fonksiyonlarını kancalar, yolu `mods/<yol>` dosyası varsa ona yönlendirir;
  - **rpf.cache kontrolünü atlatır**: oyun arşiv tablosunu önbellekten değil arşivin kendisinden okur. Bu yüzden mods kopyalarında boyut ve düzen değişikliği sorun olmaz;
  - şifresiz (OPEN) arşivlere izin verir.
- Enhanced Explorer:
  - **Mods yükleyicisi…** düğmesi yükleyiciyi kurar veya kaldırır.
  - Yükleyici kuruluyken orijinal bir arşivi düzenlemeye kalkınca program arşivi `mods\` altına kopyalayıp orada düzenlemeyi önerir.
  - mods kopyalarında yedek alınmaz (orijinal zaten yedek) ve düzen kısıtı yoktur.

**Oyunda:** yalnızca hikaye modu. Rockstar başlatıcısında BattlEye kapalı olmalı. Mod yüklüyken Online'a girmeyin.

Yükleyici dosyaları programla birlikte **dağıtılmaz** (RageOpenV geliştiricisi derlenmiş dosyanın yeniden dağıtılmamasını istiyor). Kurulumda `loader\` klasöründe yoksa program, onayınızla, resmi GitHub sürümlerinden indirir: `Chiheb-Bacha/RageOpenV` v1.0 `RageOpenV.zip` ve `ThirteenAG/Ultimate-ASI-Loader` son x64 NoPDB zip'i (`dinput8.dll` → `xinput1_4.dll`). Elle de `loader\` klasörüne konabilir. CLI: `ee loader status|install|remove`, `ee modcopy <arşiv>`.

Deneysel: `src\EnhancedLoader\build.ps1`, kendi yükleyicimizi ve MinGW ile derlenmiş RageOpenV'yi `build\loader-own\` klasörüne üretir. Bu ikili oyunda menüden önce çöktü:
- eklentiler DllMain'den yüklenince, eklenti oyunun henüz açılmamış kodunu taradı;
- giriş noktası yamandığında oyunun koruması devreye girdi.

Kullanılmıyor.

## Proje yapısı

```
src/EnhancedExplorer.Core   oyunu bulma, anahtarlar, arşiv gezme, görüntüleyiciler, dışa aktarma, düzenleme + yedek
src/EnhancedExplorer        Windows arayüzü (WinForms)
tools/EnhancedExplorer.Cli  test için komut satırı aracı (ee.exe)
external/CodeWalker         CodeWalker (submodule, MIT lisansı, RPF/gen9 okuma ve yazma için)
external/RageOpenV          RageOpenV kaynak kodu (submodule, GPL-3.0, yalnızca deneysel derleme için)
mods/                       Script Hook V eklentileri (C++, MinGW g++)
```

### Komut satırı aracı

```powershell
dotnet run --project tools\EnhancedExplorer.Cli -- ls "update\update.rpf\common\data"
dotnet run --project tools\EnhancedExplorer.Cli -- view "x64a.rpf\textures\analogueoverlay.ytd"
dotnet run --project tools\EnhancedExplorer.Cli -- scan
dotnet run --project tools\EnhancedExplorer.Cli -- enc
```

Düzenleme komutları (`put`, `rm`, `mkdir`, `ren`, `settext`, `texreplace`, `backups`, `restore`) da vardır. Bunları **yalnızca bir test kopyasında** kullanın: `EE_GAME` ortam değişkeniyle oyun klasörü elle verilebilir.

## Yol haritası

1. ✅ Gezgin + arama + dışa aktarma
2. ✅ Görüntüleyiciler: doku önizleme + PNG/DDS, meta/XML/ikili→XML metin, hex
3. ✅ Düzenleme modu: dosya ekle/değiştir/sil, metin ve doku düzenleme, otomatik yedek + geri yükleme
4. ✅ `mods` klasörü sistemi: Ultimate ASI Loader + RageOpenV.asi, düzenleyicide mods kopyası desteği (oyunda çalıştı)

## Uyarı

Modlar yalnızca **hikaye modu** içindir. GTA Online'da BattlEye vardır. Değiştirilmiş dosyalarla Online'a girmek ban sebebi olabilir. Epic'te "Doğrula" ve oyun güncellemeleri değiştirilmiş arşivlerin üzerine yazabilir.

## Lisanslar

Enhanced Explorer kaynak kodu **MIT** lisanslıdır (`LICENSE`).

Üçüncü taraf:
- CodeWalker © dexyfex ve katkıda bulunanlar, MIT (`external/CodeWalker`, submodule).
- RageOpenV © martonp96, Chiheb-Bacha, GPL-3.0 (`external/RageOpenV`, submodule; MinHook BSD-2). Derlenmiş `RageOpenV.asi` bu depoda ve sürüm zip'inde **yoktur**; program onu resmi GitHub sürümünden indirir.
- Ultimate ASI Loader © ThirteenAG, MIT. Bu da dağıtılmaz, resmi sürümden indirilir.

GTA V ve tüm oyun dosyaları Rockstar Games / Take-Two'ya aittir; bu depoda oyun dosyası yoktur.
