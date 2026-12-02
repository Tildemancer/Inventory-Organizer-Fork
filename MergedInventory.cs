using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

public class MergedInventory : InventoryBase
{
	// Tilde patch: was private, for NearbyStrip's ChestStack
	public class IncludedInventory
	// Tilde patch ends
	{
		private readonly MergedInventory parent;

		private readonly ICoreClientAPI api;

		private readonly string title;

		private readonly int cols;

		public readonly InventoryBase Inventory;

		public readonly BlockEntity Entity;

		public readonly int BagSlot = -1;

		public readonly ItemStack IconStack;

		public int Start;

		public int Count;

		public bool ViewOnly;

		private bool prevTakeLocked;

		private bool prevPutLocked;

		private bool locked;

		public bool IsBag => BagSlot >= 0;

		private int PacketOffset
		{
			get
			{
				if (!IsBag)
				{
					return 0;
				}
				return BagSlot << 16;
			}
		}

		public int End => Start + Count;

		public BlockPos Position => Entity.Pos;

		public bool Gone
		{
			get
			{
				if (api.World.BlockAccessor.GetBlockEntity(Position) == Entity)
				{
					if (IsBag)
					{
						return !GroundBags.HasBag((BlockEntityGroundStorage)Entity, BagSlot);
					}
					return false;
				}
				return true;
			}
		}

		public IncludedInventory(MergedInventory parent, BlockEntityOpenableContainer source, ICoreClientAPI api, int start)
		{
			this.parent = parent;
			this.api = api;
			Entity = source;
			Inventory = source.Inventory;
			Start = start;
			Count = Inventory.Count;
			title = source.GetDialogTitle();
			cols = source.FindColumns();
			IconStack = ChestStack(source);
			Attach();
		}

		private IncludedInventory(MergedInventory parent, GuiDialogBlockEntityInventory source, ICoreClientAPI api, int start)
		{
			this.parent = parent;
			this.api = api;
			Inventory = source.Inventory;
			Entity = api.World.BlockAccessor.GetBlockEntity(source.BlockEntityPosition);
			Start = start;
			Count = Inventory.Count;
			title = source.DialogTitle;
			cols = Entity.FindColumns();
			IconStack = ChestStack(Entity);
			Attach();
		}

		public IncludedInventory(MergedInventory parent, BlockEntityGroundStorage be, int slot, InventoryBase inv, ICoreClientAPI api, int start, bool viewOnly)
		{
			this.parent = parent;
			this.api = api;
			Entity = be;
			BagSlot = slot;
			Inventory = inv;
			Start = start;
			Count = Inventory.Count;
			title = GroundBags.Title(GroundBags.Workspace(be, slot));
			cols = 4;
			ItemStack itemStack = be.Inventory[slot].Itemstack?.Clone();
			if (itemStack != null)
			{
				itemStack.StackSize = 1;
			}
			IconStack = itemStack ?? new ItemStack(be.Block);
			ViewOnly = viewOnly;
			if (ViewOnly)
			{
				Lock();
			}
			else
			{
				int offset = PacketOffset;
				BlockPos pos = be.Pos;
				InventorySync.SetSender(inv, (object p) =>
				{
					api.Network.SendBlockEntityPacketWithOffset(pos.X, pos.InternalY, pos.Z, offset, p);
				});
			}
			Attach();
		}

		public static IncludedInventory FromDialog(MergedInventory parent, GuiDialogBlockEntityInventory source, ICoreClientAPI api, int start)
		{
			if (GroundBags.IsBagInventory(source.Inventory) && api.World.BlockAccessor.GetBlockEntity(source.BlockEntityPosition) is BlockEntityGroundStorage blockEntityGroundStorage)
			{
				bool viewOnly = GroundBags.TakeMovedViewOnly(source.Inventory) || GroundBags.NoAccess(api, blockEntityGroundStorage.Pos);
				return new IncludedInventory(parent, blockEntityGroundStorage, source.packetIdOffset >> 16, source.Inventory, api, start, viewOnly);
			}
			return new IncludedInventory(parent, source, api, start);
		}

		// Tilde patch: was private, for NearbyStrip
		public static ItemStack ChestStack(BlockEntity entity)
		// Tilde patch ends
		{
			ItemStack itemStack = new ItemStack(entity.Block);
			if (entity is BlockEntityGenericTypedContainer blockEntityGenericTypedContainer)
			{
				itemStack.Attributes.SetString("type", blockEntityGenericTypedContainer.type);
			}
			return itemStack;
		}

		private void Lock()
		{
			if (!locked)
			{
				locked = true;
				prevTakeLocked = Inventory.TakeLocked;
				prevPutLocked = Inventory.PutLocked;
				Inventory.TakeLocked = true;
				Inventory.PutLocked = true;
			}
		}

		private void Attach()
		{
			Inventory.SlotModified += SlotModified;
			Inventory.SlotNotified += SlotNotified;
			Inventory.OnInventoryClosed += InventoryClosed;
		}

		public void Detach()
		{
			Inventory.SlotModified -= SlotModified;
			Inventory.SlotNotified -= SlotNotified;
			Inventory.OnInventoryClosed -= InventoryClosed;
			if (locked)
			{
				locked = false;
				Inventory.TakeLocked = prevTakeLocked;
				Inventory.PutLocked = prevPutLocked;
			}
			if (IsBag)
			{
				InventorySync.SetSender(Inventory, null);
			}
			api.World.Player.InventoryManager.CloseInventory(Inventory);
		}

		public int GetSlotId(ItemSlot slot)
		{
			int slotId = Inventory.GetSlotId(slot);
			if (slotId < 0)
			{
				return -1;
			}
			return slotId + Start;
		}

		public void Open()
		{
			IClientPlayer player = api.World.Player;
			if (!IsBag)
			{
				ViewOnly = GroundBags.NoAccess(api, Position);
			}
			if (!Inventory.HasOpened(player))
			{
				player.InventoryManager.OpenInventory(Inventory);
				if (!ViewOnly)
				{
					api.Network.SendBlockEntityPacket(Position, 1000 + PacketOffset);
				}
			}
			if (ViewOnly)
			{
				Lock();
			}
			else
			{
				InventorySync.RequestContents(api, Inventory, Position);
			}
		}

		public void Close()
		{
			Detach();
			InventorySync.Forget(Inventory);
			if (!ViewOnly)
			{
				api.Network.SendBlockEntityPacket(Position, 1001 + PacketOffset);
			}
		}

		public int UpdateCount(int start)
		{
			Count = Inventory.Count;
			Start = start;
			return End;
		}

		public void ReopenDialog()
		{
			Detach();
			if (IsBag)
			{
				BlockEntityGroundStorage be = (BlockEntityGroundStorage)Entity;
				if (ViewOnly)
				{
					GroundBags.OpenViewOnly(api, be, BagSlot);
				}
				else
				{
					GroundBags.OpenDialog(api, be, BagSlot, Inventory);
				}
			}
			else
			{
				GuiDialogBlockEntityInventory guiDialogBlockEntityInventory = new GuiDialogBlockEntityInventory(title, Inventory, Position, cols, api);
				SetEntityDialog(Entity, guiDialogBlockEntityInventory);
				guiDialogBlockEntityInventory.TryOpen();
			}
		}

		private void SlotModified(int slotId)
		{
			parent.DidModifyItemSlot(Inventory[slotId]);
		}

		private void SlotNotified(int slotId)
		{
			parent.PerformNotifySlot(slotId);
		}

		private void InventoryClosed(IPlayer player)
		{
			if (player == api.World.Player)
			{
				parent.Remove(this);
			}
		}
	}

