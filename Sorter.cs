using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

public static class Sorter
{
	private class Comparer : IComparer<int>
	{
		private readonly IList<ItemSlot> slots;

		private readonly IComparer<ItemStack> comparer;

		public Comparer(IList<ItemSlot> slots, IComparer<ItemStack> comparer)
		{
			this.slots = slots;
			this.comparer = comparer;
		}

		public int Compare(int x, int y)
		{
			return comparer.Compare(slots[x].Itemstack, slots[y].Itemstack);
		}
	}

	// Tilde patch: skip holds InventoryIDs to leave alone
	private static List<ItemSlot> SortableSlots(IInventory inventory, HashSet<string> skip)
	// Tilde patch ends
	{
		List<ItemSlot> list = new List<ItemSlot>();
		for (int i = 0; i < inventory.Count; i++)
		{
			ItemSlot itemSlot = inventory[i];
			if (itemSlot != null && !(itemSlot is ItemSlotBackpack) && !SlotLocks.IsLocked(itemSlot))
			{
				InventoryBase inventory2 = itemSlot.Inventory;
				// Tilde patch
				if (inventory2 == null || (!inventory2.TakeLocked && !inventory2.PutLocked && skip?.Contains(inventory2.InventoryID) != true))
				// Tilde patch ends
				{
					list.Add(itemSlot);
				}
			}
		}
		return list;
	}

	public static void Sort(this IInventory inventory, IComparer<ItemStack> comparer, ICoreClientAPI api, bool merge = true)
	{
		// Tilde patch: the merged window sorts only its expanded containers
		List<ItemSlot> list = SortableSlots(inventory, (inventory is MergedInventory) ? GuiDialogMergedInventory.Collapsed(api) : null);
		// Tilde patch ends
		int count = list.Count;
		int[] array = Enumerable.Range(0, count).ToArray();
		int[] array2 = array.ToArray();
		// Tilde patch: the merged window routes stacks by container category, group 0 for the rest
		int[] group = new int[count];
		int[] array3 = (inventory is MergedInventory) ? Categories.Route(list, comparer, api, out group) : array.Order(new Comparer(list, comparer)).ToArray();
		// Tilde patch ends
		IClientPlayer player = api.World.Player;
		IPlayerInventoryManager manager = player.InventoryManager;
		for (int i = 0; i < count; i++)
		{
			int num = array3[i];
			int num2 = array[num];
			if (num2 != i)
			{
				ItemSlot itemSlot = list[i];
				ItemSlot itemSlot2 = list[num2];
				bool flag;
				if (itemSlot.Empty)
				{
					flag = itemSlot2.Empty || MoveAll(itemSlot2, itemSlot);
				}
				else
				{
					flag = ((!itemSlot2.Empty) ? Flip(itemSlot2, itemSlot) : MoveAll(itemSlot, itemSlot2));
				}
				if (flag)
				{
					ref int reference = ref array2[i];
					ref int reference2 = ref array2[num2];
					int num3 = array2[num2];
					int num4 = array2[i];
					reference = num3;
					reference2 = num4;
					array[array2[i]] = i;
					array[array2[num2]] = num2;
				}
			}
		}
		if (!merge)
		{
			return;
		}
		// Tilde patch: merge within each group only
		foreach (int g in group.Distinct())
		{
		List<ItemSlot> part = list.Where((ItemSlot _, int i) => group[i] == g).ToList();
		bool flag2 = false;
		int num5 = 0;
		int num6 = 1;
		while (num5 < part.Count - 1 && num6 < part.Count)
		{
			ItemSlot itemSlot3 = part[num5];
			ItemSlot itemSlot4 = part[num6];
		// Tilde patch ends
			if (flag2 && itemSlot3.CanTakeFrom(itemSlot4))
			{
				flag2 = Move(itemSlot4, itemSlot3);
				if (itemSlot4.Empty)
				{
					num6++;
				}
				continue;
			}
			flag2 = true;
			num5++;
			if (num5 >= num6)
			{
				num6 = num5 + 1;
			}
		}
		// Tilde patch: closes the group loop
		}
		// Tilde patch ends
		bool Flip(ItemSlot a, ItemSlot b)
		{
			if (!a.TryFlipWith(b))
			{
				return false;
			}
			SendPacket(a.Inventory.InvNetworkUtil.GetFlipSlotsPacket(b.Inventory, SlotId(b), SlotId(a)));
			return true;
		}
		bool Move(ItemSlot itemSlot5, ItemSlot to)
		{
			int stackSize = itemSlot5.StackSize;
			ItemStackMoveOperation op = new ItemStackMoveOperation(requestedQuantity: itemSlot5.GetRemainingSlotSpace(to.Itemstack), world: api.World, mouseButton: EnumMouseButton.Left, modifiers: (EnumModifierKey)0, currentPriority: EnumMergePriority.AutoMerge)
			{
				ActingPlayer = player
			};
			SendPacket(manager.TryTransferTo(itemSlot5, to, ref op));
			return stackSize != itemSlot5.StackSize;
		}
		bool MoveAll(ItemSlot from, ItemSlot to)
		{
			Move(from, to);
			return from.Empty;
		}
		void SendPacket(object obj)
		{
			InventorySync.SendPacket(api, obj);
		}
		static int SlotId(ItemSlot slot)
		{
			return slot.Inventory.GetSlotId(slot);
		}
	}
}
