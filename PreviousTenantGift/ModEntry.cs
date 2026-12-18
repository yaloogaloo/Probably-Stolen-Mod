using System;

namespace PreviousTenantGift
{
    public sealed class ModEntry : IMod
    {
        internal const string Id = "previous_tenant_gift";
        private static ModLog log;


        public void Init(ModManifest manifest) => log = new ModLog(manifest);

        public void OnEnable()
        {

            try
            {

                ModHook.OnModItemDirectoryInit += GiftBag.Register;
                ModHook.OnPlaceInventorInventoryItemEarly += GiftBag.Stock;
                ModHook.OnHandlingNightlyServicesEarly += GiftBag.Stage;
                ModHook.OnNewGameStarted += GiftDelivery.Bind;
                ModHook.OnGenerateCustomerVeryLate += GiftDelivery.Schedule;
                ModHook.OnGameLoadedLate += GiftDelivery.ResetVisit;
                ModHook.OnGameLoadedLate += GiftLedger.Recover;
                GiftDelivery.RefreshPerk();
                log.Log("Initialized");
            }
            catch
            {
                OnDisable();
                throw;
            }
        }

        public void OnDisable()
        {
            ModHook.OnModItemDirectoryInit -= GiftBag.Register;
            ModHook.OnPlaceInventorInventoryItemEarly -= GiftBag.Stock;
            ModHook.OnHandlingNightlyServicesEarly -= GiftBag.Stage;
            ModHook.OnNewGameStarted -= GiftDelivery.Bind;
            ModHook.OnGenerateCustomerVeryLate -= GiftDelivery.Schedule;
            ModHook.OnGameLoadedLate -= GiftDelivery.ResetVisit;
            ModHook.OnGameLoadedLate -= GiftLedger.Recover;
            ModHelper.RemoveStartingPerks(Id);

        }

        internal static string Local(string chinese, string english) =>
            LocHelper.GetCurrentLocaleCode()?.StartsWith("zh", StringComparison.OrdinalIgnoreCase) == true
                ? chinese : english;

        internal static void Warn(string message) => log.Log(message);
    }
}