	private static int lastID;

	private static long lastPacketTime;

	private static int lastPacketId;

	private static MergedInventory current;

	private static GuiDialogMergedInventory dialog;

	private readonly ICoreClientAPI api;

	private readonly List<IncludedInventory> parts;

	private int count;

	// Tilde patch
	public bool Live;

	public readonly HashSet<BlockPos> Dismissed = new HashSet<BlockPos>();
	// Tilde patch ends

	public override ItemSlot this[int slotId]
	{
		get
		{
			return Find(ref slotId)?.Inventory[slotId];
		}
		set
		{
		}
	}

	public IEnumerable<(InventoryBase inv, BlockPos pos)> Parts => parts.Select((IncludedInventory x) => (Inventory: x.Inventory, Position: x.Position)).ToList();

	public IEnumerable<(ItemStack stack, BlockEntity entity)> PartIcons => parts.Select((IncludedInventory x) => (IconStack: x.IconStack, Entity: x.Entity)).ToList();

	public int[] Boundaries => parts.Select((IncludedInventory x) => x.Start).ToArray();

	public override bool TakeLocked => false;

	public override bool PutLocked => false;

	public override int Count => count;

	public int PartsCount => parts.Count;

	public override bool IsDirty => parts.Any((IncludedInventory x) => x.Inventory.DirtySlots.Count > 0);

