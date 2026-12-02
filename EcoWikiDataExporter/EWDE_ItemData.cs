using Eco.Core.Controller;
using Eco.Core.Plugins;
using Eco.Core.Plugins.Interfaces;
using Eco.Core.Utils;
using Eco.Gameplay.Blocks;
using Eco.Gameplay.Components;
using Eco.Gameplay.Components.Auth;
using Eco.Gameplay.Components.Storage;
using Eco.Gameplay.Components.Store;
using Eco.Gameplay.Garbage;
using Eco.Gameplay.Housing;
using Eco.Gameplay.Housing.PropertyValues;
using Eco.Gameplay.Items;
using Eco.Gameplay.Items.Recipes;
using Eco.Gameplay.Modules;
using Eco.Gameplay.Objects;
using Eco.Gameplay.Occupancy;
using Eco.Gameplay.Pipes;
using Eco.Gameplay.Pipes.Gases;
using Eco.Gameplay.Pipes.LiquidComponents;
using Eco.Gameplay.Players;
using Eco.Gameplay.Property;
using Eco.Gameplay.Rooms;
using Eco.Gameplay.Settlements.Components;
using Eco.Gameplay.Systems;
using Eco.Gameplay.Systems.EcoMarketplace;
using Eco.Gameplay.Systems.Messaging.Chat;
using Eco.Gameplay.Systems.Messaging.Chat.Commands;
using Eco.Mods.TechTree;
using Eco.Shared;
using Eco.Shared.Icons;
using Eco.Shared.IoC;
using Eco.Shared.Localization;
using Eco.Shared.Logging;
using Eco.Shared.Math;
using Eco.Shared.Networking;
using Eco.Shared.Services;
using Eco.Shared.StrangeCloudShared;
using Eco.Shared.Utils;
using Eco.Simulation.Agents;
using Eco.World.Blocks;
using Newtonsoft.Json;
using StrangeCloud.Service.Client;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using static Eco.Core.Controller.ControllerNotificationStats;
using static Eco.Mods.EcoWikiDataExporter.WikiData;
using static Eco.Simulation.Types.PlantSpecies;

namespace Eco.Mods.EcoWikiDataExporter
{
	public partial class WikiData
	{

		// dictionary of items and their stats
        private static SortedDictionary<string, ItemData> ItemDataList = new SortedDictionary<string, ItemData>();
        private static SortedDictionary<string, FoodData> FoodDataList = new SortedDictionary<string, FoodData>();
        private static SortedDictionary<string, FertilizerData> FertilizerDataList = new SortedDictionary<string, FertilizerData>();
		private static SortedDictionary<string, ClothingData> ClothingDataList = new SortedDictionary<string, ClothingData>();
        private static SortedDictionary<string, WorldObjectData> WorldObjectDataList = new SortedDictionary<string, WorldObjectData>();
        private static SortedDictionary<string, ToolData> ToolDataList = new SortedDictionary<string, ToolData>();
        private static SortedDictionary<string, FuelData> FuelDataList = new SortedDictionary<string, FuelData>();
        private static SortedDictionary<string, SeedData> SeedDataList = new SortedDictionary<string, SeedData>();
        private static SortedDictionary<string, MinableBlockData> MinableBlockDataList = new SortedDictionary<string, MinableBlockData>();
        private static SortedDictionary<string, VehicleModuleData> VehicleModuleDataList = new SortedDictionary<string, VehicleModuleData>();

        // Storage parameters: slots, restriction class names, fixed stack limit, stack multiplier and weight limit (grams)
        public static void StorageParameters(Inventory StorageInventory, Dictionary<string, string> Parameters)
        {
            Parameters["StorageSlots"] = StorageInventory.Stacks.Count().ToString();

            var Restrictions = StorageInventory.Restrictions.Select(r => r.GetType().Name).Distinct().ToList();
            if (Restrictions.Count > 0) { Parameters["StorageRestrictions"] = string.Join(",", Restrictions); }

            // a fixed limit per slot (StackLimitRestriction itself; the classes derived from it compute the limit per item)
            var StackLimit = StorageInventory.Restrictions.FirstOrDefault(r => r.GetType() == typeof(StackLimitRestriction)) as StackLimitRestriction;
            if (StackLimit != null && StackLimit.MaxItems > 0) { Parameters["StorageStackLimit"] = StackLimit.MaxItems.ToString(); }

            // larger stacks than usual (food storages, silos, wall chests)
            if (StorageInventory.StackMultiplier != 1f) { Parameters["StorageStackMultiplier"] = WikiFloat(StorageInventory.StackMultiplier); }

            // most weight the storage carries, in grams (vehicles, truck flatbeds): WeightComponent.MaxWeight. WeightRestriction
            // keeps its WeightComponent in a non-public field (weightComponent), read by reflection: check it if the game changes.
            var Weight = StorageInventory.Restrictions.OfType<WeightRestriction>().FirstOrDefault();
            if (Weight != null)
            {
                var WeightField = typeof(WeightRestriction).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .FirstOrDefault(f => f.FieldType == typeof(WeightComponent));
                if (WeightField?.GetValue(Weight) is WeightComponent WeightLimit) { Parameters["StorageMaxWeight"] = WeightLimit.MaxWeight.ToString(); }
            }
        }

