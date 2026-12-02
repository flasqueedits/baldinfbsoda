using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using UnityEngine;

namespace GameDev.AntiCheat
{
	/// <summary>
	/// OYUN GELİŞTİRİCİLERİ İÇİN anti-cheat referans modülü — SIFIR BAĞIMLILIK.
	///
	/// KULLANIM (build gerekmez):
	///   Bu TEK .cs dosyasını kendi Unity projenin Assets/ klasörüne at.
	///   Unity otomatik derler; RuntimeInitializeOnLoadMethod sayesinde oyun
	///   açılır açılmodül kendini oluşturur ve taramayı başlatır. Hiçbir şey
	///   eklemen, sahneye component koyman veya DLL build etmen gerekmez.
	///
	/// AMAÇ: Oyununu BepInEx tabanlı hile paketleriyle (ör. ULTIMATE BALDI CHEAT!)
	/// oynayanları tespit edip GELİŞTİRİCİYE bildirmek. Böylece oyun yapanlar
	/// mağdur olmaz — kendi oyunlarına bu dosyayı koyarak hile kullanımını görürler.
	///
	/// TESPİT YÖNTEMLERİ:
	///   1. Yüklü BepInEx plugin GUID'leri (reflection ile, BepInEx referansı YOK)
	///   2. BepInEx/plugins klasöründeki şüpheli DLL dosya adları
	///   3. Harmony ile patch edilmiş oyun metodları (reflection ile)
	///   4. Oyun alanlarında anormal değerler (hız, stamina, godmode, finale...)
	///
	/// KORUMA MODU (varsayılan AÇIK): Hile tespit edilirse
	///   1. Windows uyarı penceresi (MessageBox) gösterilir,
	///   2. Oyun KAPATILIR — BepInEx'i/hileyi silmeden oyuna GİRİLEMEZ.
	/// Oyuncu "Tamam"a bassa bile oyun kapanır; tekrar açmak için hileyi
	/// kaldırması gerekir (bir sonraki taramada yine yakalanır).
	///
	/// GELİŞTİRİCİ AYARI: BlockAndQuit = false yaparsan sadece uyarı gösterir,
	/// oyunu kapatmaz (OnCheatDetected olayı yine tetiklenir).
	///
	/// NOT: İstemci tarafı anti-cheat her zaman atlatılabilir. Ciddi rekabetçi
	/// oyunlarda sunucu tarafı doğrulama (authoritative server) tek gerçek çözümdür.
	/// </summary>
	public sealed class GameDevAntiCheat : MonoBehaviour
	{
		/// <summary>
		/// true (varsayılan): hile tespit edilirse Windows uyarısı göster + oyunu kapat.
		/// false: sadece uyarı göster, oyunu kapatma.
		/// </summary>
		public static bool BlockAndQuit = true;

		/// <summary>Tespit edilen şüpheli durumlar (dışarıdan okunabilir).</summary>
		public static readonly List<string> Findings = new List<string>();

