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

**Sessiz çalışma:** Modül ASLA Windows uyarı penceresi (MessageBox), dialog veya
popup açmaz; oyunu **durdurmaz**, **kapatmaz**, başlangıcı **engellemez**.
Tespitler sadece geliştirici log'una yazılır — oyuncu hiçbir şey görmez, oyun
normal şekilde başlar. Uyarı göstermek istersen `OnCheatDetected` olayında
kendi kodunla yaparsın (varsayılan olarak hiçbir görsel uyarı yoktur).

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
| 1 | `ScanPluginGuids()` | Yüklü BepInEx plugin GUID'lerini bilinen hile GUID listesiyle karşılaştırır (reflection) |
| 2 | `ScanPluginFiles()` | `BepInEx/plugins` altındaki şüpheli DLL adlarını tarar |
| 3 | `ScanHarmonyPatches()` | Oyun assembly'sine (`Assembly-CSharp`) Harmony ile patch atılmış metodları bulur (reflection) |
| 4 | `ScanSuspiciousGameValues()` | Anormal değerleri kontrol eder: aşırı hız, godmode alanları, finaleMode, sıfırlanmış zorla-tutma flag'leri |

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
