# GameDev Anti-Cheat — Tek Dosya, Build Gerekmez

**Oyun geliştiricileri için** sıfır bağımlılıklı anti-cheat tespit modülü.

## Kurulum (build YOK)

`GameDevAntiCheat.cs` dosyasını **olduğu gibi** kendi Unity projenin
`Assets/` klasörüne at. Unity otomatik derler. Başka hiçbir şey yapma:

- ❌ DLL build etmen gerekmez
- ❌ BepInEx / Harmony referansı eklemen gerekmez (hepsi reflection ile okunur)
- ❌ Sahneye component koyman gerekmez (`RuntimeInitializeOnLoadMethod` otomatik oluşturur)
- ❌ BepInEx kurulu olması gerekmez (yoksa "temiz" kabul eder)

Oyun açılınca 3 saniye sonra tarama yapar ve sonucu `Debug.Log` ile yazar.

**Koruma modu (varsayılan AÇIK):** Hile tespit edilince:
1. **Windows uyarı penceresi** (MessageBox) gösterilir — "Yetkisiz Yazılım Tespit Edildi"
2. **Oyun kapanır** — BepInEx'i/hileyi silmeden oyuna **girilemez**

Uyarı penceresi modal ve üstte (`MB_TOPMOST`) olduğu için görmezden gelinemez.
"Tamam"a basınca oyun kapanır; tekrar açınca yine tespit edilir.

Sadece uyarı gösterip oyunu kapatmak istemezsen:
```csharp
GameDevAntiCheat.BlockAndQuit = false;
```
Bu durumda uyarı çıkar ama oyun açık kalır. `OnCheatDetected` olayı her iki
durumda da tetiklenir (kendi tepkini eklemek için).

## Amaç

Oyununu BepInEx tabanlı hile paketleriyle (ör. **ULTIMATE BALDI CHEAT!**)
oynayanları tespit edip **geliştiriciye bildirmek**. Böylece oyun yapanlar
mağdur olmaz — kendi oyunlarına bu dosyayı koyarak hile kullanımını görürler.

> **Önemli:** Bu bir *tespit ve uyarı* aracıdır, "kesin koruma" değildir.
> İstemci tarafı anti-cheat her zaman atlatılabilir. Ciddi rekabetçi oyunlarda
> **sunucu tarafı doğrulama (authoritative server)** tek gerçek çözümdür.

## Tespit yöntemleri

| # | Yöntem | Ne arar |
|---|---|---|
| 0 | `ScanBepInExInstallation()` | **BepInEx'i görür görmez engeller** — `BepInEx/` klasörü, `core/BepInEx.dll`, `doorstop_config.ini`, `winhttp.dll` veya bellekteki Chainloader yeterli; diğer taramaya girmeden uyarı + kapat |
| 1 | `ScanPluginGuids()` | Yüklü BepInEx plugin GUID'lerini bilinen hile GUID listesiyle karşılaştırır (reflection) |
| 2 | `ScanPluginFiles()` | `BepInEx/plugins` altındaki şüpheli DLL adlarını tarar |
| 3 | `ScanHarmonyPatches()` | Oyun assembly'sine (`Assembly-CSharp`) Harmony ile patch atılmış metodları bulur (reflection) |
| 4 | `ScanSuspiciousGameValues()` | Anormal değerleri kontrol eder: aşırı hız, godmode alanları, finaleMode, sıfırlanmış zorla-tutma flag'leri |
| 5 | `ScanAssemblyCode()` | **Assembly-CSharp.dll içine doğrudan yazılmış hile kodlarını** bulur: şüpheli tip/metot/alan adları (Cheat, Godmode, NoClip...), DLL içindeki şüpheli string'ler ve gömülü hile ID'leri |
| 6 | `TrustedAssemblyHashes` | Geliştirici temiz DLL'in SHA256 hash'ini girerse, DLL değiştirildiğinde oyunu kapatır |

### Assembly-CSharp'a direkt yazılan hileler (Pat0s vakası)

Bazı kişiler BepInEx plugin'i yerine oyunun kendi `Assembly-CSharp.dll`'ini
değiştirip hile metotları ekler. Modül bunları 3 yolla yakalar:
1. Reflection ile şüpheli isimli tipleri/metotları/alanları tarar
2. DLL'in ham byte'larında (ASCII + UTF-16) şüpheli kelimeleri arar
3. İstersen temiz DLL'in hash'ini `TrustedAssemblyHashes` dizisine koyarsın —
   en küçük değişiklik bile yakalanır

Hash alma: `powershell "Get-FileHash Assembly-CSharp.dll -Algorithm SHA256"`

## Cheat ID Watchers (ID bakıcı)

`CheatIdWatcher.cs` — hile ID'lerini (`com.cheat.baldi` gibi) TAKİP EDER:
- Yüklü hile plugin ID'lerini (`com.cheat.baldi`, `com.mod.baldi.infinitebsoda`, ...) tarar
- Yeni ID'leri `<oyun>/BepInEx/cheat_id_watchlist.txt` dosyasına kaydeder
- Aynı ID tekrar görülürse `OnRepeatOffender` olayını tetikler (kaç kez görüldüğüyle)
- Sıfır bağımlılık — `GameDevAntiCheat.cs` ile birlikte `Assets/`'e at, build yok

```csharp
CheatIdWatcher.OnRepeatOffender += (id, count) =>
    Debug.LogWarning("[GÜVENLİK] " + id + " " + count + ". kez yakalandı!");
```

## Kendi tepkini ekle

```csharp
void Awake()
{
    GameDev.AntiCheat.GameDevAntiCheat.OnCheatDetected += finding =>
    {
        Debug.LogWarning("[GÜVENLİK] " + finding);
        // skoru geçersiz say / sunucuya bildir / kullanıcıyı uyar ...
    };
}
```

Sonuçlara `GameDevAntiCheat.Findings` listesinden de erişebilirsin.

## Kendi oyununa uyarlama

- `KnownCheatGuids` ve `SuspiciousFileNames` dizilerini kendi tehd listenle genişlet.
- `ScanSuspiciousGameValues()` içindeki alan adlarını (`walkSpeed`, `notebooks`,
  `godMode` vb.) kendi oyun sınıflarının alanlarına göre değiştir.

Bu dosya **eğitim ve referans** amaçlıdır; kendi oyununda kullanmakta özgürsün.
