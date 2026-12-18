using System;
using UnityEngine;

namespace SharedStorageChest;

public sealed class ModEntry : IMod
{
    internal const string Id = "shared_storage_chest";
    internal const string ReceiptKey = "purchase";
    internal const string DeedKey = "deed";
    internal const string TransactionKey = "transaction";
    internal const string LocalOnlyKey = "local-only-session";
    internal const string SnapshotKey = "snapshot";
    internal const string HistoryConflictKey = "history-conflict";
    internal const string NativeItemsKey = "native-items";
    internal const string HistoryRevisionKey = "history-revision";
    internal const string VerifiedTransferKey = "verified-transfer";
    internal static ModLog Log;

    public void Init(ModManifest manifest) => Log = new ModLog(manifest);

    public void OnEnable()
    {
        ModHook.OnPlaceInventorInventoryItemEarly += DoctorStock.Stock;
        ModHook.OnModAssetsLoaded += SharedChestItem.LoadIcon;
        ModHook.OnNewGameStarted += SharedInventory.NewGame;
        ModHook.OnGameLoadedEarly += SharedInventory.LoadEarly;
        ModHook.OnGameLoadedLate += SharedInventory.LoadLate;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += SharedInventory.SceneLoaded;
        Application.quitting += SharedInventory.EndSession;
        Log.Log("Enabled v0.4.1");
    }

    public void OnDisable()
    {
        ModHook.OnPlaceInventorInventoryItemEarly -= DoctorStock.Stock;
        ModHook.OnModAssetsLoaded -= SharedChestItem.LoadIcon;
        ModHook.OnNewGameStarted -= SharedInventory.NewGame;
        ModHook.OnGameLoadedEarly -= SharedInventory.LoadEarly;
        ModHook.OnGameLoadedLate -= SharedInventory.LoadLate;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= SharedInventory.SceneLoaded;
        Application.quitting -= SharedInventory.EndSession;
        SharedInventory.EndSession();
        SharedChestItem.ClearIcon();
        SharedInventory.Reset();
    }

    internal static string Get(PlayerStore store, string key) =>
        store?.modData != null && store == PlayerStore.Instance ? ModHelper.GetModData(Id, key, "") : "";

    internal static void Set(PlayerStore store, string key, string value)
    {
        if (store != PlayerStore.Instance) return;
        if (string.IsNullOrEmpty(value)) ModHelper.RemoveModData(Id, key);
        else ModHelper.SetModData(Id, key, value);
    }

    internal static bool Chinese => LocHelper.GetCurrentLocaleCode()?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true;

    internal static void Report(string message)
    {
        // A diagnostic failure must not escape into a native save/load hook.
        try { Log?.Warning(message); }
        catch (Exception) { }
    }
}
