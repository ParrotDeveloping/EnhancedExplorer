# Gta6Tarzi (Script Hook V eklentisi)

Hikaye modunda sokağı GTA VI tarzına yaklaştırır: tanıklı polis sistemi, plaka tanıma, teslim olma, gerçekçi NPC tepkileri ve araba hırsızlığı.

## Polis
- **Tanık sistemi:** Suç tek başına yıldız vermez. Biri görmeli ve polisi aramalı ya da bir polis görmeli.
  - Suçu gören kişi önce kaçar, sonra durup telefonla polisi arar. Haritada kırmızı nokta ve başının üstünde kırmızı işaret çıkar, ekranın üstünde arama çubuğu dolar.
  - Çubuk dolarsa yıldız gelir. Polis suçun işlendiği yere gelir.
  - Arayan kişiye **nişan alırsan** korkar, ellerini kaldırır ve arama durur. 1,5 saniye nişan tutarsan aramayı tamamen bırakır. Ama tehdidi görenler de olabilir.
  - Kimse görmezse yıldız gelmez ("Kimse görmedi" bildirimi çıkar). Gece görüş mesafesi kısalır. Silah sesi ve alarm bakmadan da duyulur.
  - Polisi gözünün önünde öldürmek ya da yaralamak hemen yıldız verir. Arananken her 2 polis öldürmede +1 yıldız gelir.
- **Plaka tanıma:** İhbar edilen araba bir süre (varsayılan 5 dk) aranır. Polisin 30 m yakınından geçersen plakayı tanır ve 1 yıldız verir. İhbar sebepleri: çalıntı araba, suçta kullanılan araba, polisten kaçtığın araba. Aranan arabadayken sağ altta kalan süre görünür.
- **Araç değiştirme:** Yıldızlar griyken (polis seni görmüyorken) araba değiştirirsen 10 saniye sonra 1 yıldız düşer.
- **Teslim olma:** 1-3 yıldızdayken yayaysan **X**'e bas, ellerini kaldırırsın. 25 saniye içinde bir polis 6 m yakınına gelirse gözaltına alınırsın. Aranma silinir ve yıldız başına $500 ceza kesilir. Tekrar **X** iptal eder.

## NPC tepkileri
- Silahla nişan alınan kişi: %60 ellerini kaldırır, %28 kaçar, %12 sana saldırır. Bakmayı bırakınca polisi arar.
- Silahını çekip yakından geçince seni gören insanlar uzaklaşır.
- Silah sesinde bazıları yere çöküp siner, bazıları kaçar ve bağırır.
- Bazı insanlar seni **telefonla kayda alır**. Kaydedildikçe **tanınırlığın** artar, videon yayılır ve ihbarlar %40'a kadar hızlanır. Tanınırlık zamanla düşer.
- Çarptığın, vurduğun ya da arabasını gasp ettiğin kişi sana küfreder, kaçar ve polisi arar.

## Araba hırsızlığı
- Park halindeki arabaların %55'i kilitli, bunların %60'ında alarm var. Kilitli arabalar **düz kontakla** çalıştırılır (oyunun kendi animasyonu).
- **Cam kırma:** Kilitli arabaya binmeye çalışırsan cam kırılır. Alarm varsa öter, uzaktan duyulur.
- **Maymuncuk:** Kilitli arabanın yanında **L**'ye bas. 6 saniye kilit açma animasyonu oynar, alarm çalmaz. Kımıldarsan iptal olur. Yalnızca çok yakındaki ve bakan kişiler fark eder.
- **Sahibi ihbar eder:** Çaldığın park halindeki arabanın sahibi 1,5-4 dakika sonra (%60 ihtimalle) plakayı ihbar eder.
- Görev araçları, motosikletler, bisikletler, tekneler, uçaklar ve acil durum araçları kilitlenmez. Senin sürdüğün araçlara da dokunulmaz.

## Kurulum
`Gta6Tarzi.asi` oyun klasörüne konur (`GTA5_Enhanced.exe` yanına). Script Hook V ve bir ASI yükleyici gerekir. Bu bilgisayarda ikisi de kurulu, mod `D:\Epic\GTAVEnhanced` klasörüne kopyalandı.
Rockstar başlatıcısında BattlEye kapalı olmalı. Mod yalnızca hikaye modu içindir. Görevlerde varsayılan olarak kapalıdır, görevi bozmasın diye.

## Ayarlar (`Gta6Tarzi.ini`, ilk açılışta oluşur)
| Bölüm | Anahtar | Varsayılan | Anlamı |
|---|---|---|---|
| Genel | GorevdeDeCalis | 0 | 1: görev sırasında da çalışır |
| Genel | EkranYazilari | 1 | Çubuklar, işaretler, ipuçları |
| Polis | TanikSistemi | 1 | 0: oyunun kendi aranma sistemi |
| Polis | AramaSuresi | 7000 | Tanığın polisi araması (ms) |
| Polis | TanikMesafesi | 40 | Tanığın suçu görebileceği mesafe (m) |
| Polis | PlakaTanima / PlakaSuresiDakika | 1 / 5 | |
| Polis | AracDegistirme | 1 | |
| Polis | TeslimOl / TeslimTusu / YildizBasinaCeza | 1 / X / 500 | |
| NPC | Tepkiler / Kayit | 1 / 1 | |
| Araba | Hirsizlik / KilitliOran / AlarmOran | 1 / 55 / 60 | |
| Araba | MaymuncukTusu / MaymuncukSuresi | L / 6000 | |
| Araba | SahibiIhbarEder | 1 | |

Tuşlar harf (`X`), F tuşu (`F9`) ya da sanal tuş kodu (`0x58`) olarak yazılabilir.

## Derleme
```powershell
g++ -std=c++20 -O2 -Wall -shared -s -o build\mods\Gta6Tarzi.asi mods\Gta6Tarzi\main.cpp -static -static-libgcc -static-libstdc++
```
Native hash'leri alloc8or NativeDB'den doğrulandı (29.11.2026).

## Teşhis
`Gta6Tarzi.log` oyun klasöründe oluşur. Her suç (kaç kişi gördü, kaç kişi aradı), yıldız değişimi ve bildirim buraya yazılır.

## Bilinen sınırlar
- Oyunda henüz test edilmedi.
- Teslim olma kendi sistemidir. Polis yaklaşırken hâlâ ateş edebilir, 3 yıldızda bu daha olası.
- Oyunun kendi "polisi arayan yaya" animasyonu da görülebilir. Etkisi yoktur, yıldızı yalnızca bu mod verir.
- Menyoo gibi trainerlarla elle verilen yıldızlar normal çalışır. Ama "aranma çarpanı" ayarı bu modla çakışır.
