using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace BaldiInfiniteBsoda
{
	/// <summary>
	/// Ek hile paketi — hepsi runtime reflection ile, Assembly-CSharp'e compile-time bağımlılık YOK.
	///
	/// Gerçek oyun alanları (Assembly-CSharp.dll'den çıkarıldı):
	///   PlayerScript: walkSpeed, runSpeed, slowSpeed, playerSpeed, cc (CharacterController),
	///                 jumpRopeScreen, guilt, gameOver, moveDirection
	///   GameControllerScript: notebooks, item[], itemTextures[], cullingMask, camera,
	///                         gameOverDelay, baldiScrpt
	///   BaldiScript: agent (NavMeshAgent), flash (Image), cameraAnimator, hudAnimator,
	///                baldiAnger, baldiTempAnger, timeToAnger, antiHearing
	///   PlaytimeScript / PrincipalScript / BullyScript: agent / cc / enemy bileşenleri
	/// </summary>
	internal static class ExtraCheats
	{
		// ---------------------------------------------------------- speed --
		private static readonly string[] SpeedFields =
			{ "walkSpeed", "runSpeed", "slowSpeed", "playerSpeed", "moveSpeed", "speed" };

		private static readonly Dictionary<string, float> _speedBackup = new Dictionary<string, float>();

		public static bool SpeedActive { get; private set; }
		public static float SpeedMultiplier = 3f;

		public static void ToggleSpeed()
		{
			SpeedActive = !SpeedActive;
			if (!SpeedActive) RestoreSpeed();
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Speed hack: ", "Hız hilesi: ") +
				L.OnOff(SpeedActive) + (SpeedActive ? " x" + SpeedMultiplier.ToString("0.0") : ""));
		}

		public static void ApplySpeed()
		{
			if (!SpeedActive || !GameAccess.HasPlayer) return;
			var p = GameAccess.Player;
			var t = p.GetType();
			foreach (string name in SpeedFields)
			{
				FieldInfo f = AccessTools.Field(t, name);
				if (f == null) continue;
				if (f.FieldType != typeof(float)) continue;
				if (!_speedBackup.ContainsKey(name)) _speedBackup[name] = (float)f.GetValue(p);
				// Her karede orijinal değer x çarpan (birikmesin).
				f.SetValue(p, _speedBackup[name] * SpeedMultiplier);
			}
		}

		private static void RestoreSpeed()
		{
			if (!GameAccess.HasPlayer) return;
			var p = GameAccess.Player;
			var t = p.GetType();
			foreach (var kv in _speedBackup)
			{
				FieldInfo f = AccessTools.Field(t, kv.Key);
				if (f != null && f.FieldType == typeof(float)) f.SetValue(p, kv.Value);
			}
			_speedBackup.Clear();
		}

		// ---------------------------------------------------------- slow motion --
		public static bool SlowMoActive { get; private set; }
		public static float SlowMoScale = 0.35f;

		public static void ToggleSlowMo()
		{
			SlowMoActive = !SlowMoActive;
			Time.timeScale = SlowMoActive ? SlowMoScale : 1f;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Slow motion: ", "Yavaş çekim: ") +
				L.OnOff(SlowMoActive) + (SlowMoActive ? " (" + SlowMoScale.ToString("0.00") + "x)" : ""));
		}

		public static void ApplySlowMo()
		{
			if (!SlowMoActive) return;
			Time.timeScale = SlowMoScale; // oyun/sahne değişse de sabit kalsın
		}

		// ---------------------------------------------------------- item spam --
		public static bool ItemsActive { get; private set; }
		public static int ItemId = 4; // 4 = BSODA

		public static void ToggleItems()
		{
			ItemsActive = !ItemsActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("All items: ", "Tüm eşyalar: ") + L.OnOff(ItemsActive) +
				(ItemsActive ? " (id " + ItemId + ")" : ""));
		}

		public static void ApplyItems()
		{
			if (!ItemsActive || !GameAccess.HasGameController) return;
			int[] items = GameAccess.GetItemArray();
			if (items == null || items.Length == 0) return;

			bool changed = false;
			for (int i = 0; i < items.Length; i++)
				if (items[i] != ItemId) { items[i] = ItemId; changed = true; }
			if (!changed) return;

			// HUD ikonlarını da güncelle (itemTextures[id] varsa).
			try
			{
				Array icons = GameAccess.GetIconArray();
				Array slots = GameAccess.GetSlotArray();
				if (icons != null && slots != null && ItemId >= 0 && ItemId < icons.Length)
				{
					object tex = icons.GetValue(ItemId);
					for (int i = 0; i < slots.Length; i++)
						if (tex != null) GameAccess.SetSlotTexture(slots.GetValue(i), tex);
				}
			}
			catch { }
		}

		// ---------------------------------------------------------- NPC freeze --
		private static readonly string[] NpcTypes =
			{ "BaldiScript", "PlaytimeScript", "PrincipalScript", "BullyScript", "FirstPrizeScript", "CraftersScript" };

		private static readonly List<MonoBehaviour> _frozenNpcs = new List<MonoBehaviour>();
		private static readonly List<float> _frozenSpeeds = new List<float>();

		public static bool NpcFreezeActive { get; private set; }

		public static void ToggleNpcFreeze()
		{
			NpcFreezeActive = !NpcFreezeActive;
			if (!NpcFreezeActive) RestoreNpcs();
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("NPC freeze: ", "NPC dondurma: ") + L.OnOff(NpcFreezeActive));
		}

		public static void ApplyNpcFreeze()
		{
			if (!NpcFreezeActive) return;
			if (_frozenNpcs.Count == 0)
			{
				foreach (string tn in NpcTypes)
				{
					Type t = AccessTools.TypeByName(tn);
					if (t == null) continue;
					foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
					{
						var mb = obj as MonoBehaviour;
						if (mb == null || _frozenNpcs.Contains(mb)) continue;
						_frozenNpcs.Add(mb);

						// NavMeshAgent varsa hızını 0 yap (eski değeri sakla).
						FieldInfo agentField = AccessTools.Field(t, "agent");
						if (agentField != null)
						{
							var agent = agentField.GetValue(mb) as NavMeshAgent;
							if (agent != null)
							{
								_frozenSpeeds.Add(agent.speed);
								agent.speed = 0f;
								agent.ResetPath();
							}
						}
						// Baldi özel: kovalamayı kapat, öfkeyi sıfırla.
						SetFloatField(mb, "baldiAnger", 0f);
						SetFloatField(mb, "baldiTempAnger", 0f);
						SetFloatField(mb, "timeToAnger", 99999f);
						SetBoolField(mb, "canChase", false);
						SetBoolField(mb, "antiHearing", true);
						SetFloatField(mb, "antiHearingTime", 99999f);
					}
				}
			}

			// Her karede güvence: ajanlar durmaya devam etsin.
			int idx = 0;
			foreach (var mb in _frozenNpcs)
			{
				if (mb == null) continue;
				FieldInfo agentField = AccessTools.Field(mb.GetType(), "agent");
				var agent = agentField?.GetValue(mb) as NavMeshAgent;
				if (agent != null) agent.speed = 0f;
				SetFloatField(mb, "baldiAnger", 0f);
				SetFloatField(mb, "baldiTempAnger", 0f);
				SetBoolField(mb, "canChase", false);
				idx++;
			}
		}

		private static void RestoreNpcs()
		{
			int i = 0;
			foreach (var mb in _frozenNpcs)
			{
				if (mb == null) continue;
				FieldInfo agentField = AccessTools.Field(mb.GetType(), "agent");
				var agent = agentField?.GetValue(mb) as NavMeshAgent;
				if (agent != null && i < _frozenSpeeds.Count) agent.speed = _frozenSpeeds[i];
				SetBoolField(mb, "canChase", true);
				i++;
			}
			_frozenNpcs.Clear();
			_frozenSpeeds.Clear();
		}

		// ---------------------------------------------------------- no jumpscare --
		public static bool NoJumpscareActive { get; private set; }

		public static void ToggleNoJumpscare()
		{
			NoJumpscareActive = !NoJumpscareActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("No jumpscare: ", "Jumpscare yok: ") + L.OnOff(NoJumpscareActive));
		}

		public static void ApplyNoJumpscare()
		{
			if (!NoJumpscareActive) return;
			// Baldi'nin jumpscare görsel/animasyon bileşenlerini kapat.
			Type baldiType = AccessTools.TypeByName("BaldiScript");
			if (baldiType != null)
			{
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(baldiType))
				{
					var mb = obj as MonoBehaviour;
					if (mb == null) continue;
					SetObjectActive(mb, "flash", false);          // parlak Flaş görseli
					SetObjectActive(mb, "cameraAnimator", false); // kamera yakınlaştırma
					SetObjectActive(mb, "hudAnimator", false);    // HUD kırmızı flaş
				}
			}
			// Oyuncu tarafı: oyunu asla game-over'a sokma.
			if (GameAccess.HasPlayer)
			{
				GameAccess.SetBool(GameAccess.Player, new[] { "gameOver" }, false);
				GameAccess.SetFloat(GameAccess.Player, new[] { "guilt" }, 0f);
			}
		}

		// ---------------------------------------------------------- noclip --
		public static bool NoclipActive { get; private set; }

		public static void ToggleNoclip()
		{
			NoclipActive = !NoclipActive;
			if (GameAccess.HasPlayer)
			{
				var cc = GameAccess.Player.GetComponent<CharacterController>();
				if (cc != null) cc.enabled = !NoclipActive;
			}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Noclip: ", "Duvar geçme: ") + L.OnOff(NoclipActive));
		}

		/// <summary>Noclip açıkken yer çekimini engelle (karakter düşmesin).</summary>
		public static void ApplyNoclip()
		{
			if (!NoclipActive || !GameAccess.HasPlayer) return;
			var cc = GameAccess.Player.GetComponent<CharacterController>();
			if (cc != null) cc.enabled = false;
		}

		// ---------------------------------------------------------- teleport --
		public static int Teleports;

		public static void TeleportForward(float meters = 12f)
		{
			if (!GameAccess.HasPlayer) return;
			Transform tr = GameAccess.Player.transform;
			Vector3 dir = tr.forward;
			dir.y = 0f;
			if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
			tr.position += dir.normalized * meters;
			Teleports++;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Teleported forward ", "İleri ışınlandı ") +
				meters.ToString("0") + L.C(" m (#", " m (#") + Teleports + ")");
		}

		// ---------------------------------------------------------- FOV --
		public static float FieldOfView = 90f;

		public static void ApplyFov()
		{
			var cam = Camera.main;
			if (cam != null && Mathf.Abs(cam.fieldOfView - FieldOfView) > 0.1f)
				cam.fieldOfView = FieldOfView;
		}

		public static void SetFov(float value)
		{
			FieldOfView = Mathf.Clamp(value, 40f, 130f);
			ApplyFov();
		}

		// ---------------------------------------------------------- wallhack (ESP) --
		public static bool WallhackActive { get; private set; }
		private static readonly List<Renderer> _espRenderers = new List<Renderer>();

		public static void ToggleWallhack()
		{
			WallhackActive = !WallhackActive;
			if (!WallhackActive) RestoreWallhack();
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Wallhack (see NPCs through walls): ", "Duvar hilesi (NPC'ler duvar arkadan görünür): ") + L.OnOff(WallhackActive));
		}

		public static void ApplyWallhack()
		{
			if (!WallhackActive) return;
			if (_espRenderers.Count == 0)
			{
				foreach (string tn in NpcTypes)
				{
					Type t = AccessTools.TypeByName(tn);
					if (t == null) continue;
					foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
					{
						var mb = obj as MonoBehaviour;
						if (mb == null) continue;
						foreach (var r in mb.GetComponentsInChildren<Renderer>(true))
						{
							if (r == null || _espRenderers.Contains(r)) continue;
							try
							{
								// ZTest = 8 (Always) -> duvarlarin arkasinda da cizilir.
								var mat = r.material; // klonlanir, oyunun orijinali bozulmaz
								if (mat != null && mat.HasProperty("_ZTest")) mat.SetFloat("_ZTest", 8f);
								_espRenderers.Add(r);
							}
							catch { }
						}
					}
				}
			}
		}

		private static void RestoreWallhack()
		{
			foreach (var r in _espRenderers)
			{
				if (r == null) continue;
				try
				{
					var mat = r.material;
					if (mat != null && mat.HasProperty("_ZTest")) mat.SetFloat("_ZTest", 4f); // LEqual
				}
				catch { }
			}
			_espRenderers.Clear();
		}

		// ---------------------------------------------------------- notebooks --
		public static int NotebookCount = 20;

		public static void SetNotebooks(int value)
		{
			if (!GameAccess.HasGameController) return;
			NotebookCount = Mathf.Max(0, value);
			GameAccess.SetInt(GameAccess.Gc, GameAccess.NotebooksField, NotebookCount);
			GameAccess.InvokeGc(new[] { "UpdateNotebookCount" });
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Notebooks set to ", "Notebook sayısı ayarlandı: ") + NotebookCount);
		}

		public static int GetNotebooks()
		{
			return GameAccess.HasGameController
				? GameAccess.GetInt(GameAccess.Gc, GameAccess.NotebooksField, 0)
				: NotebookCount;
		}

		// ---------------------------------------------------------- audio pitch --
		public static float AudioPitch = 1f;

		public static void SetAudioPitch(float value)
		{
			AudioPitch = Mathf.Clamp(value, 0.25f, 2.5f);
			foreach (var src in UnityEngine.Object.FindObjectsOfType<AudioSource>())
				try { src.pitch = AudioPitch; } catch { }
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Audio pitch: ", "Ses perdesi: ") + AudioPitch.ToString("0.00"));
		}

		// ---------------------------------------------------------- Baldi calm --
		public static bool CalmBaldiActive { get; private set; }

		public static void ToggleCalmBaldi()
		{
			CalmBaldiActive = !CalmBaldiActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Calm Baldi (never angry): ", "Sakin Baldi (asla kızmaz): ") + L.OnOff(CalmBaldiActive));
		}

		public static void ApplyCalmBaldi()
		{
			if (!CalmBaldiActive) return;
			Type baldiType = AccessTools.TypeByName("BaldiScript");
			if (baldiType == null) return;
			foreach (object obj in UnityEngine.Object.FindObjectsOfType(baldiType))
			{
				var mb = obj as MonoBehaviour;
				if (mb == null) continue;
				SetFloatField(mb, "baldiAnger", 0f);
				SetFloatField(mb, "baldiTempAnger", 0f);
				SetFloatField(mb, "timeToAnger", 99999f);
				SetFloatField(mb, "angerRate", 0f);
				SetBoolField(mb, "canChase", false);
			}
		}

		// ---------------------------------------------------------- yardımcılar --
		private static void SetFloatField(object target, string name, float value)
		{
			if (target == null) return;
			try { FieldInfo f = AccessTools.Field(target.GetType(), name); if (f != null && f.FieldType == typeof(float)) f.SetValue(target, value); }
			catch { }
		}

		/// <summary>Bir MonoBehaviour alanındaki GameObject/Behaviour'ı aç/kapat (jailbreak için).</summary>
		private static void SetObjectActiveOn(MonoBehaviour target, string fieldName, bool active)
		{
			if (target == null) return;
			try
			{
				FieldInfo f = AccessTools.Field(target.GetType(), fieldName);
				object o = f?.GetValue(target);
				if (o is GameObject go) { go.SetActive(active); return; }
				if (o is Behaviour b) { b.enabled = active; }
			}
			catch { }
		}

		/// <summary>Verilen MonoBehaviour üzerinde parametresiz metot çağırır.</summary>
		private static void InvokeOn(MonoBehaviour target, string[] names)
		{
			if (target == null) return;
			try
			{
				MethodInfo m = AccessTools.Method(target.GetType(), names[0]);
				if (m != null && m.GetParameters().Length == 0) m.Invoke(target, null);
			}
			catch { }
		}

		private static void SetIntField(object target, string name, int value)
		{
			if (target == null) return;
			try { FieldInfo f = AccessTools.Field(target.GetType(), name); if (f != null && f.FieldType == typeof(int)) f.SetValue(target, value); }
			catch { }
		}

		private static void SetBoolField(object target, string name, bool value)
		{
			if (target == null) return;
			try { FieldInfo f = AccessTools.Field(target.GetType(), name); if (f != null && f.FieldType == typeof(bool)) f.SetValue(target, value); }
			catch { }
		}

		private static void SetObjectActive(object target, string fieldName, bool active)
		{
			if (target == null) return;
			try
			{
				FieldInfo f = AccessTools.Field(target.GetType(), fieldName);
				if (f == null) return;
				object o = f.GetValue(target);
				// Animator/Image/AudioSource gibi bileşenler Behaviour'dan gelir (enabled özelliği orada).
				var behaviour = o as Behaviour;
				if (behaviour != null) { behaviour.enabled = active; return; }
				var go = o as GameObject;
				if (go != null) go.SetActive(active);
			}
			catch { }
		}

		// ======================================================================
		// YENİ HİLELER (2.4.0)
		// ======================================================================

		// ---------------------------------------------------------- yüksek atlama --
		public static bool HighJumpActive { get; private set; }
		public static float JumpMultiplier = 3f;
		private static float _origGravityY = float.NaN;

		public static void ToggleHighJump()
		{
			HighJumpActive = !HighJumpActive;
			if (HighJumpActive)
			{
				if (float.IsNaN(_origGravityY)) _origGravityY = Physics.gravity.y;
				Physics.gravity = new Vector3(0f, _origGravityY / JumpMultiplier, 0f);
			}
			else
			{
				if (!float.IsNaN(_origGravityY)) Physics.gravity = new Vector3(0f, _origGravityY, 0f);
				_origGravityY = float.NaN;
			}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("High jump / low gravity: ", "Yüksek atlama / düşük yer çekimi: ") +
				L.OnOff(HighJumpActive) + (HighJumpActive ? " x" + JumpMultiplier.ToString("0.0") : ""));
		}

		public static void SetJumpMultiplier(float v)
		{
			JumpMultiplier = Mathf.Clamp(v, 1f, 8f);
			if (HighJumpActive && !float.IsNaN(_origGravityY))
				Physics.gravity = new Vector3(0f, _origGravityY / JumpMultiplier, 0f);
		}

		// ---------------------------------------------------------- uçma (fly) --
		public static bool FlyActive { get; private set; }
		public static float FlySpeed = 12f;

		public static void ToggleFly()
		{
			FlyActive = !FlyActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Fly mode: ", "Uçma modu: ") + L.OnOff(FlyActive) +
				(FlyActive ? " (Space up / Ctrl down)" : ""));
		}

		/// <summary>Her karede: Space ile yukarı, LeftCtrl ile aşağı uç (noclip ile birlikte çalışır).</summary>
		public static void ApplyFly()
		{
			if (!FlyActive || !GameAccess.HasPlayer) return;
			float dy = 0f;
			if (Input.GetKey(KeyCode.Space)) dy += 1f;
			if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) dy -= 1f;
			if (dy == 0f) return;
			GameAccess.Player.transform.position += Vector3.up * (dy * FlySpeed * Time.unscaledDeltaTime);
			BaldiInfiniteBsodaPlugin.LogBoth("[Fly] moved " + (dy > 0 ? "up" : "down"));
		}

		// ---------------------------------------------------------- düşmanları sil --
		public static bool EnemiesHidden { get; private set; }
		private static readonly List<GameObject> _hiddenEnemies = new List<GameObject>();

		public static void ToggleEnemiesHidden()
		{
			EnemiesHidden = !EnemiesHidden;
			if (EnemiesHidden)
			{
				_hiddenEnemies.Clear();
				foreach (string tn in NpcTypes)
				{
					Type t = AccessTools.TypeByName(tn);
					if (t == null) continue;
					foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
					{
						var mb = obj as MonoBehaviour;
						if (mb == null || mb.gameObject == null) continue;
						if (_hiddenEnemies.Contains(mb.gameObject)) continue;
						_hiddenEnemies.Add(mb.gameObject);
						mb.gameObject.SetActive(false);
					}
				}
			}
			else
			{
				foreach (var go in _hiddenEnemies)
					if (go != null) go.SetActive(true);
				_hiddenEnemies.Clear();
			}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Enemies hidden: ", "Düşmanlar gizlendi: ") + L.OnOff(EnemiesHidden) +
				" (" + _hiddenEnemies.Count + ")");
		}

		// ---------------------------------------------------------- notebook topla --
		public static bool AutoNotebooksActive { get; private set; }

		public static void ToggleAutoNotebooks()
		{
			AutoNotebooksActive = !AutoNotebooksActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Auto collect notebooks: ", "Notebook otomatik topla: ") + L.OnOff(AutoNotebooksActive));
		}

		public static void ApplyAutoNotebooks()
		{
			if (!AutoNotebooksActive || !GameAccess.HasGameController) return;
			Type t = GameAccess.Gc.GetType();
			FieldInfo f = AccessTools.Field(t, "notebookPickups");
			var pickups = f?.GetValue(GameAccess.Gc) as GameObject[];
			if (pickups == null) return;
			int collected = 0;
			foreach (var go in pickups)
			{
				if (go == null || !go.activeSelf) continue;
				go.SetActive(false);
				collected++;
			}
			if (collected > 0)
			{
				GameAccess.InvokeGc(new[] { "CollectNotebook" });
				BaldiInfiniteBsodaPlugin.LogBoth(L.C("Auto-collected notebooks: ", "Otomatik toplanan notebook: ") + collected);
			}
		}

		// ---------------------------------------------------------- guilt / süre sıfırla --
		public static void ResetGuiltAndTimer()
		{
			if (GameAccess.HasPlayer)
			{
				GameAccess.SetFloat(GameAccess.Player, new[] { "guilt", "initGuilt" }, 0f);
				GameAccess.SetTextValue(GameAccess.Player, new[] { "guiltType" }, "");
			}
			if (GameAccess.HasGameController)
			{
				GameAccess.SetFloat(GameAccess.Gc, new[] { "gameOverDelay" }, 99999f);
			}
			Type baldiType = AccessTools.TypeByName("BaldiScript");
			if (baldiType != null)
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(baldiType))
				{
					var mb = obj as MonoBehaviour;
					if (mb == null) continue;
					SetFloatField(mb, "baldiAnger", 0f);
					SetFloatField(mb, "baldiTempAnger", 0f);
					SetFloatField(mb, "baldiWait", 99999f);
					SetFloatField(mb, "timeToAnger", 99999f);
				}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Guilt cleared, timer/anger reset.", "Suçluluk temizlendi, süre/öfke sıfırlandı."));
		}

		// ---------------------------------------------------------- kapılar / çıkışlar --
		public static void UnlockAllDoorsAndExits()
		{
			int doors = 0, entrances = 0;
			foreach (string tn in new[] { "DoorScript" })
			{
				Type t = AccessTools.TypeByName(tn);
				if (t == null) continue;
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
				{
					var mb = obj as MonoBehaviour;
					if (mb == null) continue;
					SetBoolField(mb, "bDoorLocked", false);
					GameAccess.InvokeOn(mb, new[] { "UnlockDoor" });
					doors++;
				}
			}
			foreach (string tn in new[] { "EntranceScript" })
			{
				Type t = AccessTools.TypeByName(tn);
				if (t == null) continue;
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
				{
					var mb = obj as MonoBehaviour;
					if (mb == null) continue;
					GameAccess.InvokeOn(mb, new[] { "Raise" });
					entrances++;
				}
			}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Doors unlocked: ", "Kapılar açıldı: ") + doors +
				L.C(", entrances raised: ", ", çıkışlar kaldırıldı: ") + entrances);
		}

		/// <summary>
		/// TÜM kapıları kilitler ve çıkışları alçaltır (kaçışı engeller).
		/// DoorScript: bDoorLocked=true + LockDoor(99999) — süresiz kilit.
		/// EntranceScript: Lower() — çıkışlar aşağı iner, ulaşılamaz olur.
		/// </summary>
		public static void LockAllDoors(int seconds = 99999)
		{
			int doors = 0, entrances = 0;
			Type doorType = AccessTools.TypeByName("DoorScript");
			if (doorType != null)
			{
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(doorType))
				{
					var mb = obj as MonoBehaviour;
					if (mb == null) continue;
					SetBoolField(mb, "bDoorLocked", true);
					// LockDoor(float saniye) metodu varsa uzun süreli kilitle
					try
					{
						MethodInfo lockM = AccessTools.Method(doorType, "LockDoor");
						if (lockM != null && lockM.GetParameters().Length == 1)
							lockM.Invoke(mb, new object[] { (float)seconds });
					}
					catch { }
					doors++;
				}
			}
			Type entranceType = AccessTools.TypeByName("EntranceScript");
			if (entranceType != null)
			{
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(entranceType))
				{
					var mb = obj as MonoBehaviour;
					if (mb == null) continue;
					GameAccess.InvokeOn(mb, new[] { "Lower" });
					entrances++;
				}
			}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("ALL DOORS LOCKED: ", "TÜM KAPILAR KİLİTLENDİ: ") + doors +
				L.C(" doors, ", " kapı, ") + entrances + L.C(" exits lowered.", " çıkış alçaltıldı."));
		}

		public static void TeleportToExit(int index = 0)
		{
			if (!GameAccess.HasGameController) return;
			Type t = GameAccess.Gc.GetType();
			FieldInfo f = AccessTools.Field(t, "entrance_" + Mathf.Clamp(index, 0, 3));
			var entrance = f?.GetValue(GameAccess.Gc) as Component;
			if (entrance == null || GameAccess.Player == null) return;
			Vector3 p = entrance.transform.position;
			GameAccess.Player.transform.position = new Vector3(p.x, p.y + 1f, p.z);
			Teleports++;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Teleported to exit ", "Çıkışa ışınlandı ") + index + " (#" + Teleports + ")");
		}

		// ---------------------------------------------------------- debug / endless --
		public static bool DebugModeActive { get; private set; }
		public static bool EndlessModeActive { get; private set; }

		public static void ToggleDebugMode()
		{
			DebugModeActive = !DebugModeActive;
			if (GameAccess.HasGameController)
				GameAccess.SetBool(GameAccess.Gc, new[] { "debugMode" }, DebugModeActive);
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Debug mode: ", "Debug modu: ") + L.OnOff(DebugModeActive));
		}

		public static void ToggleEndlessMode()
		{
			EndlessModeActive = !EndlessModeActive;
			Type baldiType = AccessTools.TypeByName("BaldiScript");
			if (baldiType != null)
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(baldiType))
				{
					var mb = obj as MonoBehaviour;
					if (mb != null) SetBoolField(mb, "endless", EndlessModeActive);
				}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Endless mode: ", "Sonsuz mod: ") + L.OnOff(EndlessModeActive));
		}

		// ======================================================================
		// YENİ HİLELER (2.6.0) — gerçek oyun alanları
		// ======================================================================

		// ---------------------------------------------------------- jailbreak --
		public static bool JailbreakActive { get; private set; }

		public static void ToggleJailbreak()
		{
			JailbreakActive = !JailbreakActive;
			if (JailbreakActive) ApplyJailbreak(); // hemen uygula, bir kare bekleme
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Jailbreak (sweeping/hugging/jump-rope): ", "Hapishane kaçışı (süpürme/sarılma/ip atlama): ") + L.OnOff(JailbreakActive));
		}

		public static void ApplyJailbreak()
		{
			if (!JailbreakActive || !GameAccess.HasPlayer) return;
			var p = GameAccess.Player;
			// Flag'leri her kare temizle (trigger'lar Godmode prefix'i ile bloklu).
			SetBoolField(p, "sweeping", false);
			SetBoolField(p, "hugging", false);
			SetBoolField(p, "jumpRope", false);
			// Zorla tutan oyun nesnelerini de kapat:
			//   ActivateJumpRope() coroutine'ini tetikleyenler, sweep/hug trigger'ları
			foreach (var name in new[] { "jumpRopeScreen", "gottaSweep", "firstPrizeTransform" })
				SetObjectActiveOn(p, name, false);
			// Zorla tutulan NPC ajanlarını durdur (gottaSweep / firstPrize)
			foreach (var name in new[] { "gottaSweep", "firstPrize" })
			{
				FieldInfo f = AccessTools.Field(p.GetType(), name);
				var agent = f?.GetValue(p) as NavMeshAgent;
				if (agent != null) { agent.speed = 0f; agent.ResetPath(); }
			}
			// Playtime'in ip oyununu iptal et.
			Type playtimeType = AccessTools.TypeByName("PlaytimeScript");
			if (playtimeType != null)
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(playtimeType))
				{
					var mb = obj as MonoBehaviour;
					if (mb == null) continue;
					SetBoolField(mb, "jumpRopeStarted", false);
					SetBoolField(mb, "playerSpotted", false);
				}
		}

		// ---------------------------------------------------------- no detention --
		public static bool NoDetentionActive { get; private set; }

		public static void ToggleNoDetention()
		{
			NoDetentionActive = !NoDetentionActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("No detention: ", "Ceza yok: ") + L.OnOff(NoDetentionActive));
		}

		public static void ApplyNoDetention()
		{
			if (!NoDetentionActive) return;
			Type type = AccessTools.TypeByName("PrincipalScript");
			if (type == null) return;
			foreach (object obj in UnityEngine.Object.FindObjectsOfType(type))
			{
				var mb = obj as MonoBehaviour;
				if (mb == null) continue;
				SetIntField(mb, "detentions", 0);
				SetBoolField(mb, "angry", false);
				SetBoolField(mb, "seesRuleBreak", false);
				SetFloatField(mb, "timeSeenRuleBreak", 0f);
			}
		}

		// ---------------------------------------------------------- playtime skip --
		public static bool PlaytimeSkipActive { get; private set; }

		public static void TogglePlaytimeSkip()
		{
			PlaytimeSkipActive = !PlaytimeSkipActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Playtime skip: ", "Playtime atla: ") + L.OnOff(PlaytimeSkipActive));
		}

		public static void ApplyPlaytimeSkip()
		{
			if (!PlaytimeSkipActive) return;
			Type type = AccessTools.TypeByName("PlaytimeScript");
			if (type == null) return;
			foreach (object obj in UnityEngine.Object.FindObjectsOfType(type))
			{
				var mb = obj as MonoBehaviour;
				if (mb == null) continue;
				SetBoolField(mb, "disappointed", true);   // hayal kirikligi -> oyunu birakir
				SetBoolField(mb, "jumpRopeStarted", false);
				SetBoolField(mb, "playerSpotted", false);
				SetFloatField(mb, "playCool", 0f);
				InvokeOn(mb, new[] { "Disappoint" });
			}
		}

		// ---------------------------------------------------------- boots --
		public static bool BootsActive { get; private set; }
		public static float BootsHeight = 3f;

		public static void ToggleBoots()
		{
			BootsActive = !BootsActive;
			if (GameAccess.HasPlayer)
				SetBoolField(GameAccess.Player, "bootsActive", BootsActive);
			// Oyunun boots efektini baslat/durdur
			if (GameAccess.HasPlayer)
				GameAccess.InvokePlayer(new[] { BootsActive ? "ActivateBoots" : "DeactivateBoots" });
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Spring boots: ", "Yaylı ayakkabı: ") + L.OnOff(BootsActive));
		}

		public static void ApplyBoots()
		{
			if (!BootsActive || !GameAccess.HasPlayer) return;
			var p = GameAccess.Player;
			SetBoolField(p, "bootsActive", true);
			FieldInfo h = AccessTools.Field(p.GetType(), "height");
			if (h != null && h.FieldType == typeof(float))
			{
				float current = (float)h.GetValue(p);
				if (current > 0f && current < BootsHeight) h.SetValue(p, BootsHeight);
			}
		}

		public static void SetBootsHeight(float v)
		{
			BootsHeight = Mathf.Clamp(v, 1f, 12f);
			if (BootsActive) ApplyBoots();
		}

		// ---------------------------------------------------------- black sky --
		public static bool BlackSkyActive { get; private set; }

		public static void ToggleBlackSky()
		{
			BlackSkyActive = !BlackSkyActive;
			if (GameAccess.HasPlayer)
			{
				FieldInfo f = AccessTools.Field(GameAccess.Player.GetType(), "blackSky");
				var mat = f?.GetValue(GameAccess.Player) as Material;
				if (mat != null)
				{
					// Kara gokyuzu materyalinin rengini degistir (acik/koyu)
					mat.color = BlackSkyActive ? Color.black : Color.white;
				}
			}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Black sky: ", "Kara gökyüzü: ") + L.OnOff(BlackSkyActive));
		}

		// ---------------------------------------------------------- alarm clock --
		public static bool AlarmControlActive { get; private set; }

		public static void ToggleAlarmControl()
		{
			AlarmControlActive = !AlarmControlActive;
			if (AlarmControlActive) TriggerAlarm(); // acilir acmaz cal
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Alarm control: ", "Alarm kontrolü: ") + L.OnOff(AlarmControlActive));
		}

		public static void TriggerAlarm()
		{
			Type type = AccessTools.TypeByName("AlarmClockScript");
			if (type == null) return;
			int n = 0;
			foreach (object obj in UnityEngine.Object.FindObjectsOfType(type))
			{
				var mb = obj as MonoBehaviour;
				if (mb == null) continue;
				SetFloatField(mb, "timeLeft", 0.05f); // hemen cal
				SetBoolField(mb, "rang", false);
				InvokeOn(mb, new[] { "Alarm" });
				n++;
			}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Alarm triggered: ", "Alarm çalındı: ") + n);
		}

		public static void ApplyAlarmControl()
		{
			if (!AlarmControlActive) return;
			Type type = AccessTools.TypeByName("AlarmClockScript");
			if (type == null) return;
			foreach (object obj in UnityEngine.Object.FindObjectsOfType(type))
			{
				var mb = obj as MonoBehaviour;
				if (mb != null) SetFloatField(mb, "lifeSpan", 99999f); // alarm hic bitmesin
			}
		}

		// ======================================================================
		// YENİ HİLELER (2.7.0) — gerçek oyun alanları
		// ======================================================================

		// ---------------------------------------------------------- anında kazan --
		public static void InstantWin()
		{
			if (!GameAccess.HasGameController) return;
			GameAccess.SetInt(GameAccess.Gc, new[] { "exitsReached" }, 3);
			GameAccess.InvokeGc(new[] { "ExitReached" });
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Instant win triggered!", "Anında kazanç tetiklendi!"));
		}

		// ---------------------------------------------------------- no pause --
		public static bool NoPauseActive { get; private set; }

		public static void ToggleNoPause()
		{
			NoPauseActive = !NoPauseActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("No pause: ", "Duraklatma yok: ") + L.OnOff(NoPauseActive));
		}

		public static void ApplyNoPause()
		{
			if (!NoPauseActive || !GameAccess.HasGameController) return;
			GameAccess.SetBool(GameAccess.Gc, new[] { "gamePaused", "mouseLocked" }, false);
			GameAccess.InvokeGc(new[] { "UnpauseGame" });
			// Pause menusunu gizle
			SetObjectActive(GameAccess.Gc, "pauseMenu", false);
			Time.timeScale = SlowMoActive ? SlowMoScale : 1f;
		}

		// ---------------------------------------------------------- mute audio --
		public static bool MuteAudioActive { get; private set; }
		private static readonly List<AudioSource> _mutedSources = new List<AudioSource>();

		public static void ToggleMuteAudio()
		{
			MuteAudioActive = !MuteAudioActive;
			if (MuteAudioActive)
			{
				_mutedSources.Clear();
				foreach (var src in UnityEngine.Object.FindObjectsOfType<AudioSource>())
				{
					if (src == null || !src.enabled) continue;
					_mutedSources.Add(src);
					src.mute = true;
				}
			}
			else
			{
				foreach (var src in _mutedSources)
					if (src != null) src.mute = false;
				_mutedSources.Clear();
			}
			// Oyunun muzik kaynaklarini da kapat
			if (GameAccess.HasGameController)
				foreach (var name in new[] { "chaseMusic", "schoolMusic", "learnMusic", "audioDevice" })
					SetObjectActive(GameAccess.Gc, name, !MuteAudioActive);
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Mute audio: ", "Ses kapat: ") + L.OnOff(MuteAudioActive) +
				" (" + _mutedSources.Count + ")");
		}

		// ---------------------------------------------------------- hide HUD --
		public static bool HideHudActive { get; private set; }

		public static void ToggleHideHud()
		{
			HideHudActive = !HideHudActive;
			if (GameAccess.HasPlayer)
				foreach (var name in new[] { "hud", "mobile1", "mobile2" })
					SetObjectActive(GameAccess.Player, name, !HideHudActive);
			if (GameAccess.HasGameController)
				SetObjectActive(GameAccess.Gc, "reticle", !HideHudActive);
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Hide HUD: ", "HUD gizle: ") + L.OnOff(HideHudActive));
		}

		// ---------------------------------------------------------- free cursor --
		public static bool FreeCursorActive { get; private set; }

		public static void ToggleFreeCursor()
		{
			FreeCursorActive = !FreeCursorActive;
			Cursor.lockState = FreeCursorActive ? CursorLockMode.None : CursorLockMode.Locked;
			Cursor.visible = FreeCursorActive;
			if (GameAccess.HasGameController)
			{
				GameAccess.SetBool(GameAccess.Gc, new[] { "mouseLocked" }, !FreeCursorActive);
				GameAccess.InvokeGc(new[] { FreeCursorActive ? "UnlockMouse" : "LockMouse" });
			}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Free cursor: ", "Serbest imleç: ") + L.OnOff(FreeCursorActive));
		}

		// ---------------------------------------------------------- fast forward --
		public static bool FastForwardActive { get; private set; }
		public static float FastForwardScale = 2.5f;

		public static void ToggleFastForward()
		{
			FastForwardActive = !FastForwardActive;
			if (FastForwardActive && SlowMoActive) ToggleSlowMo(); // cakismasin
			Time.timeScale = FastForwardActive ? FastForwardScale : 1f;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Fast forward: ", "Hızlı ileri: ") + L.OnOff(FastForwardActive) +
				(FastForwardActive ? " x" + FastForwardScale.ToString("0.0") : ""));
		}

		public static void SetFastForwardScale(float v)
		{
			FastForwardScale = Mathf.Clamp(v, 1.1f, 8f);
			if (FastForwardActive) Time.timeScale = FastForwardScale;
		}

		// ---------------------------------------------------------- notebook respawn --
		public static bool NotebookRespawnActive { get; private set; }

		public static void ToggleNotebookRespawn()
		{
			NotebookRespawnActive = !NotebookRespawnActive;
			Type t = AccessTools.TypeByName("NotebookScript");
			if (t != null)
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
				{
					var mb = obj as MonoBehaviour;
					if (mb != null) SetFloatField(mb, "respawnTime", 0f);
				}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Notebook respawn (instant): ", "Notebook yeniden doğma (anında): ") + L.OnOff(NotebookRespawnActive));
		}

		public static void ApplyNotebookRespawn()
		{
			if (!NotebookRespawnActive) return;
			Type t = AccessTools.TypeByName("NotebookScript");
			if (t == null) return;
			foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
			{
				var mb = obj as MonoBehaviour;
				if (mb != null)
				{
					SetFloatField(mb, "respawnTime", 0f);
					SetBoolField(mb, "up", true);
				}
			}
		}

		// ---------------------------------------------------------- no bully --
		public static bool NoBullyActive { get; private set; }

		public static void ToggleNoBully()
		{
			NoBullyActive = !NoBullyActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("No bully: ", "Zorba yok: ") + L.OnOff(NoBullyActive));
		}

		public static void ApplyNoBully()
		{
			if (!NoBullyActive) return;
			Type t = AccessTools.TypeByName("BullyScript");
			if (t == null) return;
			foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
			{
				var mb = obj as MonoBehaviour;
				if (mb == null) continue;
				SetBoolField(mb, "active", false);
				SetBoolField(mb, "spoken", true);
				SetFloatField(mb, "activeTime", 0f);
			}
		}

		// ---------------------------------------------------------- slow first prize --
		public static bool SlowPrizeActive { get; private set; }

		public static void ToggleSlowPrize()
		{
			SlowPrizeActive = !SlowPrizeActive;
			Type t = AccessTools.TypeByName("FirstPrizeScript");
			if (t != null)
				foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
				{
					var mb = obj as MonoBehaviour;
					if (mb == null) continue;
					SetFloatField(mb, "speed", SlowPrizeActive ? 0f : 8f);
					SetFloatField(mb, "runSpeed", SlowPrizeActive ? 0f : 12f);
					var agent = AccessTools.Field(t, "agent")?.GetValue(mb) as NavMeshAgent;
					if (agent != null) agent.speed = SlowPrizeActive ? 0f : 8f;
				}
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Slow first prize: ", "Yavaş ödül: ") + L.OnOff(SlowPrizeActive));
		}

		// ---------------------------------------------------------- skip learning --
		public static void SkipLearning()
		{
			if (!GameAccess.HasGameController) return;
			bool was = GameAccess.GetBool(GameAccess.Gc, new[] { "learningActive" });
			GameAccess.SetBool(GameAccess.Gc, new[] { "learningActive" }, false);
			GameAccess.InvokeGc(new[] { "DeactivateLearningGame" });
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Learning game skipped", "Öğrenme oyunu atlandı") + (was ? " ✓" : ""));
		}

		// ---------------------------------------------------------- Baldi freeze timer --
		public static bool FreezeBaldiTimerActive { get; private set; }

		public static void ToggleFreezeBaldiTimer()
		{
			FreezeBaldiTimerActive = !FreezeBaldiTimerActive;
			BaldiInfiniteBsodaPlugin.LogBoth(L.C("Freeze Baldi timer: ", "Baldi sayacı durdur: ") + L.OnOff(FreezeBaldiTimerActive));
		}

		public static void ApplyFreezeBaldiTimer()
		{
			if (!FreezeBaldiTimerActive) return;
			Type t = AccessTools.TypeByName("BaldiScript");
			if (t == null) return;
			foreach (object obj in UnityEngine.Object.FindObjectsOfType(t))
			{
				var mb = obj as MonoBehaviour;
				if (mb == null) continue;
				SetFloatField(mb, "timeToMove", 99999f);
				SetFloatField(mb, "baldiWait", 99999f);
				SetFloatField(mb, "baldiSpeedScale", 0f);
			}
		}

		/// <summary>Sahne değiştiğinde cache'leri temizle (yeni NPC/Player örnekleri için).</summary>
		public static void OnSceneChanged()
		{
			_speedBackup.Clear();
			_frozenNpcs.Clear();
			_frozenSpeeds.Clear();
			_espRenderers.Clear();
			_hiddenEnemies.Clear();
			Time.timeScale = SlowMoActive ? SlowMoScale : 1f;
			if (HighJumpActive && !float.IsNaN(_origGravityY))
				Physics.gravity = new Vector3(0f, _origGravityY / JumpMultiplier, 0f);
		}

		/// <summary>Tüm hileleri kapat (menü kapanırken/oyundan çıkarken güvenli temizlik).</summary>
		public static void DeactivateAll()
		{
			if (SpeedActive) ToggleSpeed();
			if (SlowMoActive) ToggleSlowMo();
			if (ItemsActive) ToggleItems();
			if (NpcFreezeActive) ToggleNpcFreeze();
			if (NoJumpscareActive) ToggleNoJumpscare();
			if (NoclipActive) ToggleNoclip();
			if (WallhackActive) ToggleWallhack();
			if (CalmBaldiActive) ToggleCalmBaldi();
			if (HighJumpActive) ToggleHighJump();
			if (FlyActive) ToggleFly();
			if (EnemiesHidden) ToggleEnemiesHidden();
			if (AutoNotebooksActive) ToggleAutoNotebooks();
			if (DebugModeActive) ToggleDebugMode();
			if (EndlessModeActive) ToggleEndlessMode();
			if (JailbreakActive) ToggleJailbreak();
			if (NoDetentionActive) ToggleNoDetention();
			if (PlaytimeSkipActive) TogglePlaytimeSkip();
			if (BootsActive) ToggleBoots();
			if (BlackSkyActive) ToggleBlackSky();
			if (AlarmControlActive) ToggleAlarmControl();
			if (NoPauseActive) ToggleNoPause();
			if (MuteAudioActive) ToggleMuteAudio();
			if (HideHudActive) ToggleHideHud();
			if (FreeCursorActive) ToggleFreeCursor();
			if (FastForwardActive) ToggleFastForward();
			if (NotebookRespawnActive) ToggleNotebookRespawn();
			if (NoBullyActive) ToggleNoBully();
			if (SlowPrizeActive) ToggleSlowPrize();
			if (FreezeBaldiTimerActive) ToggleFreezeBaldiTimer();
			if (!float.IsNaN(_origGravityY)) Physics.gravity = new Vector3(0f, _origGravityY, 0f);
			Time.timeScale = 1f;
		}
	}
}
