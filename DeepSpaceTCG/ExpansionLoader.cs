using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace DeepSpaceTCG
{
    public static class ExpansionLoader
    {
        private static readonly HashSet<string> registeredMods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Optional static registration entry for expansion stub DLLs.
        /// Uses ModHelper safe reads only (no System.IO / File.Exists).
        /// </summary>
        public static void RegisterExpansionMod(string modId)
        {
            if (Expansion.Token(modId) && !string.Equals(modId, "deep_space_tcg", StringComparison.OrdinalIgnoreCase))
                registeredMods.Add(modId);
        }

        internal static IEnumerable<string> RegisteredMods => registeredMods;
    }

    public sealed partial class Entry
    {
        readonly Dictionary<string, Expansion> expansions = new Dictionary<string, Expansion>();

        void LoadExpansions(string slots)
        {
            var loadedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void TryLoad(string source, string origin, Func<string, string> read, Func<string, byte[]> image, Func<string, byte[]> maskReader)
            {
                if (!Expansion.Token(source) || string.Equals(source, id, StringComparison.OrdinalIgnoreCase))
                    return;
                if (loadedIds.Contains(source))
                {
                    log.Log($"TCG expansion {source} [{origin}] skipped: shadowed by higher-priority source");
                    return;
                }
                try
                {
                    var meta = read("pack_meta.json");
                    if (string.IsNullOrWhiteSpace(meta)) return;
                    var e = Expansion.Parse(source, meta, read, image, slots, pool, s => log.Warning(source + ": " + s));
                    if (e == null) return;
                    if (art.Expansions.ContainsKey(e.Skin) || catalog.ContainsKey(e.Pack) || expansions.ContainsKey(e.Pack))
                    {
                        loadedIds.Add(source);
                        log.Log($"TCG expansion {source} [{origin}] skipped: duplicate skin or pack");
                        return;
                    }
                    pool.Merge(e.Pool);
                    expansions.Add(e.Pack, e);
                    art.Expansions.Add(e.Skin, e);
                    catalog.Add(e.Pack, null);
                    loadedIds.Add(source);
                    PtcgFoil.RegisterMaskReader(e.Id, maskReader);
                    LocalizationManager.MergeExpansion(e, s => log.Warning(s));
                    LocalizationManager.MergeExpansionNpcs(e, s => log.Warning(s));
                    log.Log($"TCG expansion {source} [{origin}]: {e.Pool.Count} cards");
                }
                catch (Exception ex) { log.Warning($"TCG expansion {source} [{origin}] skipped: {ex.Message}"); }
            }

            bool SafeSubPath(string sub) => !string.IsNullOrWhiteSpace(sub)
                && !sub.Contains("..") && !sub.Contains(":") && !sub.Contains("\\")
                && !sub.StartsWith("/", StringComparison.Ordinal);

            void TryLoadPackCollection(string containerId, string origin, Func<string, bool> exists, Func<string, string> readText, Func<string, byte[]> readBytes)
            {
                try { LoadCollection(containerId, origin, exists, readText, readBytes); }
                catch (Exception ex) { log.Warning($"TCG expansion {containerId} [{origin}] skipped: {ex.Message}"); }
            }

            void LoadCollection(string containerId, string origin, Func<string, bool> exists, Func<string, string> readText, Func<string, byte[]> readBytes)
            {
                if (exists("packs.json"))
                {
                    try
                    {
                        var idx = JObject.Parse(readText("packs.json"));
                        var arr = idx["packs"] as JArray;
                        if (arr != null)
                        {
                            foreach (var tok in arr)
                            {
                                var sub = tok?.ToString()?.Trim().Trim('/');
                                if (!SafeSubPath(sub)) continue;
                                try
                                {
                                    var prefix = sub + "/";
                                    if (!exists(prefix + "pack_meta.json")) continue;
                                    var metaText = readText(prefix + "pack_meta.json");
                                    if (string.IsNullOrWhiteSpace(metaText)) continue;
                                    var packId = (string)JObject.Parse(metaText)["id"];
                                    TryLoad(packId, origin + ":" + containerId,
                                        p => exists(prefix + p) ? readText(prefix + p) : null,
                                        p => exists(prefix + p) ? readBytes(prefix + p) : null,
                                        p => exists(prefix + p) ? readBytes(prefix + p) : null);
                                }
                                catch (Exception ex) { log.Warning($"TCG expansion {containerId}/{sub} skipped: {ex.Message}"); }
                            }
                            return;
                        }
                    }
                    catch (Exception ex) { log.Warning($"TCG expansion index {containerId} [{origin}] invalid: {ex.Message}"); }
                }
                if (exists("pack_meta.json"))
                {
                    TryLoad(containerId, origin,
                        p => exists(p) ? readText(p) : null,
                        p => exists(p) ? readBytes(p) : null,
                        p => exists(p) ? readBytes(p) : null);
                }
            }

            // Priority 1: ModData local debug overrides (ModData/deep_space_tcg/Expansions/<id>/)
            try
            {
                var modDataRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in ModHelper.ListModDataFiles(id))
                {
                    var parts = file.Replace('\\', '/').Split('/');
                    if (parts.Length >= 3 && parts[0] == "Expansions" && Expansion.Token(parts[1])
                        && (parts[2] == "pack_meta.json" || parts[2] == "packs.json"))
                        modDataRoots.Add(parts[1]);
                }
                foreach (var folder in modDataRoots)
                {
                    var root = "Expansions/" + folder + "/";
                    TryLoadPackCollection(folder, "ModData",
                        p => ModHelper.ModDataFileExists(id, root + p),
                        p => ModHelper.ReadModDataFileText(id, root + p),
                        p => ModHelper.ReadModDataFileBytes(id, root + p));
                }
            }
            catch (Exception ex) { log.Warning("TCG ModData: " + ex.Message); }

            // Priority 2 & 3: Enabled Mods (Local Mods\ first, then Steam Workshop)
            void ScanMods(ModSource targetSource, string origin)
            {
                if (ModLoader.Mods == null) return;
                foreach (var mod in ModLoader.Mods)
                {
                    var source = mod?.Manifest?.ID;
                    if (mod == null || !mod.IsEnabled || source == null || source == id
                        || !string.IsNullOrEmpty(mod.LoadError) || mod.Source != targetSource)
                        continue;
                    TryLoadPackCollection(source, origin,
                        p => ModHelper.ModFileExists(source, p),
                        p => ModHelper.ReadModFileText(source, p),
                        p => ModHelper.ReadModFileBytes(source, p));
                }
            }

            ScanMods(ModSource.Local, "LocalMod");
            ScanMods(ModSource.Workshop, "Workshop");

            // Fallback: explicitly registered expansion mod IDs via ExpansionLoader.RegisterExpansionMod
            foreach (var regId in ExpansionLoader.RegisteredMods)
            {
                if (!ModHelper.IsModRunning(regId)) continue;
                TryLoadPackCollection(regId, "Registered",
                    p => ModHelper.ModFileExists(regId, p),
                    p => ModHelper.ReadModFileText(regId, p),
                    p => ModHelper.ReadModFileBytes(regId, p));
            }
        }
    }
}
