using System.Collections.Generic;
using System.Threading;
using BepInEx;
using BepInEx.Logging;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Workshop;
using Steamworks;

namespace NOLiveryDownloader;

[BepInPlugin("NOLiveryDownloader", "NOLiveryDownloader", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
	public new static ManualLogSource Logger;
	public static Plugin Instance { get; private set; }
	
	private void Awake()
	{
		Instance = this;
		Logger = base.Logger;
		Harmony harmony = new Harmony("NOLiveryDownloader");
		harmony.PatchAll();
		Logger.LogInfo("NOLiveryDownloader plugin loaded");
	}
}

[HarmonyPatch]
public static class Patches
{
	private static HashSet<ulong> ActiveDownloads = new HashSet<ulong>();
	
	[HarmonyPostfix]
	[HarmonyPatch(typeof(LiveryBehaviour), nameof(LiveryBehaviour.Load))]
	private static void Load_Postfix(LiveryBehaviour __instance, LiveryKey key, LiveryKey? fallback, CancellationToken cancel)
	{
		Plugin.Logger.LogInfo($"Attempting to load livery: {key}");
		if (key.Type == LiveryKey.KeyType.Workshop && !IsSubscribed(key) &&ActiveDownloads.Add(key.Id))
		{
			DownloadLivery(__instance, key, fallback, cancel).Forget();
		}
	}

	private static bool IsSubscribed(LiveryKey key)
	{
		return SteamWorkshop.TryGetInstallFolder(key.WorkshopId, out _);
	}

	private static async UniTaskVoid DownloadLivery(LiveryBehaviour behaviour, LiveryKey key, LiveryKey? fallback, CancellationToken cancel)
	{
		ulong id = key.Id;

		Plugin.Logger.LogInfo($"Downloading missing livery: {id}");

		bool downloadStarted = SteamUGC.DownloadItem(new PublishedFileId_t(id), true);

		if (!downloadStarted)
		{
			Plugin.Logger.LogError($"Failed to download missing livery: {id}");
			return;
		}
		
		bool downloadComplete = await WaitForDownload(id, cancel);

		if (downloadComplete && !cancel.IsCancellationRequested)
		{
			Plugin.Logger.LogInfo($"Downloaded livery: {id}");

			Plugin.Logger.LogInfo($"Loading missing livery: {key}");
			UniTask loadTask = behaviour.Load(key, fallback, cancel);
			await loadTask;
		}
	}

	private static async UniTask<bool> WaitForDownload(ulong id, CancellationToken cancel)
	{
		var steamId = new PublishedFileId_t(id);

		while (!cancel.IsCancellationRequested)
		{
			uint state = SteamUGC.GetItemState(steamId);

			if ((state & (uint)EItemState.k_EItemStateInstalled) != 0)
			{
				return true;
			}

			if ((state & (uint)Steamworks.EItemState.k_EItemStateNeedsUpdate) == 0 &&
			    (state & (uint)Steamworks.EItemState.k_EItemStateDownloading) == 0 &&
			    (state & (uint)Steamworks.EItemState.k_EItemStateSubscribed) == 0)
			{
				
			}
			await UniTask.DelayFrame(30, PlayerLoopTiming.Update, cancel);
		}
		
		return false;
	}
}