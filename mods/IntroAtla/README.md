# IntroAtla (v2)

GTA V Enhanced (1.0.1158.16) açılışında **Rockstar logo videosunu** ve **yasal uyarı ekranını** atlar. Landing page'i oyunun kendi ayarıyla kapatırsın, oyun doğrudan Hikaye Modu'na girer.

## Nasıl çalışıyor

- Oyunun açılış ekranı kodunda kullanılmayan bir "intro atla" bayrağı var (`.data` içinde 1 byte). Bu bayrak açıkken oyun:
  - logo videosunu oynatmaz,
  - yasal uyarı ekranını hemen bitmiş sayar.
- `IntroAtla.asi` bu bayrağı byte pattern ile bulur. İki ayrı kod yeri aynı adresi göstermek zorunda, sabit adres yok. Bayrağı 1 yapar ve ilk 60 saniye açık tutar.
- **Sadece veri yazar.** Oyunun kod byte'larına ve diskteki hiçbir dosyaya dokunmaz.
- Pattern bulunamazsa (oyun güncellenirse) hiçbir şey değiştirmez, sadece log'a yazar.
- **Landing page:** Oyunda **Ayarlar → Başlangıç / Landing Page → Başlangıç Akışı (Startup Flow) = Hikaye Modu** yap ve landing page'i kapat.

v1 logo videosunun dosya yolunu bellekte siliyordu. Bu film nesnesini bozuyor, oyun açılışta düşüyordu. v2 bu yöntemi kullanmıyor.

## Dosyalar

| Dosya | Yer |
|---|---|
| `IntroAtla.asi` | `D:\Epic\GTAVEnhanced\` (Ultimate ASI Loader yükler) |
| `IntroAtla.ini` | aynı klasör, isteğe bağlı |
| `IntroAtla.log` | aynı klasöre yazılır |

`IntroAtla.ini`:

```ini
[IntroAtla]
SkipIntro=1        ; 0 = kapat
;HoldMs=60000      ; bayrağı kaç ms açık tutsun
;FindTimeoutMs=120000
```

Log'da şu satır görünmeli: `Skip flag at exe+0x3DE2345 found ... set to 1.`

## Derleme

```powershell
g++ -std=c++20 -O2 -shared -s -o build\mods\IntroAtla.asi mods\IntroAtla\main.cpp -static -static-libgcc -static-libstdc++
```

## Kaldırma

`D:\Epic\GTAVEnhanced\IntroAtla.asi` dosyasını sil (ya da adını `IntroAtla.asi.kapali` yap). Eski v1 yedekleri: `IntroAtla_v1.*.bak`.
