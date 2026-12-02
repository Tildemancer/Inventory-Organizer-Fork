using System;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

public class GuiDialogMergedInventory : GuiDialogGeneric
{
	private readonly MergedInventory inventory;

	private bool removeQueued;

	public InventoryBase Inventory => inventory;

	public override bool PrefersUngrabbedMouse => false;

	public override double DrawOrder => 0.21;

	public GuiDialogMergedInventory(string title, MergedInventory inventory, ICoreClientAPI capi)
		: base(title, capi)
	{
		this.inventory = inventory;
		Compose();
	}

	public override void OnFinalizeFrame(float dt)
	{
		base.OnFinalizeFrame(dt);
		if (removeQueued || FindUnreachable().Length == 0)
		{
			return;
		}
		removeQueued = true;
		capi.Event.EnqueueMainThreadTask(() =>
		{
			removeQueued = false;
			int[] array = FindUnreachable();
			for (int i = 0; i < array.Length; i++)
			{
				inventory.Remove(array[i], reopen: false);
			}
		}, "inventoryorganizer-closechests");
	}

	private int[] FindUnreachable()
	{
		return (from x in inventory.Parts.Select(((InventoryBase inv, BlockPos pos) part, int i) => (part: part, i: i))
			where !Reach.InRange(capi, x.part.pos, 0.25f) || InventorySync.IsTimedOut(x.part.inv) || inventory.IsGone(x.i)
			select x.i).Reverse().ToArray();
	}

	public void Compose()
	{
		double elementToDialogPadding = GuiStyle.ElementToDialogPadding;
		double unscaledSlotPadding = GuiElementItemSlotGridBase.unscaledSlotPadding;
		double iconSize = GuiElementBlockList.IconSize;
		int count = inventory.Count;
		int num = ((count > 81) ? 18 : 9);
		int num2 = (count + num - 1) / num;
		int rows = Math.Min(num2, 9);
		double innerHeight = (double)inventory.PartsCount * 0.8 * iconSize + unscaledSlotPadding;
		ElementBounds outer = ElementStdBounds.SlotGrid(EnumDialogArea.None, unscaledSlotPadding, unscaledSlotPadding, num, rows);
		ElementBounds inner = ElementStdBounds.SlotGrid(EnumDialogArea.None, 0.0, 0.0, num, num2);
		ScrolledBounds scrolledBounds = new ScrolledBounds(outer, inner, 6.0);
		ScrolledBounds scrolledBounds2 = new ScrolledBounds(unscaledSlotPadding, unscaledSlotPadding, iconSize, innerHeight, scrolledBounds.Height, 0.0);
		ElementBounds bounds = scrolledBounds.Outer.ForkBoundingParent(elementToDialogPadding + scrolledBounds2.Width + 10.0, elementToDialogPadding + 30.0, elementToDialogPadding, elementToDialogPadding).WithFixedAlignmentOffset(0.0, -90.0).WithAlignment(EnumDialogArea.CenterBottom);
		scrolledBounds2.Outer.ForkBoundingParent(elementToDialogPadding, elementToDialogPadding + 30.0).WithParent(bounds);
		GuiComposer guiComposer = (SingleComposer = capi.Gui.CreateCompo(inventory.InventoryID, bounds));
		GuiComposer composer = guiComposer;
		GuiElementDialogTitleBar guiElementDialogTitleBar = new GuiElementDialogTitleBar(capi, DialogTitle, composer, CloseAction);
		GuiElementHighlightItemSlotGrid guiElementHighlightItemSlotGrid = new GuiElementHighlightItemSlotGrid(capi, inventory, (object p) =>
		{
			InventorySync.SendPacket(capi, p);
		}, num, scrolledBounds.Inner, inventory.Boundaries);
		GuiElementBlockList guiElementBlockList = new GuiElementBlockList(capi, scrolledBounds2.Inner, inventory);
		guiElementBlockList.OnBlockHover += guiElementHighlightItemSlotGrid.SetHighlight;
		TitleBarAdditions.For(guiElementDialogTitleBar).Activate(capi, this);
		composer.AddShadedDialogBG(ElementBounds.Fill).AddInteractiveElement(guiElementDialogTitleBar).BeginScroll(scrolledBounds2, "blockscroll")
			.AddInteractiveElement(guiElementBlockList, "blocklist")
			.EndScroll()
			.BeginScroll(scrolledBounds, "scrollbar")
			.AddInteractiveElement(guiElementHighlightItemSlotGrid, "slotgrid")
			.EndScroll()
			.Compose()
			.UnfocusOwnElements();
		scrolledBounds2.SetupScrollbar();
		scrolledBounds.SetupScrollbar();
	}

	public override void OnGuiClosed()
	{
		inventory.Close(capi.World.Player);
		Dispose();
	}

	public override void OnGuiOpened()
	{
		inventory.Open(capi.World.Player);
	}

	private void CloseAction()
	{
		TryClose();
	}
}
