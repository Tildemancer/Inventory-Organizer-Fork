using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

public class Main : ModSystem
{
	private static Harmony harmony;

	private ICoreClientAPI api;

	public override void StartPre(ICoreAPI api)
	{
		(harmony ?? (harmony = new Harmony("inventoryorganizer"))).PatchAll();
		base.StartPre(api);
	}

	public override void Dispose()
	{
		MergedInventory.ResetStatic();
		SlotLocks.Dispose();
		InventoryTweaks.Dispose();
		harmony?.UnpatchAll("inventoryorganizer");
	}

	public override void StartClientSide(ICoreClientAPI api)
	{
		this.api = api;
		MergedInventory.ResetStatic();
		Patch_ChestDialog.Setup(api);
		InventorySync.Setup(api);
		Icons.Setup(api);
		SlotLocks.Setup(api);
		InventoryTweaks.Setup(api);
		GroundBags.Setup();
		api.Input.RegisterHotKey("inventoryorganizer.openall", Lang.Get("inventoryorganizer:openall"), GlKeys.F);
		api.Input.SetHotKeyHandler("inventoryorganizer.openall", OpenAll);
	}

	public bool OpenAll(KeyCombination _)
	{
		IClientPlayer player = api.World.Player;
		if (player?.Entity == null || player.WorldData.CurrentGameMode == EnumGameMode.Spectator)
		{
			return false;
		}
		GuiDialogMergedInventory guiDialogMergedInventory = api.OpenedGuis.OfType<GuiDialogMergedInventory>().FirstOrDefault();
		List<GuiDialogBlockEntityInventory> list = GroundBags.OpenedDialogs(api);
		if (guiDialogMergedInventory != null || list.Count > 0)
		{
			guiDialogMergedInventory?.TryClose();
			foreach (GuiDialogBlockEntityInventory item2 in list)
			{
				item2.TryClose();
			}
			return true;
		}
		float range = player.WorldData.PickingRange + 0f;
		Vec3d vec3d = Reach.EyePos(player);
		int num = (int)Math.Ceiling(range) + 1;
		BlockPos minPos = new BlockPos((int)Math.Floor(vec3d.X) - num, (int)Math.Floor(vec3d.Y) - num, (int)Math.Floor(vec3d.Z) - num, player.Entity.Pos.Dimension);
		BlockPos maxPos = new BlockPos((int)Math.Floor(vec3d.X) + num, (int)Math.Floor(vec3d.Y) + num, (int)Math.Floor(vec3d.Z) + num, player.Entity.Pos.Dimension);
		IBlockAccessor accessor = api.World.BlockAccessor;
		List<BlockEntityGenericTypedContainer> chests = new List<BlockEntityGenericTypedContainer>();
		List<(BlockEntityGroundStorage be, int slot, bool viewOnly)> bags = new List<(BlockEntityGroundStorage, int, bool)>();
		bool mounted = GroundBags.Mounted(api);
		accessor.WalkBlocks(minPos, maxPos, Step);
		if (chests.Count > 0 || bags.Count == 0)
		{
			MergedInventory.MergeRange(chests, api);
		}
		if (mounted && bags.Any(((BlockEntityGroundStorage be, int slot, bool viewOnly) x) => !GroundBags.NoAccess(api, x.be.Pos)))
		{
			api.TriggerIngameError(this, "inventoryorganizer-bagmounted", Lang.Get("inventoryorganizer:bagmounted"));
		}
		foreach (var item3 in bags)
		{
			var (be, num2, _) = item3;
			if (item3.viewOnly)
			{
				MergedInventory.JoinViewOnlyBag(api, be, num2);
			}
			else
			{
				GroundBags.Open(api, be, num2);
			}
		}
		return true;
		void Step(Block b, int x, int y, int z)
		{
			BlockPos blockPos = new BlockPos(x, y, z, player.Entity.Pos.Dimension);
			BlockEntity blockEntity = accessor.GetBlockEntity(blockPos);
			if (blockEntity is BlockEntityGroundStorage blockEntityGroundStorage)
			{
				if (Reach.DistanceTo(api, blockPos) <= (double)range)
				{
					bool item = mounted || GroundBags.NoAccess(api, blockPos);
					foreach (int item4 in GroundBags.BagSlots(blockEntityGroundStorage, player))
					{
						bags.Add((blockEntityGroundStorage, item4, item));
					}
				}
			}
			else if (blockEntity is BlockEntityGenericTypedContainer blockEntityGenericTypedContainer && !blockEntityGenericTypedContainer.Inventory.HasOpened(player) && !(Reach.DistanceTo(api, blockPos) > (double)range))
			{
				chests.Add(blockEntityGenericTypedContainer);
			}
		}
	}
}
