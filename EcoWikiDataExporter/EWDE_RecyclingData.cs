using Eco.Gameplay.Garbage;
using Eco.Gameplay.Systems;
using Eco.Shared.Localization;
using Eco.Shared.Utils;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Eco.Mods.EcoWikiDataExporter
{
    public partial class WikiData
    {
        // Garbage materials, keyed by the names used in Items.json SalvageCost: the item each one is sorted into,
        // the catalyst its sorter needs, and what it becomes when it degrades or is lost
        private static SortedDictionary<string, GarbageMaterialData> GarbageMaterialDataList = new SortedDictionary<string, GarbageMaterialData>();

        public static void ExportGarbageMaterialData()
        {
            foreach (GarbageMaterial material in GarbageMaterial.All)
            {
                Type materialType = material.GetType();
                string MaterialName = materialType.Name.AddSpacesBetweenCapitals();
                if (GarbageMaterialDataList.ContainsKey(MaterialName)) { continue; }

                var catalyst = material.Catalyst;
                Type lossForm = null;
                try { lossForm = GarbageMaterial.LossForm(materialType); } catch (Exception) { }

                GarbageMaterialData garbagematerialdata = new GarbageMaterialData
                {
                    Output = material.OutputItemType != null ? ItemNameOf(material.OutputItemType) : null,
                    Category = material.Category?.Name.AddSpacesBetweenCapitals(),
                    Catalyst = catalyst.HasValue ? ItemNameOf(catalyst.Value.ItemType) : null,
                    UnitsPerCatalyst = catalyst.HasValue ? WikiFloat(catalyst.Value.UnitsPerCatalyst) : null,
                    CatalystSlots = catalyst.HasValue ? catalyst.Value.SlotCount.ToString() : null,
                    DegradedForm = material.DegradedForm?.Name.AddSpacesBetweenCapitals(),
                    LossForm = lossForm?.Name.AddSpacesBetweenCapitals(),
                    IsResidual = material.IsResidual,
                    IsResidualSink = material.IsResidualSink,
                    PollutionPerUnit = WikiFloat(material.PollutionPerUnit)
                };

                GarbageMaterialDataList.Add(MaterialName, garbagematerialdata);
            }

            // writes to json file
            string GarbageMaterialDataListjsonString = JsonConvert.SerializeObject(new { materials = GarbageMaterialDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("GarbageMaterials", GarbageMaterialDataListjsonString);
        }

        // Balance settings of the server (Configs/Balance.eco), e.g. CraftGarbageRatio and the star cost of upgrade modules
        public static void ExportBalanceData()
        {
            Dictionary<string, string> Balance = PublicValues(BalanceConfig.Obj);
            Balance.Remove("Type");

            // writes to json file
            string BalanceDatajsonString = JsonConvert.SerializeObject(new { balance = new SortedDictionary<string, string>(Balance) }, Formatting.Indented);
            WriteDictionaryToJsonFile("Balance", BalanceDatajsonString);
        }
    }
}