		// Windows MessageBox (user32.dll) — System.Windows.Forms'a gerek yok.
		[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
		private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
		private const uint MB_OK = 0x00000000;
		private const uint MB_ICONSTOP = 0x00000010;
		private const uint MB_TOPMOST = 0x00040000;

		/// <summary>Bir hile şüphesi bulunduğunda tetiklenir — kendi tepkini ver.</summary>
		/// <example>
		/// GameDevAntiCheat.OnCheatDetected += f => {
		///     Debug.Log("[GÜVENLİK] " + f);
		///     // skoru geçersiz say / sunucuya bildir / kullanıcıyı uyar ...
		/// };
		/// </example>
		public static event Action<string> OnCheatDetected;

		/// <summary>
		/// BİLEN HİLE ID'LERİ (cheat GUID / plugin ID).
		/// Yeni bir hile ID'si öğrendiğinde buraya ekle — bir sonraki açılışta yakalanır.
		/// </summary>
		private static readonly string[] KnownCheatGuids =
		{
			"com.cheat.baldi",                       // genel Baldi hile ID'si
			"com.cheat.baldi.infinitebsoda",
			"com.cheat.baldi.godmode",
			"com.mod.baldi.infinitebsoda",           // ULTIMATE BALDI CHEAT!
			"com.mod.baldi.bsoda",                   // eski sürüm
			"com.baldi.cheat", "com.baldicheat",
			// "com.xyz.somehack",
		};

		/// <summary>
		/// EN KATI MOD (varsayılan AÇIK): BepInEx kurulu GÖRÜLÜR GÖRMEZ oyunu engelle.
		/// Plugin GUID'si veya hile dosyası aramaya gerek yok — BepInEx'in kendisi yasaklı.
		/// Kendi oyununda BepInEx kullanıyorsan false yap.
		/// </summary>
		public static bool BlockAnyBepInEx = true;

		/// <summary>
		/// ORİJİNAL Assembly-CSharp.dll SHA256 hash'leri (BOŞSA hash kontrolü atlanır).
		/// Geliştirici: oyunun TEMİZ dll'inin hash'ini buraya koy. Birisi dll'i
		/// değiştirip hile eklerse hash uyuşmaz -> oyun açılmaz.
		/// Hash alma: powershell "Get-FileHash Assembly-CSharp.dll -Algorithm SHA256"
		/// </summary>
		public static readonly string[] TrustedAssemblyHashes = new string[0];
		// Örnek: "A1B2C3D4E5F6...64 haneli SHA256...",

		/// <summary>Şüpheli DLL dosya adı parçaları.</summary>
		private static readonly string[] SuspiciousFileNames =
		{
			"InfiniteBsoda", "UltimateBaldiCheat", "cheat", "hack", "trainer"
		};

		/// <summary>Otomatik oluşturma — sahneye component koymana gerek yok.</summary>
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void Bootstrap()
		{
			if (FindObjectOfType<GameDevAntiCheat>() != null) return;
			var go = new GameObject("[GameDevAntiCheat]");
			go.AddComponent<GameDevAntiCheat>();
			DontDestroyOnLoad(go);
		}

		private void Start()
		{
			Debug.Log("[GameDevAntiCheat] Anti-cheat taraması başlatıldı.");
			StartCoroutine(ScanNextFrame());
		}

		private IEnumerator ScanNextFrame()
		{
			yield return null;
			yield return new WaitForSeconds(3f); // oyun tam oturuncaya kadar bekle

			ScanBepInExInstallation();  // BepInEx'i GÖRÜR GÖRMEZ engelle (en katı mod)
			if (Findings.Count > 0)
			{
				// BepInEx görüldü — diğer taramalara gerek yok, direkt engelle.
				foreach (string f in Findings)
				{
					Debug.Log("[ANTI-CHEAT] " + f);
					try { OnCheatDetected?.Invoke(f); } catch { }
				}
				ShowWarningAndBlock();
				yield break;
			}

			ScanPluginGuids();
			ScanPluginFiles();
			ScanHarmonyPatches();
			ScanSuspiciousGameValues();
			ScanAssemblyCode();   // Assembly-CSharp.dll içine gömülen hile kodları

			if (Findings.Count == 0)
			{
				Debug.Log("[GameDevAntiCheat] Temiz — şüphe bulunamadı.");
			}
			else
			{
				foreach (string f in Findings)
				{
					Debug.Log("[ANTI-CHEAT] " + f);
					try { OnCheatDetected?.Invoke(f); } catch { }
				}
				Debug.Log("[GameDevAntiCheat] " + Findings.Count + " şüphe bulundu.");

				// Windows uyarı penceresi + oyuna girişi engelle
				ShowWarningAndBlock();
			}
		}

		/// <summary>
		/// Hile tespit edilince Windows uyarı penceresi gösterir ve oyunu kapatır.
		/// MessageBox modal olduğu için "Tamam"a basılana kadar oyun donar; basınca Quit.
		/// </summary>
		private void ShowWarningAndBlock()
		{
			string message =
				"UYGULAMA DURDURULDU\n\n" +
				"Bu oyunda yetkisiz değişiklik / hile yazılımı tespit edildi:\n\n" +
				"• BepInEx veya bir hile plugin'i yüklü\n" +
				"• Oyun dosyalarında izinsiz değişiklik\n\n" +
				"Oyuna devam etmek için BepInEx klasörünü ve hile dosyalarını\n" +
				"kaldırıp oyunu yeniden başlatın.\n\n" +
				"Tespit edilenler:\n" +
				string.Join("\n", Findings.Take(6).Select(x => "  - " + x)) +
				(Findings.Count > 6 ? "\n  ... ve " + (Findings.Count - 6) + " bulgu daha" : "");

			try
			{
				// MB_OK | MB_ICONSTOP | MB_TOPMOST -> kullanıcı görmezden gelemez
				MessageBoxW(IntPtr.Zero, message, "GÜVENLİK UYARISI — Yetkisiz Yazılım Tespit Edildi",
					MB_OK | MB_ICONSTOP | MB_TOPMOST);
			}
			catch (Exception e) { Debug.Log("[GameDevAntiCheat] MessageBox: " + e.Message); }

			if (BlockAndQuit)
			{
				Debug.Log("[GameDevAntiCheat] Oyun kapatılıyor — hile kaldırılana kadar giriş engelli.");
				Application.Quit();
#if UNITY_EDITOR
				UnityEditor.EditorApplication.isPlaying = false;
#endif
			}
		}

		/// <summary>
		/// 0) BepInEx KURULUMUNUN KENDİSİNİ tespit et — görür görmez engelle.
		/// Aranan izler: BepInEx/ klasörü, core/BepInEx.dll, doorstop_config.ini,
		/// winhttp.dll proxy'si, Chainloader tipi (bellekte).
		/// </summary>
		private void ScanBepInExInstallation()
		{
			if (!BlockAnyBepInEx) return;
			try
			{
				string root = Directory.GetParent(Application.dataPath)?.FullName;
				if (string.IsNullOrEmpty(root)) return;

				if (Directory.Exists(Path.Combine(root, "BepInEx")))
					Add("BEPINEX TESPİT EDİLDİ: BepInEx/ klasörü mevcut");

				if (File.Exists(Path.Combine(root, "BepInEx", "core", "BepInEx.dll")))
					Add("BEPINEX TESPİT EDİLDİ: core/BepInEx.dll");

				if (File.Exists(Path.Combine(root, "doorstop_config.ini")))
					Add("BEPINEX TESPİT EDİLDİ: doorstop_config.ini");

				if (File.Exists(Path.Combine(root, "winhttp.dll")))
					Add("BEPINEX/DOORSTOP TESPİT EDİLDİ: winhttp.dll");

				// Bellekte Chainloader tipi varsa BepInEx çalışıyor demek
				if (FindTypeInLoadedAssemblies("BepInEx.Bootstrap.Chainloader") != null)
					Add("BEPINEX ÇALIŞIYOR: Chainloader bellekte yüklü");
			}
			catch (Exception e) { Debug.Log("[GameDevAntiCheat] BepInEx scan: " + e.Message); }
		}

		/// <summary>
		/// 1) BepInEx yüklü plugin GUID'lerini reflection ile oku.
		/// BepInEx DLL'ine compile-time bağımlılık YOK — oyun BepInEx'siz de derlenir.
		/// </summary>
		private void ScanPluginGuids()
		{
			try
			{
				Type chainloader = Type.GetType("BepInEx.Bootstrap.Chainloader, BepInEx")
				                   ?? FindTypeInLoadedAssemblies("BepInEx.Bootstrap.Chainloader");
				if (chainloader == null) return; // BepInEx yok -> zaten hile olamaz

				PropertyInfo prop = chainloader.GetProperty("PluginInfos",
					BindingFlags.Public | BindingFlags.Static);
				object infos = prop?.GetValue(null, null);
				if (infos == null) return;

				// IDictionary<string, PluginInfo> -> anahtarlar (GUID'ler)
				var dict = infos as System.Collections.IDictionary;
				if (dict == null) return;
				foreach (object key in dict.Keys)
				{
					string guid = key?.ToString() ?? "";
					foreach (string cheat in KnownCheatGuids)
						if (guid.IndexOf(cheat, StringComparison.OrdinalIgnoreCase) >= 0)
							Add("BİLİNEN HİLE PLUGINİ YÜKLÜ: " + guid);
				}
			}
			catch (Exception e) { Debug.Log("[GameDevAntiCheat] GUID scan: " + e.Message); }
		}

		/// <summary>2) BepInEx/plugins klasöründeki şüpheli DLL adlarını tara.</summary>
		private void ScanPluginFiles()
		{
			try
			{
				// Oyun exe'sinin olduğu klasör = Application.dataPath'in parent'ı
				string gameRoot = Directory.GetParent(Application.dataPath)?.FullName;
				if (string.IsNullOrEmpty(gameRoot)) return;
				string pluginsDir = Path.Combine(gameRoot, "BepInEx", "plugins");
				if (!Directory.Exists(pluginsDir)) return;

				foreach (string file in Directory.GetFiles(pluginsDir, "*.dll", SearchOption.AllDirectories))
				{
					string name = Path.GetFileNameWithoutExtension(file);
					foreach (string suspicious in SuspiciousFileNames)
					{
						if (name.IndexOf(suspicious, StringComparison.OrdinalIgnoreCase) >= 0)
						{
							Add("ŞÜPHELİ PLUGIN DOSYASI: " + name + ".dll");
							break;
						}
					}
				}
			}
			catch (Exception e) { Debug.Log("[GameDevAntiCheat] File scan: " + e.Message); }
		}

		/// <summary>3) Harmony ile patch edilmiş oyun metodlarını reflection ile bul.</summary>
		private void ScanHarmonyPatches()
		{
			try
			{
				Type harmonyType = Type.GetType("HarmonyLib.Harmony, 0Harmony")
				                   ?? FindTypeInLoadedAssemblies("HarmonyLib.Harmony");
				if (harmonyType == null) return; // Harmony yok

				MethodInfo getAll = harmonyType.GetMethod("GetAllPatchedMethods",
					BindingFlags.Public | BindingFlags.Static);
				object result = getAll?.Invoke(null, null);
				var methods = result as IEnumerable<MethodBase>;
				if (methods == null) return;

				int suspicious = 0;
				foreach (var m in methods)
				{
					string asm = m.DeclaringType?.Assembly?.GetName()?.Name ?? "";
					if (asm.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase))
					{
						suspicious++;
						if (suspicious <= 8)
							Add("OYUN METODU PATCH EDİLMİŞ: " + m.DeclaringType.Name + "." + m.Name + "()");
					}
				}
				if (suspicious > 8)
					Add("... ve " + (suspicious - 8) + " patch edilmiş oyun metodu daha.");
			}
			catch (Exception e) { Debug.Log("[GameDevAntiCheat] Harmony scan: " + e.Message); }
		}

