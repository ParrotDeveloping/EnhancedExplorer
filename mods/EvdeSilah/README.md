# Evde Silah (Script Hook V eklentisi)

Hikaye modunda görev dışındayken silahları her yerde kullanabilirsin, güvenli evlerin içinde de. Yakındaki herkes (Michael, Trevor, Franklin, Amanda, aile...) nişan alınabilir ve hasar alabilir.

- **Silahlar:** Silah tekerleği, nişan alma, ateş etme ve yumruk her kare yeniden açılır. Oyunun ev içindeki engeli bu yüzden kalkar.
- **Dostlara vurma:** Dost kişiler (aile, Amanda...) oyuncuya karşı nötr bir gruba alınır, böylece oyuncu onlara vurabilir. Mesafe içindeki herkes ölümsüz değildir, hasar alır ve nişan alınabilir.
- **Görevler:** Görev ve ara sahne sırasında eklenti hiçbir şey yapmaz, görevler bozulmaz. İstersen ini dosyasından açabilirsin.

## Kurulum
`EvdeSilah.asi` oyun klasörüne konur. Script Hook V ve bir ASI yükleyici gerekir.

## Ayarlar (`EvdeSilah.ini`, ilk açılışta oluşur)
| Anahtar | Anlamı |
|---|---|
| Silahlar | 1: her yerde silah ve dövüş serbest |
| DostlaraVurma | 1: dost karakterler hedef alınabilir ve hasar alır |
| GorevdeDeCalis | 1: görev sırasında da çalışır (görevi bozabilir), varsayılan 0 |
| Mesafe | Kaç metre içindeki kişiler hasar alabilir hâle gelir (varsayılan 60) |
| KapatilacakBetikler | Silahı engelleyen oyun betiklerinin adları, virgülle ayrılır. Görev dışındayken kapatılır. Boş bırakılırsa hiçbir betik kapatılmaz. |

## Derleme
```powershell
g++ -std=c++20 -O2 -shared -s -o build\mods\EvdeSilah.asi mods\EvdeSilah\main.cpp -static -static-libgcc -static-libstdc++
```

## Engeli kendi bulma
Görev dışındayken nişan, silah tekerleği ve yumruk 1,5 saniyeden uzun kapalı kalırsa eklenti aday oyun betiklerini sırayla durdurur: önce `family_scene_m` ve diğer aile sahneleri, sonra `savegame_bed`, `wardrobe_sp` ve diğerleri. Engeli kaldıran betik `KapatilacakBetikler` ayarına yazılır; bir dahaki sefere doğrudan o durdurulur. Oyunu yöneten betiklere (`player_controller`, `building_controller`, `main_persistent`) dokunulmaz. Aile sahnesi durunca evdeki aile üyeleri bir süre sonra dağılabilir. Karakter tekerleği, karakter geçişi ya da DorduncuKarakter'in tekerleği / gardırobu açıkken arama yapılmaz. Kapatmak için `OtomatikBul=0` yap.

## Teşhis
`EvdeSilah.log` dosyasına iç mekâna her girişte ve çıkışta o an çalışan oyun betikleri yazılır. Ateş, nişan, silah tekerleği ve yumruk tuşlarının açık mı kapalı mı olduğu da yazılır. Silah hâlâ engelleniyorsa engelleyen betik buradan bulunur ve `KapatilacakBetikler` ayarına eklenir.

## Bilinen sınırlar
- Oyunun bir betiği engeli bizden sonra koyarsa silah yine çekilmeyebilir. Bu durumda `EvdeSilah.log` dosyasına bakılır.
- Vurduğun karakter sana düşman olabilir ya da kaçabilir. Hikaye karakteri ölürse oyun kendi kuralına göre davranır.
