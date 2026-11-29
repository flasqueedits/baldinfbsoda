using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace GameDev.AntiCheat
{
	/// <summary>
	/// CHEAT ID WATCHER — "ID bakıcı".
	///
	/// Hile plugin GUID/ID'lerini (ör. com.cheat.baldi, com.mod.baldi.infinitebsoda)
	/// TAKİP EDER ve kalıcı bir dosyaya kaydeder:
	///   &lt;oyun klasörü&gt;/BepInEx/cheat_id_watchlist.txt
	///
	/// Aynı ID tekrar görülürse "DAHA ÖNCE DE TESPİT EDİLDİ" olarak işaretler
	/// ve kaç kez görüldüğünü / ilk-son görülme zamanını tutar.
	///
	/// SIFIR BAĞIMLILIK: sadece UnityEngine. GameDevAntiCheat.cs ile birlikte
	/// Assets/ klasörüne at; build gerekmez.
	/// </summary>
	public sealed class CheatIdWatcher : MonoBehaviour
	{
		/// <summary>Kayıtlı bir hile ID'si tekrar görüldüğünde tetiklenir.</summary>
		public static event Action<string, int> OnRepeatOffender; // (id, görülme sayısı)

		/// <summary>Takip edilecek hile ID'leri — kendi listeni genişlet.</summary>
		public static readonly string[] WatchedIds =
		{
			"com.cheat.baldi",
			"com.cheat.baldi.infinitebsoda",
			"com.cheat.baldi.godmode",
			"com.mod.baldi.infinitebsoda",
			"com.mod.baldi.bsoda",
			"com.baldi.cheat",
			"com.baldicheat",
		};

		/// <summary>Kayıt dosyasının yolu (oyun klasörü/BepInEx/cheat_id_watchlist.txt).</summary>
		public static string WatchlistPath
		{
			get
			{
				string root = Directory.GetParent(Application.dataPath)?.FullName;
				return Path.Combine(root ?? Application.dataPath, "BepInEx", "cheat_id_watchlist.txt");
			}
		}

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
		private static void Bootstrap()
		{
			if (FindObjectOfType<CheatIdWatcher>() != null) return;
			var go = new GameObject("[CheatIdWatcher]");
			go.AddComponent<CheatIdWatcher>();
			DontDestroyOnLoad(go);
		}

		private void Start()
		{
			Invoke("Check", 3f); // oyun oturuncaya kadar bekle
		}

		/// <summary>Takip listesini tarar, yeni ID'leri kaydeder, tekrarları bildirir.</summary>
		public void Check()
		{
			try
			{
				var installed = GetInstalledPluginIds();
				if (installed.Count == 0) return;

				var records = LoadWatchlist();
				bool changed = false;
				foreach (string id in installed)
				{
					if (!IsWatched(id)) continue;

					if (records.ContainsKey(id))
					{
						var r = records[id];
						r.Count++;
						r.LastSeen = DateTime.Now;
						Debug.Log("[CheatIdWatcher] TEKRAR: " + id + " (" + r.Count + ". görülme)");
						try { OnRepeatOffender?.Invoke(id, r.Count); } catch { }
					}
					else
					{
						records[id] = new Record
						{
							Id = id,
							FirstSeen = DateTime.Now,
							LastSeen = DateTime.Now,
							Count = 1
						};
						Debug.Log("[CheatIdWatcher] YENİ HİLE ID'Sİ KAYDEDİLDİ: " + id);
					}
					changed = true;
				}
				if (changed) SaveWatchlist(records);
			}
			catch (Exception e) { Debug.Log("[CheatIdWatcher] Check: " + e.Message); }
		}

		/// <summary>Yüklü BepInEx plugin ID'lerini reflection ile oku (sıfır bağımlılık).</summary>
		private static List<string> GetInstalledPluginIds()
		{
			var result = new List<string>();
			try
			{
				Type chainloader = Type.GetType("BepInEx.Bootstrap.Chainloader, BepInEx");
				if (chainloader == null)
					foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
					{
						chainloader = asm.GetType("BepInEx.Bootstrap.Chainloader");
						if (chainloader != null) break;
					}
				if (chainloader == null) return result; // BepInEx yok

				var prop = chainloader.GetProperty("PluginInfos",
					System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
				var infos = prop?.GetValue(null, null) as System.Collections.IDictionary;
				if (infos == null) return result;
				foreach (object key in infos.Keys)
					if (key != null) result.Add(key.ToString());
			}
			catch (Exception e) { Debug.Log("[CheatIdWatcher] Plugin scan: " + e.Message); }
			return result;
		}

		private static bool IsWatched(string id)
		{
			foreach (string w in WatchedIds)
				if (string.Equals(id, w, StringComparison.OrdinalIgnoreCase)) return true;
			return false;
		}

		// ---------------------------------------------------------- kayit dosyasi --

		[Serializable]
		private sealed class Record
		{
			public string Id;
			public DateTime FirstSeen;
			public DateTime LastSeen;
			public int Count;

			public override string ToString()
			{
				return Id + " | ilk=" + FirstSeen.ToString("yyyy-MM-dd HH:mm") +
				       " | son=" + LastSeen.ToString("yyyy-MM-dd HH:mm") + " | " + Count + " kez";
			}
		}

		private static Dictionary<string, Record> LoadWatchlist()
		{
			var dict = new Dictionary<string, Record>(StringComparer.OrdinalIgnoreCase);
			try
			{
				string path = WatchlistPath;
				if (!File.Exists(path)) return dict;
				foreach (string line in File.ReadAllLines(path))
				{
					if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
					var parts = line.Split('|');
					if (parts.Length < 4) continue;
					Record r = new Record
					{
						Id = parts[0].Trim(),
						FirstSeen = ParseDate(parts[1]),
						LastSeen = ParseDate(parts[2]),
						Count = int.TryParse(parts[3].Trim(), out int c) ? c : 1
					};
					dict[r.Id] = r;
				}
			}
			catch (Exception e) { Debug.Log("[CheatIdWatcher] Load: " + e.Message); }
			return dict;
		}

		private static void SaveWatchlist(Dictionary<string, Record> records)
		{
			try
			{
				string path = WatchlistPath;
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				var lines = new List<string>
				{
					"# Cheat ID Watchlist - GameDev.AntiCheat",
					"# format: id | ilk gorulme | son gorulme | kac kez",
					"# uretildi: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
				};
				lines.AddRange(records.Values.OrderBy(r => r.Id).Select(r => r.ToString()));
				File.WriteAllLines(path, lines);
			}
			catch (Exception e) { Debug.Log("[CheatIdWatcher] Save: " + e.Message); }
		}

		private static DateTime ParseDate(string s)
		{
			return DateTime.TryParse(s?.Replace("ilk=", "").Replace("son=", "").Trim(), out DateTime d)
				? d : DateTime.Now;
		}
	}
}