		/// <summary>4) Oyun alanlarında anormal değerleri kontrol et (sürüm bağımsız reflection).</summary>
		private void ScanSuspiciousGameValues()
		{
			try
			{
				Type playerType = FindType("PlayerScript", "PlayerMovement", "PlayerFunctions");
				Type gcType = FindType("GameControllerScript", "GameController", "GameManagerScript");
				if (playerType == null && gcType == null) return;

				UnityEngine.Object[] players = playerType != null
					? FindObjectsByTypeSafe(playerType) : new UnityEngine.Object[0];
				UnityEngine.Object[] gcs = gcType != null
					? FindObjectsByTypeSafe(gcType) : new UnityEngine.Object[0];

				foreach (var obj in players)
				{
					CheckFloat(obj, new[] { "walkSpeed", "moveSpeed" }, 15f, "YÜRÜME HIZI ANORMAL");
					CheckFloat(obj, new[] { "runSpeed" }, 20f, "KOŞU HIZI ANORMAL");
					CheckBool(obj, new[] { "godMode", "invincible", "infiniteStamina" }, "GODMODE/INVINCIBILITY ALANI");
					CheckBoolFalse(obj, new[] { "sweeping", "hugging", "jumpRope" }, "ZORLA TUTMA FLAG'LERİ SIFIRLANMIŞ");
				}

				foreach (var obj in gcs)
				{
					CheckInt(obj, new[] { "notebooks" }, 1000, "NOTEBOOK SAYACI ANORMAL");
					CheckBool(obj, new[] { "finaleMode", "spoopMode" }, "FINALE/SPOOP MODU AÇIK");
					CheckBool(obj, new[] { "debugMode" }, "DEBUG MODU AÇIK");
				}
			}
			catch (Exception e) { Debug.Log("[GameDevAntiCheat] Value scan: " + e.Message); }
		}

