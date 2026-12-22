namespace DeepSpaceTCG.ExpansionStub
{
    /// <summary>
    /// Minimal reusable IMod stub for Deep Space TCG data-only expansion mods.
    /// Zero Harmony, zero System.IO / network calls, zero external dependencies.
    /// Copy this DLL verbatim into any expansion mod folder (SV10, SV9, SV11, etc.).
    /// </summary>
    public sealed class ExpansionStubMod : IMod
    {
        public string ModId { get; private set; }

        public void Init(ModManifest manifest)
        {
            ModId = manifest != null ? manifest.ID : string.Empty;
        }

        public void OnEnable()
        {
        }

        public void OnDisable()
        {
        }
    }
}
