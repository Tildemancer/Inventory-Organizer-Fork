using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

[HarmonyPatch]
public static class InventoryTweaks
{
	public class Config
	{
		public bool RefillHand = true;

		public bool ReplaceBrokenTools = true;

		public bool CtrlClickMoveAll = true;

		public bool ShiftWheelMoveOne = true;

		public bool ShiftClickStorageTakesMatching = true;
	}

	public const string FileName = "inventoryorganizer.json";

	private static ICoreClientAPI api;

	private static Config config = new Config();

	private static long tickListener;

	private static ItemSlot lastSlot;

	private static CollectibleObject lastCollectible;

	private static ItemSlot droppedFrom;

	public static void Setup(ICoreClientAPI capi)
	{
		api = capi;
		lastSlot = null;
		lastCollectible = null;
		droppedFrom = null;
		try
		{
			config = capi.LoadModConfig<Config>("inventoryorganizer.json") ?? capi.LoadModConfig<Config>("chestorganizerreborn.json") ?? new Config();
			capi.StoreModConfig(config, "inventoryorganizer.json");
		}
		catch (Exception ex)
		{
			config = new Config();
			capi.Logger.Warning("[inventoryorganizer] Could not load inventoryorganizer.json: " + ex.Message);
		}
		tickListener = capi.Event.RegisterGameTickListener(OnTick, 100);
	}

	public static void Dispose()
	{
		if (api != null && tickListener != 0L)
		{
			api.Event.UnregisterGameTickListener(tickListener);
		}
		tickListener = 0L;
		api = null;
		lastSlot = null;
		lastCollectible = null;
		droppedFrom = null;
	}

	private static bool Survival(IPlayer player)
	{
		if (player == null)
		{
			return false;
		}
		return player.WorldData?.CurrentGameMode == EnumGameMode.Survival;
	}

	private static bool ShiftHeld()
	{
		bool[] array = api.Input.KeyboardKeyStateRaw ?? api.Input.KeyboardKeyState;
		if (!array[1])
		{
			return array[2];
		}
		return true;
	}

	private static IEnumerable<ItemSlot> PlayerSlots(IPlayer player, string name)
	{
		if (!(player.InventoryManager.GetOwnInventory(name) is InventoryBase inventoryBase))
		{
			yield break;
		}
		foreach (ItemSlot item in inventoryBase)
		{
			if (item != null && !(item is ItemSlotOffhand) && !(item is ItemSlotBackpack))
			{
				yield return item;
			}
		}
	}

	private static IEnumerable<ItemSlot> SourceSlots(IPlayer player, ItemSlot except)
	{
		return from s in PlayerSlots(player, "backpack").Concat(PlayerSlots(player, "hotbar"))
			where s != except && !s.Empty && !SlotLocks.IsLocked(s)
			select s;
	}

	private static bool Move(IPlayer player, ItemSlot source, ItemSlot target, int quantity)
	{
		ItemStackMoveOperation op = new ItemStackMoveOperation(api.World, EnumMouseButton.Left, (EnumModifierKey)0, EnumMergePriority.AutoMerge, quantity)
		{
			ActingPlayer = player
		};
		object obj = player.InventoryManager.TryTransferTo(source, target, ref op);
		if (obj == null)
		{
			return false;
		}
		InventorySync.SendPacket(api, obj);
		return true;
	}

	public static void NoteDrop(ItemSlot slot)
	{
		droppedFrom = slot;
	}

	private static void OnTick(float dt)
	{
		IPlayer player = api?.World?.Player;
		ItemSlot itemSlot = player?.InventoryManager?.ActiveHotbarSlot;
		if (itemSlot == null || itemSlot is ItemSlotOffhand || !Survival(player))
		{
			lastSlot = null;
			lastCollectible = null;
			return;
		}
		if (!itemSlot.Empty)
		{
			lastSlot = itemSlot;
			lastCollectible = itemSlot.Itemstack.Collectible;
			droppedFrom = null;
			return;
		}
		CollectibleObject collectibleObject = ((itemSlot == lastSlot) ? lastCollectible : null);
		bool flag = droppedFrom == itemSlot;
		lastSlot = itemSlot;
		lastCollectible = null;
		droppedFrom = null;
		if (!((collectibleObject == null) | flag) && api.Input.MouseGrabbed)
		{
			ItemSlot itemSlot2 = (collectibleObject.Tool.HasValue ? FindTool(player, itemSlot, collectibleObject) : FindSame(player, itemSlot, collectibleObject));
			if (itemSlot2 != null)
			{
				Move(player, itemSlot2, itemSlot, itemSlot2.StackSize);
			}
		}
	}