		/// <summary>
		/// 5) Assembly-CSharp.dll içine DOĞRUDAN yazılmış hile kodlarını tespit et.
		/// Bazı kişiler BepInEx plugin'i yerine oyunun kendi assembly'sini
		/// değiştirip hile metodları ekler — bunları yakalar:
		///   - Şüpheli tip/metot/alan adları (Cheat, Hack, Godmode, NoClip, ...)
		///   - DLL içindeki şüpheli string'ler (ASCII + UTF-16)
		///   - Bilinen hile GUID'lerinin assembly içinde geçmesi
		/// </summary>
		private void ScanAssemblyCode()
		{
			try
			{
				// 1) Assembly-CSharp assembly'sini bul
				Assembly asm = null;
				foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
				{
					string n = a.GetName().Name ?? "";
					if (n.StartsWith("Assembly-CSharp", StringComparison.OrdinalIgnoreCase))
					{ asm = a; break; }
				}
				if (asm == null) return;

				string[] suspectWords =
				{
					"cheat", "hack", "godmode", "noclip", "wallhack", "infinite",
					"speedhack", "aimbot", "teleport", "autocollect", "freecam",
					"modconsole", "cheatmenu", "extracheats"
				};

				// 2) Tip/metot/alan adlarında şüpheli kelime ara
				int found = 0;
				foreach (Type t in asm.GetTypes())
				{
					if (ContainsAny(t.Name, suspectWords))
					{
						Add("ASSEMBLY'DE ŞÜPHELİ TİP: " + t.FullName);
						if (++found >= 10) break;
					}
					foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
					                               BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
					{
						if (ContainsAny(m.Name, suspectWords))
						{
							Add("ASSEMBLY'DE ŞÜPHELİ METOT: " + t.Name + "." + m.Name + "()");
							if (++found >= 10) break;
						}
					}
					foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic |
					                              BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
					{
						if (ContainsAny(f.Name, suspectWords))
						{
							Add("ASSEMBLY'DE ŞÜPHELİ ALAN: " + t.Name + "." + f.Name);
							if (++found >= 10) break;
						}
					}
					if (found >= 10) break;
				}

				// 3) DLL dosyasının içindeki string'leri tara (reflection atlayan kodları da yakalar)
				try
				{
					string dllPath = Path.Combine(Application.dataPath, "Managed", "Assembly-CSharp.dll");
					if (File.Exists(dllPath))
					{
						byte[] bytes = File.ReadAllBytes(dllPath);

						// 0) Orijinal hash doğrulaması (geliştirici hash girdiyse)
						if (TrustedAssemblyHashes.Length > 0)
						{
							string hash;
							using (var sha = SHA256.Create())
								hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
							bool trusted = TrustedAssemblyHashes.Any(h =>
								string.Equals(h.Replace("-", "").Trim(), hash, StringComparison.OrdinalIgnoreCase));
							if (!trusted)
								Add("ASSEMBLY-CSHARP.DLL DEĞİŞTİRİLMİŞ! SHA256=" + hash);
						}

						string ascii = System.Text.Encoding.GetEncoding("ISO-8859-1").GetString(bytes);
						string utf16 = System.Text.Encoding.Unicode.GetString(bytes);
						int stringHits = 0;
						foreach (string w in suspectWords)
						{
							if (ascii.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0 ||
							    utf16.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)
							{
								Add("ASSEMBLY STRINGS'İNDE ŞÜPHELİ KELİME: " + w);
								if (++stringHits >= 6) break;
							}
						}
						// Bilinen hile GUID'leri assembly içinde geçiyor mu?
						foreach (string guid in KnownCheatGuids)
						{
							if (ascii.IndexOf(guid, StringComparison.OrdinalIgnoreCase) >= 0 ||
							    utf16.IndexOf(guid, StringComparison.OrdinalIgnoreCase) >= 0)
								Add("ASSEMBLY İÇİNDE HİLE ID'Sİ: " + guid);
						}
					}
				}
				catch { }
			}
			catch (Exception e) { Debug.Log("[GameDevAntiCheat] Assembly scan: " + e.Message); }
		}