	public static void MergeFromDialog(GuiDialogBlockEntityInventory source, ICoreClientAPI api)
	{
		DropStaleState(api);
		if (current == null)
		{
			current = new MergedInventory(api);
		}
		current.AddFromDialog(source);
	}

	// Tilde patch
	public static void MergeOne(BlockEntityOpenableContainer container, ICoreClientAPI api)
	{
		DropStaleState(api);
		if (current == null)
		{
			current = new MergedInventory(api);
		}
		current.Dismissed.Remove(container.Pos);
		current.Add(container);
	}
	// Tilde patch ends

	public static void MergeRange(IEnumerable<BlockEntityOpenableContainer> containers, ICoreClientAPI api)
	{
		DropStaleState(api);
		if (current != null)
		{
			current.Close(api.World.Player);
		}
		current = new MergedInventory(api);
		// Tilde patch
		current.Live = true;
		// Tilde patch ends
		current.AddRange(containers);
	}

	private static void UpdateDialog(ICoreClientAPI api)
	{
		if (dialog == null)
		{
			dialog = new GuiDialogMergedInventory(Lang.Get("inventoryorganizer:title"), current, api);
			dialog.TryOpen();
		}
		else
		{
			dialog.Compose();
		}
	}

	public static void ResetStatic()
	{
		current = null;
		dialog = null;
		lastPacketTime = 0L;
		lastPacketId = 0;
	}

	private static void DropStaleState(ICoreClientAPI liveApi)
	{
		if (current != null && (dialog == null || !dialog.IsOpened()))
		{
			if (liveApi != null && current.api == liveApi && liveApi.World?.Player != null)
			{
				current.Close(liveApi.World.Player);
			}
			ResetStatic();
		}
	}

	// Tilde patch: 1.23 packets come as SerializedData
	public static bool OnServerPacket(BlockEntityOpenableContainer container, int id, SerializedData data)
	// Tilde patch ends
	{
		DropStaleState(container.Api as ICoreClientAPI);
		ICoreClientAPI coreClientAPI = container.Api as ICoreClientAPI;
		EntityControls entityControls = ((coreClientAPI != null) ? coreClientAPI.InWorldControls() : null);
		bool flag = entityControls != null && (entityControls.ShiftKey || entityControls.CtrlKey);
		if (current != null)
		{
			if (!flag)
			{
				return current.HandleServerPacket(container, id, data);
			}
			return false;
		}
		if (flag)
		{
			if (current == null)
			{
				current = new MergedInventory(coreClientAPI);
			}
			if (current.HandleServerPacket(container, id, data))
			{
				UpdateDialog(coreClientAPI);
				return true;
			}
		}
		return false;
	}

	// Tilde patch: 1.23 packets come as SerializedData
	public static bool OnBagServerPacket(ICoreClientAPI api, BlockEntityGroundStorage be, int slot, InventoryBase inv, SerializedData data)
	// Tilde patch ends
	{
		DropStaleState(api);
		bool flag = GroundBags.TakeExpected(api, be.Pos, slot);
		bool flag2 = api.InWorldControls()?.ShiftKey ?? false;
		if (!flag && current != null == flag2)
		{
			return false;
		}
		if (current != null)
		{
			int num = current.Find(inv);
			if (num >= 0)
			{
				current.Remove(num, reopen: false);
				return true;
			}
		}
		try
		{
			BlockEntityContainerOpen blockEntityContainerOpen = BlockEntityContainerOpen.FromBytes(data);
			if (blockEntityContainerOpen?.Tree != null)
			{
				inv.FromTreeAttributes(blockEntityContainerOpen.Tree);
				inv.ResolveBlocksOrItems();
			}
		}
		catch (Exception ex)
		{
			api.Logger.Warning("[InventoryOrganizer] Could not apply bag contents from server: {0}", ex.Message);
		}
		if (current == null)
		{
			current = new MergedInventory(api);
		}
		current.AddBag(be, slot, inv, viewOnly: false);
		return true;
	}

