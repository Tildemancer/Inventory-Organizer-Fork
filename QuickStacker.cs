using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

public static class QuickStacker
{
	private static readonly string[] PlayerInventories = new string[2] { "hotbar", "backpack" };

	public static void QuickStack(ICoreClientAPI api, InventoryBase inventory)
	{
		RunSynced(api, inventory, (ICoreClientAPI a, InventoryBase inv) =>
		{
			Deposit(a, inv, all: false);
		});
	}

	public static void DepositAll(ICoreClientAPI api, InventoryBase inventory)
	{
		RunSynced(api, inventory, (ICoreClientAPI a, InventoryBase inv) =>
		{
			Deposit(a, inv, all: true);
		});
	}

	public static void Restock(ICoreClientAPI api, InventoryBase inventory)
	{
		RunSynced(api, inventory, Refill);
	}

	public static void TakeAll(ICoreClientAPI api, InventoryBase inventory)
	{
		RunSynced(api, inventory, Withdraw);
	}

	private static void RunSynced(ICoreClientAPI api, InventoryBase inventory, Action<ICoreClientAPI, InventoryBase> action)
	{
		InventorySync.RunWhenSynced(api, inventory, () =>
		{
			if (api.World.Player?.InventoryManager != null)
			{
				action(api, inventory);
			}
			InventorySync.RequestContents(api, inventory);
		});
	}

	private static List<InventoryBase> Containers(ICoreClientAPI api, InventoryBase inventory, bool put)
	{
		return (from c in InventorySync.Containers(api, inventory)
			select c.inv into inv
			where inv != null && !(put ? inv.PutLocked : inv.TakeLocked)
			select inv).ToList();
	}

	private static List<ItemSlot> PlayerSlots(IPlayerInventoryManager manager)
	{
		List<ItemSlot> list = new List<ItemSlot>();
		string[] playerInventories = PlayerInventories;
		foreach (string inventoryClassName in playerInventories)
		{
			if (!(manager.GetOwnInventory(inventoryClassName) is InventoryBase inventoryBase))
			{
				continue;
			}
			foreach (ItemSlot item in inventoryBase)
			{
				if (item != null && !(item is ItemSlotOffhand) && !(item is ItemSlotBackpack))
				{
					list.Add(item);
				}
			}
		}
		return list;
	}

	private static void Deposit(ICoreClientAPI api, InventoryBase inventory, bool all)
	{
		IPlayerInventoryManager inventoryManager = api.World.Player.InventoryManager;
		List<InventoryBase> list = Containers(api, inventory, put: true);
		if (list.Count == 0)
		{
			return;
		}
		HashSet<AssetLocation> hashSet = new HashSet<AssetLocation>();
		foreach (InventoryBase item in list)
		{
			foreach (ItemSlot item2 in item)
			{
				if (item2?.Itemstack != null)
				{
					hashSet.Add(item2.Itemstack.Collectible.Code);
				}
			}
		}
		if (!all && hashSet.Count == 0)
		{
			return;
		}
		foreach (ItemSlot item3 in PlayerSlots(inventoryManager))
		{
			if (!item3.Empty && !SlotLocks.IsLocked(item3) && (all || hashSet.Contains(item3.Itemstack.Collectible.Code)))
			{
				Transfer(api, item3, list, new List<ItemSlot>());
			}
		}
	}

	private static void Withdraw(ICoreClientAPI api, InventoryBase inventory)
	{
		IPlayerInventoryManager manager = api.World.Player.InventoryManager;
		List<InventoryBase> list = (from name in PlayerInventories
			select manager.GetOwnInventory(name) as InventoryBase into inv
			where inv != null
			select inv).ToList();
		List<ItemSlot> list2 = new List<ItemSlot>();
		foreach (InventoryBase item in list)
		{
			foreach (ItemSlot item2 in item)
			{
				if (item2 is ItemSlotOffhand || item2 is ItemSlotBackpack || (item2.Empty && SlotLocks.IsLocked(item2)))
				{
					list2.Add(item2);
				}
			}
		}
		foreach (InventoryBase item3 in Containers(api, inventory, put: false))
		{
			foreach (ItemSlot item4 in item3.ToList())
			{
				if (item4 != null && !item4.Empty)
				{
					Transfer(api, item4, list, new List<ItemSlot>(list2));
				}
			}
		}
	}

	private static void Refill(ICoreClientAPI api, InventoryBase inventory)
	{
		IPlayer player = api.World.Player;
		IPlayerInventoryManager inventoryManager = player.InventoryManager;
		List<ItemSlot> list = (from slot in Containers(api, inventory, put: false).SelectMany((InventoryBase inv) => inv)
			where slot != null
			select slot).ToList();
		foreach (ItemSlot item in PlayerSlots(inventoryManager))
		{
			foreach (ItemSlot item2 in list)
			{
				int num = Space(item);
				if (num <= 0)
				{
					break;
				}
				if (!item2.Empty && item.CanTakeFrom(item2))
				{
					Move(api, player, item2, item, num);
				}
			}
		}
	}

	private static int Space(ItemSlot slot)
	{
		if (slot.Empty)
		{
			return 0;
		}
		return Math.Min(slot.MaxSlotStackSize, slot.Itemstack.Collectible.MaxStackSize) - slot.StackSize;
	}

	private static void Transfer(ICoreClientAPI api, ItemSlot source, List<InventoryBase> targets, List<ItemSlot> skip)
	{
		IPlayer player = api.World.Player;
		int num = 0;
		while (!source.Empty && num < 1000)
		{
			ItemSlot itemSlot = null;
			float num2 = 0f;
			foreach (InventoryBase target in targets)
			{
				WeightedSlot bestSuitedSlot = target.GetBestSuitedSlot(source, null, skip);
				if (bestSuitedSlot?.slot != null && (itemSlot == null || bestSuitedSlot.weight > num2))
				{
					itemSlot = bestSuitedSlot.slot;
					num2 = bestSuitedSlot.weight;
				}
			}
			if (itemSlot == null)
			{
				break;
			}
			if (!Move(api, player, source, itemSlot, source.StackSize))
			{
				skip.Add(itemSlot);
			}
			num++;
		}
	}

	private static bool Move(ICoreClientAPI api, IPlayer player, ItemSlot source, ItemSlot target, int quantity)
	{
		int stackSize = source.StackSize;
		ItemStackMoveOperation op = new ItemStackMoveOperation(api.World, EnumMouseButton.Left, (EnumModifierKey)0, EnumMergePriority.AutoMerge, quantity)
		{
			ActingPlayer = player
		};
		object obj = player.InventoryManager.TryTransferTo(source, target, ref op);
		if (obj != null)
		{
			InventorySync.SendPacket(api, obj);
		}
		if (!source.Empty)
		{
			return source.StackSize != stackSize;
		}
		return true;
	}
}