		private static bool ContainsAny(string name, string[] words)
		{
			foreach (string w in words)
				if (name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			return false;
		}

		// ---------------------------------------------------------- yardımcılar --

		private static UnityEngine.Object[] FindObjectsByTypeSafe(Type t)
		{
			var list = new List<UnityEngine.Object>();
			foreach (var o in UnityEngine.Object.FindObjectsOfType(typeof(GameObject)))
			{
				var go = o as GameObject;
				if (go != null && go.GetComponent(t) != null) list.Add(go.GetComponent(t));
			}
			return list.ToArray();
		}

		private static Type FindType(params string[] names)
		{
			foreach (string n in names)
			{
				Type t = Type.GetType(n) ?? FindTypeInLoadedAssemblies(n);
				if (t != null) return t;
			}
			return null;
		}

		private static Type FindTypeInLoadedAssemblies(string fullName)
		{
			foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
			{
				try { Type t = asm.GetType(fullName); if (t != null) return t; }
				catch { }
			}
			return null;
		}

		private static void CheckFloat(object target, string[] fields, float limit, string reason)
		{
			foreach (string f in fields)
			{
				FieldInfo fi = AccessToolsField(target.GetType(), f, typeof(float));
				if (fi == null) continue;
				float v = (float)fi.GetValue(target);
				if (v > limit) Add(reason + " (" + f + "=" + v.ToString("0.0") + ")");
			}
		}

		private static void CheckInt(object target, string[] fields, int limit, string reason)
		{
			foreach (string f in fields)
			{
				FieldInfo fi = AccessToolsField(target.GetType(), f, typeof(int));
				if (fi == null) continue;
				int v = (int)fi.GetValue(target);
				if (v > limit) Add(reason + " (" + f + "=" + v + ")");
			}
		}

		private static void CheckBool(object target, string[] fields, string reason)
		{
			foreach (string f in fields)
			{
				FieldInfo fi = AccessToolsField(target.GetType(), f, typeof(bool));
				if (fi != null && (bool)fi.GetValue(target)) Add(reason + " (" + f + "=true)");
			}
		}

		private static void CheckBoolFalse(object target, string[] fields, string reason)
		{
			foreach (string f in fields)
			{
				FieldInfo fi = AccessToolsField(target.GetType(), f, typeof(bool));
				if (fi != null && !(bool)fi.GetValue(target)) Add(reason + " (" + f + "=false)");
			}
		}

		/// <summary>HarmonyLib.AccessTools olmadan alan bul (sıfır bağımlılık).</summary>
		private static FieldInfo AccessToolsField(Type type, string name, Type fieldType)
		{
			Type t = type;
			while (t != null)
			{
				FieldInfo f = t.GetField(name,
					BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
				if (f != null && f.FieldType == fieldType) return f;
				t = t.BaseType;
			}
			return null;
		}

		private static void Add(string finding)
		{
			if (!Findings.Contains(finding)) Findings.Add(finding);
		}
	}
}