	public static void JoinViewOnlyBag(ICoreClientAPI api, BlockEntityGroundStorage be, int slot)
	{
		InventoryBase inventoryBase = GroundBags.LoadInventory(be, slot);
		if (inventoryBase != null)
		{
			DropStaleState(api);
			if (current == null)
			{
				current = new MergedInventory(api);
			}
			current.AddBag(be, slot, inventoryBase, viewOnly: true);
		}
	}

	private void AddBag(BlockEntityGroundStorage be, int slot, InventoryBase inv, bool viewOnly)
	{
		int num = parts.Count;
		AddPart(new IncludedInventory(this, be, slot, inv, api, count, viewOnly), open: true);
		if (parts.Count != num)
		{
			UpdateDialog(api);
		}
	}

	public bool IsGone(int index)
	{
		if (index >= 0 && index < parts.Count)
		{
			return parts[index].Gone;
		}
		return false;
	}

	public MergedInventory(ICoreClientAPI api)
		: base("mergedinventory", $"{++lastID}", api)
	{
		parts = new List<IncludedInventory>();
		count = 0;
		this.api = api;
	}

	public void AddFromDialog(GuiDialogBlockEntityInventory source)
	{
		AddPart(IncludedInventory.FromDialog(this, source, api, count), open: false);
		UpdateDialog(api);
	}

	public void Add(BlockEntityOpenableContainer container)
	{
		AddPart(new IncludedInventory(this, container, api, count), open: true);
		UpdateDialog(api);
	}

	public void AddRange(IEnumerable<BlockEntityOpenableContainer> containers)
	{
		int num = count;
		foreach (BlockEntityOpenableContainer container in containers)
		{
			AddPart(new IncludedInventory(this, container, api, count), open: true);
		}
		if (count != num)
		{
			UpdateDialog(api);
		}
	}

	private void AddPart(IncludedInventory part, bool open)
	{
		if (Find(part.Inventory) < 0)
		{
			parts.Add(part);
			count += part.Count;
			if (open)
			{
				part.Open();
			}
		}
	}

	public void Remove(int index, bool reopen)
	{
		IncludedInventory includedInventory = parts[index];
		// Tilde patch
		Dismiss(includedInventory);
		// Tilde patch ends
		parts.RemoveAt(index);
		UpdateParts();
		if (reopen)
		{
			includedInventory.ReopenDialog();
		}
		else
		{
			includedInventory.Close();
		}
	}

	private void Remove(IncludedInventory removed)
	{
		// Tilde patch
		Dismiss(removed);
		// Tilde patch ends
		parts.Remove(removed);
		UpdateParts();
		removed.Detach();
	}

	// Tilde patch
	// A removal in reach (close, detach, right-click, timeout) keeps the chest out of Live adds; leaving reach doesn't
	private void Dismiss(IncludedInventory part)
	{
		if (Reach.InRange(api, part.Position, 0.25f))
		{
			Dismissed.Add(part.Position.Copy());
		}
	}
	// Tilde patch ends

	private void UpdateParts()
	{
		if (parts.Count == 0)
		{
			dialog?.TryClose();
			api.World.Player.InventoryManager.CloseInventory(this);
		}
		else
		{
			UpdateCount();
			dialog?.Compose();
		}
	}

	// Tilde patch: 1.23 packets come as SerializedData
	private bool HandleServerPacket(BlockEntityOpenableContainer container, int id, SerializedData data)
	// Tilde patch ends
	{
		long inWorldEllapsedMilliseconds = api.InWorldEllapsedMilliseconds;
		if (inWorldEllapsedMilliseconds - lastPacketTime < 10 && id == lastPacketId)
		{
			return true;
		}
		lastPacketTime = inWorldEllapsedMilliseconds;
		lastPacketId = id;
		if (id == 5000)
		{
			id = (container.Inventory.HasOpened(api.World.Player) ? 1001 : 1000);
			if (id == 1000)
			{
				ApplyOpenPacket(container, data);
			}
		}
		bool flag;
		switch (id)
		{
		case 1000:
			Add(container);
			flag = true;
			break;
		case 1001:
			flag = CloseIfPresent(container.Inventory);
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			lastPacketTime = 0L;
		}
		return flag;
	}