        public static void ExportItemData()
		{
            WorldObjectInitializer objectInitializer = new WorldObjectInitializer();

			string ItemName;
			foreach (Item item in Item.AllItemsIncludingHidden)
			{
				ItemName = item.DisplayName.NotTranslated;
                
                if (!ItemDataList.ContainsKey(ItemName) && (ItemName != "Chat Log") && (item.Group != "Skills") && (item.Group != "Talents") && (item.Group != "Actionbar Items"))
				{
                    int Tier = 0;
                    List<int> WorldObjectComponentsList = [];

                    #region FoodItem
                    if (item is FoodItem foodItem)
                    {
                        FoodData fooddata = new FoodData
                        {
                            Calories = WikiFloat(foodItem.Calories),
                            Carbs = WikiFloat(foodItem.Nutrition.Carbs),
                            Protein = WikiFloat(foodItem.Nutrition.Protein),
                            Fat = WikiFloat(foodItem.Nutrition.Fat),
                            Vitamins = WikiFloat(foodItem.Nutrition.Vitamins),
                            ShelfLife = WikiFloat(foodItem.GetPropertyValueByName<float>("BaseShelfLife")),
                        };

                        FoodDataList.Add(ItemName, fooddata);
                    }
                    #endregion

                    #region SeedItem
                    if (item is SeedItem Seed)
                    {
                        SeedData seeddata = new SeedData
                        {
                            Species = Seed.SpeciesName.NotTranslated.AddSpacesBetweenCapitals(),
                        };

                        SeedDataList.Add(ItemName, seeddata);
                    }
                    #endregion

                    #region  FertilizerItem
                    if (item is FertilizerItem Fertilizer)
                    {
                        FertilizerData fertilizerdata = new FertilizerData
                        {
                            Nitrogen = WikiFloat(Fertilizer.Nutrients.GetPropertyValueByName<float>("Nitrogen")),
                            Phosphorus = WikiFloat(Fertilizer.Nutrients.GetPropertyValueByName<float>("Phosphorus")),
                            Potassium = WikiFloat(Fertilizer.Nutrients.GetPropertyValueByName<float>("Potassium"))
                        };

                        FertilizerDataList.Add(ItemName, fertilizerdata);
                    }
                    #endregion

                    #region ClothingItem
                    if (item is ClothingItem Clothing)
                    {
                        Dictionary<UserStatType, float> сlothingStats = Clothing.GetFlatStats();
                        var FlatStats = new Dictionary<string, string>();
                        if (сlothingStats != null)
                        {
                            foreach (var stat in сlothingStats) { FlatStats.Add(stat.Key.ToString(), WikiFloat(stat.Value)); }
                        }

						ClothingData clothingdata = new ClothingData
						{
                            AvatarSlot = Clothing.Slot,
                            StartClothing = Clothing.Starter,
                            Hidden = item.Hidden,
                            FlatStats = FlatStats
                        };

                        ClothingDataList.Add(ItemName, clothingdata);
                    }
                    #endregion

                    #region FuelItem
                    if (item.IsFuel)
					{
                        FuelData fueldata = new FuelData
                        {
                            Power = WikiFloat(item.Fuel)
                        };

                        FuelDataList.Add(ItemName, fueldata);
                    }
                    #endregion

                    #region BlockItem
                    if (item is BlockItem Block)
					{
                        //ItemData[ItemName]["HasForms"] = $"'{Block.HasForms}'";
                        Tier = Block.Tier;
                        var BlockList = Block.BlockTypes;

                        // Hardness of the blocks a pickaxe mines (Minable attribute of the block placed by the item, the T of
                        // BlockItem<T>; BlockTypes only lists its stacked forms): hits needed = hardness / pickaxe damage
                        List<Type> MinableCandidates = [];
                        for (Type itemType = item.GetType(); itemType != null && itemType != typeof(object); itemType = itemType.BaseType)
                        {
                            if (itemType.IsGenericType) { MinableCandidates.AddRange(itemType.GetGenericArguments().Where(t => typeof(Eco.World.Blocks.Block).IsAssignableFrom(t))); }
                        }
                        if (BlockList != null) { MinableCandidates.AddRange(BlockList); }
                        foreach (Type blockType in MinableCandidates)
                        {
                            var MinableBlock = blockType.GetCustomAttribute<Eco.World.Blocks.Minable>(true);
                            if (MinableBlock == null) { continue; }
                            MinableBlockDataList[ItemName] = new MinableBlockData
                            {
                                Block = blockType.Name,
                                Hardness = MinableBlock.Hardness.ToString(),
                                Constructed = blockType.GetCustomAttribute<Eco.World.Blocks.Constructed>(true) != null
                            };
                            break;
                        }
                    }
                    #endregion

                    #region ModuleItem
                    if (item is ModuleItem Module)
					{



                    }
                    #endregion

                    #region PartItem
                    if (item is PartItem Part)
					{
						//ItemData[ItemName]["MaxDurability"] = $"'{Part.IntegrityAmount}'";
					}
                    #endregion

                    #region VehicleToolItem
                    if (item is VehicleToolItem vehicleToolItem)
					{
                        // What a vehicle module installs on the vehicle (component classes), the seats it adds, the action it
                        // does while driving, its durability; for storage modules, the storage it adds (built here from the
                        // module's own configuration to read its slots and limits)
                        Dictionary<string, string> ModuleParameters = new Dictionary<string, string>();
                        List<string> ModuleComponents = [];
                        foreach (ComponentInstallation installation in vehicleToolItem.ComponentsToInstall ?? Enumerable.Empty<ComponentInstallation>())
                        {
                            ModuleComponents.Add(installation.ComponentType.Name);
                            if (installation.ComponentType == typeof(PublicStorageComponent) && installation.Configure != null)
                            {
                                try
                                {
                                    var ModuleStorage = new PublicStorageComponent();
                                    installation.Configure(ModuleStorage);
                                    StorageParameters(ModuleStorage.Inventory, ModuleParameters);
                                }
                                catch (Exception ex) { Log.WriteWarningLineLocStr($"EWDE: storage of module {ItemName} not read: {ex.Message}"); }
                            }
                        }

                        VehicleModuleData vehiclemoduledata = new VehicleModuleData
                        {
                            Components = string.Join(",", ModuleComponents),
                            AddedSeats = vehicleToolItem.AddedSeats,
                            UsesToolControl = vehicleToolItem.UsesToolControl,
                            ToolControlLabel = WikiValue(vehicleToolItem.ToolControlLabel),
                            MaxDurability = WikiFloat(vehicleToolItem.OriginalMaxDurability),
                            Parameters = ModuleParameters
                        };

                        VehicleModuleDataList.Add(ItemName, vehiclemoduledata);
                    }
                    #endregion

                    #region DecontaminantItem
                    if (item is DecontaminantItem decontaminantItem)
					{
                        //decontaminantItem.TargetType
                        //decontaminantItem.Potency


                    }
                    #endregion

                    #region ToolItem
                    if (item is ToolItem toolItem)
                    {
                        string ToolType = "Tool";
                        bool DevTool = false;

                        if (item is AxeItem) { ToolType = "Axe"; }
                        if (item is PickaxeItem) { ToolType = "Pickaxe"; }
                        if (item is ShovelItem) { ToolType = "Shovel"; }
                        if (item is HammerItem) { ToolType = "Hammer"; }
                        if (item is HoeItem) { ToolType = "Hoe"; }
                        if (item is SickleItem) { ToolType = "Sickle"; }
                        if (item is ScytheItem) { ToolType = "Sickle"; }
                        if (item is MacheteItem) { ToolType = "Machete"; }
                        if (item is PaintToolItem) { ToolType = "PaintTool"; }
                        if (item is DrillItem) { ToolType = "Drill"; }
                        if (item is BlastingChargeItem) { ToolType = "BlastingCharge"; }
                        if (item is DetonatorBaseItem) { ToolType = "Detonator"; }
                        if (item is BowItem) { ToolType = "Bow"; }
                        if (item is RoadToolItem) { ToolType = "RoadTool"; }
                        if (item is TorchItem) { ToolType = "Torch"; }
                        if (item is ClaimToolItem) { ToolType = "ClaimTool"; }
                        if (item is CameraItem) { ToolType = "Camera"; }
                        if (ItemName == "Fishing Pole") { ToolType = "FishingPole"; }
                        if (ItemName == "Soil Sampler") { ToolType = "SoilSampler"; }

                        //if (item is BuildingToolItem) { ItemData[ItemName]["BuildingToolItem"] = $"'True'"; }
                        //if (item is BlockHarvestItem) { ToolData[ItemName]["ToolType"] = $"'BlockHarvest'"; }

                        if (item is WeaponItem Weapon)
                        {

                        }

                        // Durability and what repairs the tool (item or tag, with its share of the full repair cost)
                        string MaxDurability = null;
                        string FullRepairAmount = null;
                        SortedDictionary<string, RepairItemData> RepairItemsList = null;

                        if (item is DurabilityItem Repair)
                        {
                            MaxDurability = WikiFloat(Repair.OriginalMaxDurability);
                        }

                        if (item is RepairableItem Repairable)
                        {
                            FullRepairAmount = Repairable.FullRepairAmount.ToString();
                            RepairItemsList = new SortedDictionary<string, RepairItemData>();

                            void AddRepair(Item RepairItem, Tag RepairTag, float MaterialMult)
                            {
                                if (RepairItem != null)
                                {
                                    string Name = RepairItem.DisplayName.NotTranslated;
                                    RepairItemsList[Name] = new RepairItemData { Type = "ITEM", Name = Name, MaterialMult = WikiFloat(MaterialMult) };
                                }
                                else if (RepairTag != null)
                                {
                                    string Name = RepairTag.DisplayName.NotTranslated;
                                    RepairItemsList[Name] = new RepairItemData { Type = "TAG", Name = Name, MaterialMult = WikiFloat(MaterialMult) };
                                }
                            }

                            if (Repairable.RepairItems != null)
                            {
                                foreach (RepairingItem Repairing in Repairable.RepairItems) { AddRepair(Repairing.Item, Repairing.Tag, Repairing.MaterialMult); }
                            }
                            if (Repairable.RepairItem != null) { AddRepair(Repairable.RepairItem, null, 1f); }
                            if (Repairable.RepairTag != null) { AddRepair(null, Repairable.RepairTag, 1f); }
                        }


                        if (ItemName == "Dev Tool" | ItemName == "Dev Flood Tool" | ItemName == "Hydrometer" | ItemName == "Dev Paint Tool") { DevTool = true; }

                        ToolData tooldata = new ToolData
                        {
                            ToolType = ToolType,
                            Hidden = item.Hidden,
                            Tier = WikiFloat(toolItem.Tier.GetBaseValue),
                            CaloriesBurn = WikiFloat(toolItem.CaloriesBurn.GetBaseValue),
                            Weapon = item is WeaponItem,
                            Damage = WikiFloat(toolItem.Damage.GetBaseValue),
                            MaxTake = WikiFloat(toolItem.MaxTake),
                            DevTool = DevTool,
                            MaxDurability = MaxDurability,
                            FullRepairAmount = FullRepairAmount,
                            RepairItems = RepairItemsList
                        };

                        ToolDataList.Add(ItemName, tooldata);

                    }
                    #endregion

                    #region WorldObjectItem
                    Dictionary<string, string> WorldObjectComponentsParameters = new Dictionary<string, string>();
                    if (item is WorldObjectItem worldObjectItem)
                    {
                        Type worldObjecttype = worldObjectItem.WorldObjectType;

                        var occupancy = WorldObject.GetOccupancy(worldObjecttype).Select(x => x.Offset).ToList();
                        var size = Vector3i.One + new Vector3i(occupancy.Max(i => i.x) - occupancy.Min(i => i.x),
                                                               occupancy.Max(i => i.y) - occupancy.Min(i => i.y),
                                                               occupancy.Max(i => i.z) - occupancy.Min(i => i.z));
                        string FullSize = size.z + "," + size.x + "," + size.y;

                        if (item.Category == "WorldObject")
                        {
                            try
                            {
                                WorldObject? worldObject = objectInitializer.Init(worldObjectItem) ?? throw new Exception($"Initializer error for WorldObjectItem: {worldObjectItem.Name}");

                                if (worldObject != null)
                                {
                                    Tier = worldObject.Tier;
                                                                      
                                    if (worldObject.HasComponent<MountComponent>())
                                    {
                                        var MountComponent = worldObject.GetComponent<MountComponent>();

                                        WorldObjectComponentsParameters["MountSeats"] = MountComponent.Seats.ToString();
                                    }

                                    if (worldObject.HasComponent<HousingComponent>())
                                    {
                                        var HousingComponent = worldObject.GetComponent<HousingComponent>().HomeValue;
                                        WorldObjectComponentsParameters["RoomCategory"] = HousingComponent.Category.DisplayName.NotTranslated;

                                        if (HousingComponent.Category != RoomCategory.Industrial)
                                        {
                                            WorldObjectComponentsParameters["HomeBaseValue"] = WikiFloat(HousingComponent.BaseValue);
                                            WorldObjectComponentsParameters["TypeForRoomLimit"] = HousingComponent.TypeForRoomLimit;
                                            WorldObjectComponentsParameters["DiminishingReturnMultiplier"] = WikiFloat(HousingComponent.DiminishingReturnMultiplier);
                                        }
                                    }

                                    if (worldObject.HasComponent<FuelSupplyComponent>())
                                    {
                                        //Log.WriteLineLoc($"WO Component: FuelSupplyComponent");
                                        var FuelSupplyComponent = worldObject.GetComponent<FuelSupplyComponent>();
                                        WorldObjectComponentsParameters["FuelTags"] = string.Join(",", FuelSupplyComponent.FuelTags);
                                        WorldObjectComponentsParameters["FuelSlots"] = FuelSupplyComponent.Inventory.Stacks.Count().ToString();
                                    }

                                    // Fuel burnt (joules per second) by objects and vehicles that burn fuel
                                    if (worldObject.HasComponent<FuelConsumptionComponent>())
                                    {
                                        WorldObjectComponentsParameters["FuelConsumption"] = WikiFloat(worldObject.GetComponent<FuelConsumptionComponent>().JoulesPerSecond);
                                    }

                                    // Power used (watts) and the kind of power (mechanical or electric) from the power grid
                                    if (worldObject.HasComponent<PowerConsumptionComponent>())
                                    {
                                        WorldObjectComponentsParameters["PowerConsumption"] = WikiFloat(worldObject.GetComponent<PowerConsumptionComponent>().BaseJoulesPerSecond);
                                    }
                                    if (worldObject.HasComponent<PowerGridComponent>())
                                    {
                                        var PowerGridComponent = worldObject.GetComponent<PowerGridComponent>();
                                        if (PowerGridComponent.EnergyType != null) { WorldObjectComponentsParameters["PowerType"] = PowerGridComponent.EnergyType.GetType().Name; }
                                    }

                                    // Storage: slots, stack size changes, shelf life multiplier and what the storage accepts
                                    if (worldObject.HasComponent<PublicStorageComponent>())
                                    {
                                        var PublicStorageComponent = worldObject.GetComponent<PublicStorageComponent>();
                                        StorageParameters(PublicStorageComponent.Inventory, WorldObjectComponentsParameters);
                                        if (PublicStorageComponent.ShelfLifeMultiplier != 1f) { WorldObjectComponentsParameters["ShelfLifeMultiplier"] = WikiFloat(PublicStorageComponent.ShelfLifeMultiplier); }
                                    }

                                    // Modules a modular vehicle accepts (e.g. truck flatbed, tractor plow)
                                    if (worldObject.HasComponent<ModularVehicleComponent>())
                                    {
                                        // AttachmentTypesString is a text with item links (<link="Item:TruckFlatbedItem">): keep the item names
                                        var ModularVehicleComponent = worldObject.GetComponent<ModularVehicleComponent>();
                                        var ModuleNames = Regex.Matches(ModularVehicleComponent.AttachmentTypesString ?? "", "link=\"Item:(\\w+)\"")
                                            .Select(m => Item.Get(m.Groups[1].Value)?.DisplayName.NotTranslated ?? m.Groups[1].Value)
                                            .Distinct().ToList();
                                        if (ModuleNames.Count > 0) { WorldObjectComponentsParameters["VehicleModules"] = string.Join(",", ModuleNames); }
                                    }

                                    // Radius (blocks) within which the object links to storages and crafting tables
                                    if (worldObject.HasComponent<LinkComponent>())
                                    {
                                        WorldObjectComponentsParameters["LinkRadius"] = WikiFloat(worldObject.GetComponent<LinkComponent>().BaseConnectionRadius);
                                    }

                                    if (worldObject.HasComponent<VehicleComponent>())
                                    {
                                        WorldObjectComponentsParameters["VehicleMaxSpeed"] = WikiFloat(worldObject.GetComponent<VehicleComponent>().MaxSpeed);
                                    }

                                    // Recycling machines (Recycler, Tool Bench): share of the salvage value recovered, and processing rate
                                    if (worldObject.HasComponent<RecyclingComponent>())
                                    {
                                        var RecyclingComponent = worldObject.GetComponent<RecyclingComponent>();
                                        WorldObjectComponentsParameters["RecyclingEfficiency"] = WikiFloat(RecyclingComponent.Efficiency);
                                        WorldObjectComponentsParameters["RecyclingProcessRate"] = WikiFloat(RecyclingComponent.ProcessRate);
                                    }

                                    // Garbage sorters: the item they take, the materials they sort it into (see GarbageMaterials.json for
                                    // the output item and catalyst of each), and the share recovered. SortingComponent keeps these values
                                    // in non-public members, so they are read by reflection: check the names if the game changes them.
                                    if (worldObject.HasComponent<SortingComponent>())
                                    {
                                        var SortingComponent = worldObject.GetComponent<SortingComponent>();
                                        object SortingValue(string MemberName)
                                        {
                                            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                                            var SortingProperty = typeof(SortingComponent).GetProperty(MemberName, Flags);
                                            if (SortingProperty != null) { return SortingProperty.GetValue(SortingComponent); }
                                            return typeof(SortingComponent).GetField(MemberName, Flags)?.GetValue(SortingComponent);
                                        }

                                        if (SortingValue("inputType") is Type SortingInput) { WorldObjectComponentsParameters["SortingInput"] = ItemNameOf(SortingInput); }
                                        if (SortingValue("targets") is IEnumerable<GarbageMaterial> SortingTargets)
                                        {
                                            WorldObjectComponentsParameters["SortingTargets"] = string.Join(",", SortingTargets.Select(m => m.GetType().Name.AddSpacesBetweenCapitals()));
                                        }
                                        if (SortingValue("Efficiency") is float SortingEfficiency) { WorldObjectComponentsParameters["SortingEfficiency"] = WikiFloat(SortingEfficiency); }
                                        if (SortingValue("ProcessRatePerSecond") is float SortingRate) { WorldObjectComponentsParameters["SortingProcessRate"] = WikiFloat(SortingRate); }
                                    }

                                    WorldObjectComponentsList =
                                    [
                                        worldObject.HasComponent<CraftingComponent>() ? 1 : 0,
                                        worldObject.HasComponent<RoomRequirementsComponent>() ? 1 : 0,
                                        worldObject.HasComponent<HousingComponent>() ? 1 : 0,
                                        worldObject.HasComponent<DoorComponent>() ? 1 : 0,
                                        worldObject.HasComponent<BedComponent>() ? 1 : 0,
                                        worldObject.HasComponent<MountComponent>() ? 1 : 0,
                                        worldObject.HasComponent<ForSaleComponent>() ? 1 : 0,
                                        worldObject.HasComponent<MintComponent>() ? 1 : 0,
                                        worldObject.HasComponent<PropertyAuthComponent>() ? 1 : 0,
                                        worldObject.HasComponent<LinkComponent>() ? 1 : 0,
                                        worldObject.HasComponent<MinimapComponent>() ? 1 : 0,
                                        worldObject.HasComponent<StoreComponent>() ? 1 : 0,
                                        worldObject.HasComponent<SharedLinkComponent>() ? 1 : 0,
                                        worldObject.HasComponent<OnOffComponent>() ? 1 : 0,
                                        worldObject.HasComponent<VehicleComponent>() ? 1 : 0,
                                        worldObject.HasComponent<BankComponent>() ? 1 : 0,
                                        worldObject.HasComponent<AirPollutionComponent>() ? 1 : 0,
                                        worldObject.HasComponent<JurisdictionComponent>() ? 1 : 0,
                                        worldObject.HasComponent<ConstitutionComponent>() ? 1 : 0,
                                        worldObject.HasComponent<CivicObjectComponent>() ? 1 : 0,
                                        worldObject.HasComponent<AnnexationComponent>() ? 1 : 0,
                                        worldObject.HasComponent<CultureControlComponent>() ? 1 : 0,
                                        worldObject.HasComponent<PowerGridComponent>() ? 1 : 0,
                                        worldObject.HasComponent<PowerGridNetworkComponent>() ? 1 : 0,
                                        worldObject.HasComponent<PublicStorageComponent>() ? 1 : 0,
                                        worldObject.HasComponent<AnimalTrapComponent>() ? 1 : 0,
                                        worldObject.HasComponent<ExchangeComponent>() ? 1 : 0,
                                        worldObject.HasComponent<FilterComponent>() ? 1 : 0,
                                        worldObject.HasComponent<CustomTextComponent>() ? 1 : 0,
                                        worldObject.HasComponent<MustBeOwnedComponent>() ? 1 : 0,
                                        worldObject.HasComponent<ItemDistributionComponent>() ? 1 : 0,
                                        worldObject.HasComponent<ElevatorCallPostComponent>() ? 1 : 0,
                                        worldObject.HasComponent<StatusComponent>() ? 1 : 0,
                                        worldObject.HasComponent<SortingComponent>() ? 1 : 0,
                                        worldObject.HasComponent<LiquidTankComponent>() ? 1 : 0,
                                        worldObject.HasComponent<StockpileComponent>() ? 1 : 0,
                                        worldObject.HasComponent<WorldStockpileComponent>() ? 1 : 0,
                                        worldObject.HasComponent<DeedManagementComponent>() ? 1 : 0,
                                        worldObject.HasComponent<DeedSalesComponent>() ? 1 : 0,
                                        worldObject.HasComponent<RegistrarComponent>() ? 1 : 0,
                                        worldObject.HasComponent<PumpComponent>() ? 1 : 0,
                                        worldObject.HasComponent<LiquidProducerComponent>() ? 1 : 0,
                                        worldObject.HasComponent<TollComponent>() ? 1 : 0,
                                        worldObject.HasComponent<TreasuryComponent>() ? 1 : 0,
                                        worldObject.HasComponent<AttachmentComponent>() ? 1 : 0,
                                    ];
                                }
                                else
                                {
                                    Log.WriteLineLoc($"{worldObject.Name} Not Init");
                                }
                                WorldObjectManager.DestroyPermanently(worldObject);
                            }
                            catch (Exception ex) { Log.WriteException(ex); }
                        }

                        // Room the object needs (attributes of the object) and the upgrade modules it accepts (attributes of its item)
                        var RoomVolume = worldObjecttype.GetCustomAttribute<RequireRoomVolumeAttribute>(true);
                        if (RoomVolume != null) { WorldObjectComponentsParameters["RoomVolume"] = RoomVolume.Volume.ToString(); }

                        var RoomMaterialTier = worldObjecttype.GetCustomAttribute<RequireRoomMaterialTierAttribute>(true);
                        if (RoomMaterialTier != null) { WorldObjectComponentsParameters["RoomMaterialTier"] = WikiFloat(RoomMaterialTier.Tier); }

                        var PluginModules = ItemAttribute.Get<AllowPluginModulesAttribute>(item.Type);
                        if (PluginModules != null)
                        {
                            List<string> ModuleList = [];
                            if (PluginModules.Tags != null) { ModuleList.AddRange(PluginModules.Tags); }
                            if (PluginModules.ItemTypes != null) { ModuleList.AddRange(PluginModules.ItemTypes.Select(t => ItemNameOf(t))); }
                            WorldObjectComponentsParameters["PluginModules"] = string.Join(",", ModuleList);
                        }

                        if (item.Type.GetCustomAttribute<IgnorePowerModulesAttribute>(true) != null) { WorldObjectComponentsParameters["IgnorePowerModules"] = "True"; }

                        // Skill that a processing machine (e.g. the garbage sorters) uses
                        var ProcessSkill = worldObjecttype.GetCustomAttribute<ProcessSkillAttribute>(true);
                        if (ProcessSkill != null)
                        {
                            WorldObjectComponentsParameters["ProcessSkill"] = ItemNameOf(ProcessSkill.SkillType);
                            WorldObjectComponentsParameters["ProcessSkillLevel"] = ProcessSkill.Level.ToString();
                        }
                        string WorldObjectComponents = string.Join(",", WorldObjectComponentsList);

                        WorldObjectData worldobjectdata = new WorldObjectData
                        {
                            Name = worldObjecttype.Name,
                            Size = FullSize,
                            Tier = Tier,
                            Components = WorldObjectComponents,
                            Parameters = WorldObjectComponentsParameters,

                        };

                        WorldObjectDataList.Add(ItemName, worldobjectdata);
                    }
                    #endregion

                    #region SalvageCost
                    Dictionary<string, string> SalvageCostList = new Dictionary<string, string>();
                    var salvageCost = ItemAttribute.Get<SalvageCostAttribute>(item.Type);
                    if (salvageCost != null && salvageCost.Costs.Count > 0)
                    {
                        foreach (var (material, amount) in salvageCost.Costs) { SalvageCostList.Add(material.Name.AddSpacesBetweenCapitals(), WikiFloat(amount)); }
                    }
                    #endregion

                    #region Garbage
                    if (item is GarbageItem) 
                    {
                        //Log.WriteLineLoc($"Garbage: {ItemName}");
                    }
                    #endregion

                    // -------------------------------------------------------------------------------------------------------

                    if (item.IsWasteProduct)
					{
                        //Log.WriteLineLoc($"Waste: {ItemName}");

                    }



                    //if (item is SuitItem) { ItemData[ItemName]["SuitItem"] = $"'True'"; }
                    //if (item is ColorItem) { ItemData[ItemName]["ColorItem"] = $"'True'"; }

                    #region Item Types List
                    // ------------------   Item Types List  -------------------------------------------------------------------------------------

                    List<int> ItemTypesList = 
                    [
                        item is FoodItem ? 1 : 0, 
                        item is SeedItem ? 1 : 0,
                        item is BlockItem ? 1 : 0,
                        item is ClothingItem ? 1 : 0,
                        item is FertilizerItem ? 1 : 0,
                        item is SkillBook ? 1 : 0,
                        item is SkillScroll ? 1 : 0,
                        item is ModuleItem ? 1 : 0,
                        item is PartItem ? 1 : 0,
                        item is ToolItem ? 1 : 0,
                        item is DecontaminantItem ? 1 : 0,
                        item is WorldObjectItem ? 1 : 0,
                        item is VehicleToolItem ? 1 : 0,
                        item.IsFuel ? 1 : 0,
                        item.IsWasteProduct ? 1 : 0,
                        item.CanBeCurrency ? 1 : 0,
                        MarketplaceExtensions.IsPaidItem(item) ? 1 : 0,
                        item is GarbageItem ? 1 : 0,
                    ];

                    string ItemTypes = string.Join(",", ItemTypesList);
                    #endregion

                    ItemData itemdata = new ItemData
                    {
                        ID = item.Type.Name.ToString(),
                        Name = Localization(ItemName),
                        Description = Localization(CleanText(item.GetDescription.NotTranslated)),
                        Hidden = item.Hidden,
                        Tier = Tier,
                        Weight = item.Weight,
                        Carried = item.IsCarried,
                        MaxStackSize = item.MaxStackSize,
                        Types = ItemTypes,
                        Tags = GetItemTags(item),
                        SalvageCost = SalvageCostList
                    };

                    ItemDataList.Add(ItemName, itemdata);
                }
			}

            // writes to json file
            string ItemDataListjsonString = JsonConvert.SerializeObject(new { items = ItemDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("Items", ItemDataListjsonString);

            string FoodDataListjsonString = JsonConvert.SerializeObject(new { foods = FoodDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("Food", FoodDataListjsonString);
            string SeedDataListjsonString = JsonConvert.SerializeObject(new { seeds = SeedDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("Seeds", SeedDataListjsonString);
            string FertilizerDataListjsonString = JsonConvert.SerializeObject(new { fertilizers = FertilizerDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("Fertilizers", FertilizerDataListjsonString);
            string ClothingDataListjsonString = JsonConvert.SerializeObject(new { clothing = ClothingDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("Clothing", ClothingDataListjsonString);
            string FuelDataListjsonString = JsonConvert.SerializeObject(new { fuels = FuelDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("Fuels", FuelDataListjsonString);
            string ToolDataListjsonString = JsonConvert.SerializeObject(new { tools = ToolDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("Tools", ToolDataListjsonString);
            string WorldObjectDataListjsonString = JsonConvert.SerializeObject(new { WorldObjects = WorldObjectDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("WorldObjects", WorldObjectDataListjsonString);
            string MinableBlockDataListjsonString = JsonConvert.SerializeObject(new { blocks = MinableBlockDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("MinableBlocks", MinableBlockDataListjsonString);
            string VehicleModuleDataListjsonString = JsonConvert.SerializeObject(new { modules = VehicleModuleDataList }, Formatting.Indented);
            WriteDictionaryToJsonFile("VehicleModules", VehicleModuleDataListjsonString);

        }
	}
}