	private static ItemSlot FindSame(IPlayer player, ItemSlot hand, CollectibleObject collectible)
	{
		if (!config.RefillHand)
		{
			return null;
		}
		return SourceSlots(player, hand).FirstOrDefault((ItemSlot s) => s.Itemstack.Collectible == collectible);
	}

	private static ItemSlot FindTool(IPlayer player, ItemSlot hand, CollectibleObject tool)
	{
		if (!config.ReplaceBrokenTools)
		{
			return null;
		}
		List<ItemSlot> source = (from s in SourceSlots(player, hand)
			where s.Itemstack.Collectible.Tool == tool.Tool
			select s).ToList();
		return source.FirstOrDefault((ItemSlot s) => s.Itemstack.Collectible == tool) ?? source.FirstOrDefault((ItemSlot s) => s.Itemstack.Collectible.GetType() == tool.GetType()) ?? source.FirstOrDefault();
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(InventoryBase), "ActivateSlot")]
	public static bool ActivateSlotPrefix(InventoryBase __instance, int slotId, ItemSlot sourceSlot, ref ItemStackMoveOperation op, ref object __result)
	{
		if (!WantsMoveAll(__instance, sourceSlot, op))
		{
			return true;
		}
		ItemSlot itemSlot = __instance[slotId];
		if (itemSlot?.Itemstack == null || itemSlot.Itemstack.Collectible.IsLiquid())
		{
			return true;
		}
		MoveAllOfKind(__instance, itemSlot, op.ActingPlayer ?? api.World.Player);
		__result = null;
		return false;
	}

	public static bool WantsMoveAll(InventoryBase inventory, ItemSlot mouseSlot, ItemStackMoveOperation op)
	{
		if (api != null && config.CtrlClickMoveAll && inventory?.Api is ICoreClientAPI && op.CtrlDown && !op.ShiftDown && op.MouseButton == EnumMouseButton.Left && (mouseSlot == null || mouseSlot.Empty))
		{
			return Survival(api.World.Player);
		}
		return false;
	}

	public static void MoveAllOfKind(IEnumerable<ItemSlot> slots, ItemSlot clicked, IPlayer player)
	{
		CollectibleObject collectible = clicked.Itemstack.Collectible;
		foreach (ItemSlot item in slots.ToList())
		{
			if (item?.Itemstack?.Collectible != collectible || (item != clicked && SlotLocks.IsLocked(item)))
			{
				continue;
			}
			ItemStackMoveOperation op = new ItemStackMoveOperation(api.World, EnumMouseButton.Left, EnumModifierKey.SHIFT, EnumMergePriority.AutoMerge, item.StackSize)
			{
				ActingPlayer = player
			};
			object[] array = player.InventoryManager.TryTransferAway(item, ref op, onlyPlayerInventory: false);
			if (array != null)
			{
				object[] array2 = array;
				foreach (object obj in array2)
				{
					InventorySync.SendPacket(api, obj);
				}
			}
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(GuiElementItemSlotGridBase), "OnMouseWheel")]
	public static void MouseWheelPostfix(GuiElementItemSlotGridBase __instance, IInventory ___inventory, Action<object> ___SendPacketHandler, ICoreClientAPI api, MouseWheelEventArgs args)
	{
		if (InventoryTweaks.api == null || !config.ShiftWheelMoveOne || args.IsHandled || !ShiftHeld() || !__instance.KeyboardControlEnabled || !__instance.IsPositionInside(api.Input.MouseX, api.Input.MouseY) || __instance.SlotBounds == null || !Survival(api.World.Player))
		{
			return;
		}
		for (int i = 0; i < __instance.SlotBounds.Length && i < __instance.renderedSlots.Count; i++)
		{
			if (!__instance.SlotBounds[i].PointInside(api.Input.MouseX, api.Input.MouseY))
			{
				continue;
			}
			ItemSlot itemSlot = ___inventory[__instance.renderedSlots.GetKeyAtIndex(i)];
			if (itemSlot?.Itemstack != null)
			{
				object obj = ((args.delta > 0) ? PushOne(api.World.Player, itemSlot) : PullOne(api.World.Player, itemSlot));
				if (obj != null)
				{
					if (___SendPacketHandler != null)
					{
						___SendPacketHandler(obj);
					}
					else
					{
						InventorySync.SendPacket(api, obj);
					}
				}
			}
			args.SetHandled();
			break;
		}
	}

	private static object PushOne(IPlayer player, ItemSlot source)
	{
		ItemStackMoveOperation op = new ItemStackMoveOperation(api.World, EnumMouseButton.Left, (EnumModifierKey)0, EnumMergePriority.AutoMerge, 1)
		{
			ActingPlayer = player
		};
		List<ItemSlot> skipSlots = (from s in PlayerSlots(player, "hotbar").Concat(PlayerSlots(player, "backpack"))
			where s.Empty && SlotLocks.IsLocked(s)
			select s).ToList();
		ItemSlot bestSuitedSlot = player.InventoryManager.GetBestSuitedSlot(source, onlyPlayerInventory: false, op, skipSlots);
		if (bestSuitedSlot != null)
		{
			return player.InventoryManager.TryTransferTo(source, bestSuitedSlot, ref op);
		}
		return null;
	}

	private static object PullOne(IPlayer player, ItemSlot target)
	{
		CollectibleObject collectible = target.Itemstack.Collectible;
		IEnumerable<ItemSlot> source = ((!(target.Inventory is InventoryBasePlayer)) ? SourceSlots(player, target) : player.InventoryManager.OpenedInventories.Where((IInventory inv) => !(inv is InventoryBasePlayer) && !inv.TakeLocked).SelectMany((IInventory inv) => inv));
		ItemSlot itemSlot = source.FirstOrDefault((ItemSlot s) => s != null && s != target && s.Itemstack?.Collectible == collectible);
		if (itemSlot == null)
		{
			return null;
		}
		ItemStackMoveOperation op = new ItemStackMoveOperation(api.World, EnumMouseButton.Left, (EnumModifierKey)0, EnumMergePriority.AutoMerge, 1)
		{
			ActingPlayer = player
		};
		return player.InventoryManager.TryTransferTo(itemSlot, target, ref op);
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(BlockEntityCrate), "OnBlockInteractStart")]
	public static void CratePrefix(BlockEntityCrate __instance, IPlayer byPlayer)
	{
		TakeMatching(__instance.Api, __instance.Inventory, byPlayer);
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(BlockEntityItemPile), "OnPlayerInteract")]
	public static void ItemPilePrefix(BlockEntityItemPile __instance, IPlayer byPlayer)
	{
		TakeMatching(__instance.Api, __instance.inventory, byPlayer);
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(BlockEntityGroundStorage), "OnPlayerInteractStart")]
	public static void GroundStoragePrefix(BlockEntityGroundStorage __instance, IPlayer player)
	{
		ItemStack itemStack = player?.InventoryManager?.ActiveHotbarSlot?.Itemstack;
		if (itemStack?.Item is ItemDryGrass)
		{
			InventoryBase inventory = __instance.Inventory;
			if (inventory != null && inventory[0]?.Itemstack?.Item?.CombustibleProps?.SmeltingType == EnumSmeltType.Fire)
			{
				return;
			}
		}
		if (itemStack == null || !itemStack.Collectible.HasBehavior<CollectibleBehaviorGroundStorable>())
		{
			TakeMatching(__instance.Api, __instance.Inventory, player);
		}
	}

	private static void TakeMatching(ICoreAPI side, InventoryBase storage, IPlayer player)
	{
		if (api == null || !config.ShiftClickStorageTakesMatching || side == null || side.Side != EnumAppSide.Client || storage == null || player != api.World.Player)
		{
			return;
		}
		EntityPlayer entity = player.Entity;
		if (entity == null || !entity.Controls.ShiftKey || !Survival(player))
		{
			return;
		}
		ItemSlot hand = player.InventoryManager.ActiveHotbarSlot;
		if (hand == null || SlotLocks.IsLocked(hand))
		{
			return;
		}
		HashSet<CollectibleObject> stored = new HashSet<CollectibleObject>();
		foreach (ItemSlot item in storage)
		{
			if (item?.Itemstack != null)
			{
				stored.Add(item.Itemstack.Collectible);
			}
		}
		if (stored.Count == 0 || (hand.Itemstack != null && stored.Contains(hand.Itemstack.Collectible)))
		{
			return;
		}
		ItemSlot itemSlot = (from s in PlayerSlots(player, "hotbar")
			where s != hand && !s.Empty && !SlotLocks.IsLocked(s) && stored.Contains(s.Itemstack.Collectible)
			select s).FirstOrDefault() ?? (from s in PlayerSlots(player, "backpack")
			where !s.Empty && !SlotLocks.IsLocked(s) && stored.Contains(s.Itemstack.Collectible)
			orderby s.StackSize
			select s).FirstOrDefault();
		if (itemSlot == null)
		{
			return;
		}
		InventoryBase inventory = itemSlot.Inventory;
		if (inventory != null)
		{
			int slotId = inventory.GetSlotId(itemSlot);
			object obj = ((slotId < 0) ? null : inventory.TryFlipItems(slotId, hand));
			if (obj != null)
			{
				InventorySync.SendPacket(api, obj);
			}
		}
	}
}