	// Tilde patch: 1.23 packets come as SerializedData
	private void ApplyOpenPacket(BlockEntityOpenableContainer container, SerializedData data)
	{
		if (data.RawData.IsEmpty)
		// Tilde patch ends
		{
			return;
		}
		try
		{
			BlockEntityContainerOpen blockEntityContainerOpen = BlockEntityContainerOpen.FromBytes(data);
			if (blockEntityContainerOpen?.Tree != null)
			{
				container.Inventory.FromTreeAttributes(blockEntityContainerOpen.Tree);
				container.Inventory.ResolveBlocksOrItems();
			}
		}
		catch (Exception ex)
		{
			api.Logger.Warning("[InventoryOrganizer] Could not apply container contents from server: {0}", ex.Message);
		}
	}

	private bool CloseIfPresent(InventoryBase inventory)
	{
		int num = Find(inventory);
		bool flag = num >= 0;
		if (flag)
		{
			Remove(num, reopen: false);
		}
		return flag;
	}

	public void Reorder(int from, int to)
	{
		IncludedInventory value = parts[from];
		if (to > from)
		{
			for (int i = from; i < to; i++)
			{
				parts[i] = parts[i + 1];
			}
		}
		else
		{
			for (int num = from; num > to; num--)
			{
				parts[num] = parts[num - 1];
			}
		}
		parts[to] = value;
		UpdateCount();
		UpdateDialog(api);
	}

	private void UpdateCount()
	{
		count = 0;
		foreach (IncludedInventory part in parts)
		{
			count = part.UpdateCount(count);
		}
	}

	private int Find(InventoryBase inventory)
	{
		for (int i = 0; i < parts.Count; i++)
		{
			if (parts[i].Inventory == inventory)
			{
				return i;
			}
		}
		return -1;
	}

	private IncludedInventory Find(ref int slotId)
	{
		int num = 0;
		int num2 = parts.Count - 1;
		while (num <= num2)
		{
			int num3 = (num + num2) / 2;
			IncludedInventory includedInventory = parts[num3];
			if (slotId < includedInventory.Start)
			{
				num2 = num3 - 1;
				continue;
			}
			if (slotId >= includedInventory.End)
			{
				num = num3 + 1;
				continue;
			}
			slotId -= includedInventory.Start;
			return includedInventory;
		}
		return null;
	}

	public override int GetSlotId(ItemSlot slot)
	{
		return (from x in parts
			select x.GetSlotId(slot) into x
			where x >= 0
			select x).Append(-1).First();
	}

	public override object ActivateSlot(int slotId, ItemSlot sourceSlot, ref ItemStackMoveOperation op)
	{
		ItemSlot itemSlot = this[slotId];
		if (itemSlot?.Itemstack != null && !itemSlot.Itemstack.Collectible.IsLiquid() && InventoryTweaks.WantsMoveAll(this, sourceSlot, op))
		{
			InventoryTweaks.MoveAllOfKind(parts.Where((IncludedInventory p) => !p.ViewOnly && !p.Inventory.TakeLocked).SelectMany((IncludedInventory p) => p.Inventory), itemSlot, op.ActingPlayer ?? (Api as ICoreClientAPI)?.World.Player);
			return null;
		}
		IncludedInventory includedInventory = Find(ref slotId);
		if (includedInventory == null || includedInventory.ViewOnly)
		{
			return null;
		}
		return includedInventory.Inventory.ActivateSlot(slotId, sourceSlot, ref op);
	}

	public override void MarkSlotDirty(int slotId)
	{
		base.MarkSlotDirty(slotId);
		Find(ref slotId)?.Inventory.MarkSlotDirty(slotId);
	}

	public void Split()
	{
		parts.ForEach((IncludedInventory x) =>
		{
			x.ReopenDialog();
		});
		parts.Clear();
		UpdateParts();
	}

	public override object Close(IPlayer player)
	{
		current = null;
		dialog = null;
		parts.ForEach((IncludedInventory x) =>
		{
			x.Close();
		});
		base.Close(player);
		return null;
	}

	public override void FromTreeAttributes(ITreeAttribute tree)
	{
	}

	public override void ToTreeAttributes(ITreeAttribute tree)
	{
	}

	private static void SetEntityDialog(BlockEntity entity, GuiDialogBlockEntity dialog)
	{
		if (entity is BlockEntityOpenableContainer root)
		{
			Traverse.Create(root).Field<GuiDialogBlockEntity>("invDialog").Value = dialog;
		}
	}
}
