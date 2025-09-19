using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using Verse;

namespace FishEggs
{
    /// <summary>
    /// Utility class for managing fish and fish eggs
    /// </summary>
    public static class FishEggUtility
    {
        private static List<ThingDef> cachedFishDefs;
        private static Dictionary<ThingDef, WaterType> fishWaterTypes;

        /// <summary>
        /// Get all fish ThingDefs in the game using reflection
        /// </summary>
        public static List<ThingDef> GetAllFishDefs()
        {
            if (cachedFishDefs == null)
            {
                cachedFishDefs = new List<ThingDef>();

                // Find all ThingDefs that have "Fish" in their thingCategories
                foreach (var thingDef in DefDatabase<ThingDef>.AllDefs)
                {
                    if (thingDef.thingCategories?.Contains(ThingCategoryDefOf.Fish) == true)
                    {
                        // Exclude processed food items that can't reproduce
                        if (IsProcessedFood(thingDef))
                        {
                            continue;
                        }

                        cachedFishDefs.Add(thingDef);
                    }
                }

                Log.Message($"[FishEggs] Found {cachedFishDefs.Count} fish types: {string.Join(", ", cachedFishDefs.Select(f => f.defName))}");
            }

            return cachedFishDefs;
        }

        /// <summary>
        /// Check if a fish ThingDef is actually a processed food item that can't reproduce
        /// </summary>
        private static bool IsProcessedFood(ThingDef fishDef)
        {
            // Check for common processed food indicators
            var defName = fishDef.defName.ToLower();
            var label = fishDef.label?.ToLower() ?? "";

            // Exclude canned, cooked, or processed foods
            if (defName.Contains("canned") || label.Contains("canned") ||
                defName.Contains("cooked") || label.Contains("cooked") ||
                defName.Contains("surimi") || label.Contains("surimi") ||
                defName.Contains("dried") || label.Contains("dried") ||
                defName.Contains("smoked") || label.Contains("smoked") ||
                defName.Contains("salted") || label.Contains("salted"))
            {
                return true;
            }

            // Check if it has cooking recipes (indicating it's meant for consumption)
            if (fishDef.ingestible != null && fishDef.ingestible.preferability == FoodPreferability.RawTasty)
            {
                // This might be a raw fish, allow it
                return false;
            }

            // Check if it's already cooked food
            if (fishDef.ingestible != null &&
                (fishDef.ingestible.preferability == FoodPreferability.MealFine ||
                 fishDef.ingestible.preferability == FoodPreferability.MealAwful ||
                 fishDef.ingestible.preferability == FoodPreferability.MealSimple ||
                 fishDef.ingestible.preferability == FoodPreferability.MealLavish))
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Determine the water type for a fish based on biome definitions
        /// </summary>
        public static WaterType GetFishWaterType(ThingDef fishDef)
        {
            if (fishWaterTypes == null)
            {
                AnalyzeFishWaterTypes();
            }

            return fishWaterTypes.TryGetValue(fishDef, out WaterType waterType)
                ? waterType
                : FishEggsMod.Settings.defaultWaterTypeForUntagged;
        }

        /// <summary>
        /// Analyze all biome definitions to determine fish water type preferences
        /// </summary>
        private static void AnalyzeFishWaterTypes()
        {
            fishWaterTypes = new Dictionary<ThingDef, WaterType>();

            foreach (var biome in DefDatabase<BiomeDef>.AllDefs)
            {
                if (biome.fishTypes == null) continue;

                // Check freshwater fish
                if (biome.fishTypes.freshwater_Common != null)
                {
                    foreach (var fishChance in biome.fishTypes.freshwater_Common)
                    {
                        if (!fishWaterTypes.ContainsKey(fishChance.fishDef))
                        {
                            fishWaterTypes[fishChance.fishDef] = WaterType.FreshWater;
                        }
                    }
                }

                if (biome.fishTypes.freshwater_Uncommon != null)
                {
                    foreach (var fishChance in biome.fishTypes.freshwater_Uncommon)
                    {
                        if (!fishWaterTypes.ContainsKey(fishChance.fishDef))
                        {
                            fishWaterTypes[fishChance.fishDef] = WaterType.FreshWater;
                        }
                    }
                }

                // Check saltwater fish
                if (biome.fishTypes.saltwater_Common != null)
                {
                    foreach (var fishChance in biome.fishTypes.saltwater_Common)
                    {
                        // Only set to saltwater if not already marked as freshwater (some fish like salmon are both)
                        if (!fishWaterTypes.ContainsKey(fishChance.fishDef))
                        {
                            fishWaterTypes[fishChance.fishDef] = WaterType.SaltWater;
                        }
                    }
                }

                if (biome.fishTypes.saltwater_Uncommon != null)
                {
                    foreach (var fishChance in biome.fishTypes.saltwater_Uncommon)
                    {
                        if (!fishWaterTypes.ContainsKey(fishChance.fishDef))
                        {
                            fishWaterTypes[fishChance.fishDef] = WaterType.SaltWater;
                        }
                    }
                }
            }

            Log.Message($"[FishEggs] Analyzed water types for {fishWaterTypes.Count} fish types");
        }

        // ===========================
        // NEW: cell-accurate water detection
        // ===========================

        /// <summary>
        /// Robust water-type detection for the EXACT cell being seeded.
        /// Order:
        /// 1) Explicit terrain tags (FreshWater / SaltWater) if present
        /// 2) Ask VFE's waterBodyTracker for this cell (private waterBodyType via reflection)
        /// 3) Vanilla heuristic: any WaterOcean* terrain is salt water
        /// 4) Fallback to the mod setting
        /// </summary>
        public static WaterType GetTerrainWaterTypeAtCell(Map map, IntVec3 cell)
        {
            var terrain = cell.GetTerrain(map);

            // 1) Tags on terrain (if some mod adds them)
            if (terrain?.tags?.Contains("FreshWater") == true)
                return WaterType.FreshWater;
            if (terrain?.tags?.Contains("SaltWater") == true)
                return WaterType.SaltWater;

            // 2) Ask waterBodyTracker for THIS cell
            try
            {
                var waterBody = map?.waterBodyTracker?.WaterBodyAt(cell);
                if (waterBody != null)
                {
                    var f = typeof(WaterBody).GetField("waterBodyType",
                        BindingFlags.NonPublic | BindingFlags.Instance);
                    var t = f?.GetValue(waterBody)?.ToString();
                    if (t == "Freshwater") return WaterType.FreshWater;
                    if (t == "Saltwater") return WaterType.SaltWater;
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[FishEggs] Error determining water type at {cell}: {ex.Message}");
            }

            // 3) Vanilla heuristic: ocean terrains are salt water
            var dn = terrain?.defName ?? string.Empty;
            if (dn.StartsWith("WaterOcean", StringComparison.OrdinalIgnoreCase))
                return WaterType.SaltWater;

            // 4) Last resort
            return FishEggsMod.Settings.defaultWaterTypeForUntagged;
        }

        /// <summary>
        /// LEGACY: Get the water type of a terrain (kept for compatibility).
        /// NOTE: This is less accurate on mixed maps; callers should prefer GetTerrainWaterTypeAtCell.
        /// </summary>
        public static WaterType GetTerrainWaterType(TerrainDef terrain)
        {
            // Keep old behavior but bias toward sane defaults:
            if (terrain.tags?.Contains("FreshWater") == true) return WaterType.FreshWater;
            if (terrain.tags?.Contains("SaltWater") == true) return WaterType.SaltWater;

            try
            {
                var map = Find.CurrentMap;
                if (map?.waterBodyTracker != null)
                {
                    // Try a couple of representative cells with this terrain, but this is a fallback path.
                    foreach (var cell in map.AllCells.Where(c => c.GetTerrain(map) == terrain).Take(10))
                    {
                        var waterBody = map.waterBodyTracker.WaterBodyAt(cell);
                        if (waterBody != null)
                        {
                            var f = typeof(WaterBody).GetField("waterBodyType",
                                BindingFlags.NonPublic | BindingFlags.Instance);
                            var t = f?.GetValue(waterBody)?.ToString();
                            if (t == "Freshwater") return WaterType.FreshWater;
                            if (t == "Saltwater") return WaterType.SaltWater;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"[FishEggs] Error determining water type for terrain {terrain?.defName}: {ex.Message}");
            }

            // Heuristic for vanilla oceans even when called without a map/cell
            var dn = terrain?.defName ?? string.Empty;
            if (dn.StartsWith("WaterOcean", StringComparison.OrdinalIgnoreCase))
                return WaterType.SaltWater;

            return FishEggsMod.Settings.defaultWaterTypeForUntagged;
        }

        /// <summary>
        /// Check if a cell is valid for seeding with a specific fish
        /// </summary>
        public static bool IsValidSeedingCell(IntVec3 cell, Map map, ThingDef fishDef, out string reason)
        {
            reason = "";

            // Check if cell is in bounds
            if (!cell.InBounds(map))
            {
                reason = "Cell is out of bounds";
                return false;
            }

            // Check if cell has water
            var terrain = cell.GetTerrain(map);
            if (!terrain.HasTag("Water"))
            {
                reason = "This tile does not contain water";
                return false;
            }

            // Check water type compatibility if enforced
            if (FishEggsMod.Settings.enforceWaterType)
            {
                // CHANGED: use cell-accurate detection
                var terrainWaterType = GetTerrainWaterTypeAtCell(map, cell);
                var fishWaterType = GetFishWaterType(fishDef);

                if (terrainWaterType != fishWaterType)
                {
                    string fishTypeStr = fishWaterType == WaterType.FreshWater ? "freshwater" : "saltwater";
                    reason = $"{fishDef.label.CapitalizeFirst()} eggs require {fishTypeStr}";
                    return false;
                }
            }

            return true;
        }
    }
}
