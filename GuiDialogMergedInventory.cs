using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

public class GuiDialogMergedInventory : GuiDialogGeneric
{
	private readonly MergedInventory inventory;

	private bool removeQueued;

	// Tilde patch
	// Stable composer name, so ClientSettings keeps the Fixed/Movable position across windows
	private const string DialogKey = "inventoryorganizer-merged";

	// ClientSettings ints, 0 for unset
	private const string ColsKey = "inventoryorganizer-cols";

	private const string RowsKey = "inventoryorganizer-rows";

	// ClientSettings list of collapsed InventoryIDs, per world; an entry goes when its container is expanded
	private static string CollapsedKey(ICoreClientAPI capi) => "inventoryorganizer-collapsed-" + capi.World.SavegameIdentifier;

	private ElementBounds grip;

	private bool addQueued;

	private float scanTimer;

	private int shownCols;

	private int shownRows;

	// (mouse x, mouse y, cols, rows) at the start of a drag
	private (int x, int y, int cols, int rows)? resizing;

	private bool resizedCols;

	private bool resizedRows;

	private ColorPicker picker;
	// Tilde patch ends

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
		// Tilde patch: add chests that came into reach, every 0.5 s
		if (inventory.Live && !addQueued && (scanTimer += dt) >= 0.5f)
		{
			scanTimer = 0f;
			List<BlockEntityGenericTypedContainer> found = Nearby.ChestsInRange(capi, inventory.Dismissed);
			if (found.Count > 0)
			{
				addQueued = true;
				capi.Event.EnqueueMainThreadTask(() =>
				{
					addQueued = false;
					// A closed window's AddRange would still open the chests on the server
					if (IsOpened())
					{
						found.RemoveAll((BlockEntityGenericTypedContainer c) => c.Inventory.HasOpened(capi.World.Player));
						inventory.AddRange(found);
					}
				}, "inventoryorganizer-addchests");
			}
		}
		// Tilde patch ends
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
		// Tilde patch
		List<string> parts = inventory.Parts.Select(((InventoryBase inv, BlockPos pos) x) => x.inv.InventoryID).ToList();
		HashSet<string> collapsed = Collapsed(capi);
		int[] starts = inventory.Boundaries;
		int[] visible = Enumerable.Range(0, parts.Count).Where((int p) => !collapsed.Contains(parts[p])).SelectMany((int p) => Enumerable.Range(starts[p], ((p + 1 < starts.Length) ? starts[p + 1] : count) - starts[p])).ToArray();
		int cols = capi.Settings.Int[ColsKey];
		int maxRows = capi.Settings.Int[RowsKey];
		int num = (cols > 0) ? cols : ((count > 81) ? 18 : 9);
		int num2 = Math.Max(1, (visible.Length + num - 1) / num);
		// A resized height holds even past the content, empty space below
		int rows = (maxRows > 0) ? maxRows : Math.Min(num2, 9);
		shownCols = num;
		shownRows = rows;
		bool savedPos = capi.Gui.GetDialogPosition(DialogKey) != null;
		// Kept across a recompose
		float blockY = SingleComposer?.GetScrollbar("blockscroll")?.CurrentYPosition ?? 0f;
		float slotY = SingleComposer?.GetScrollbar("scrollbar")?.CurrentYPosition ?? 0f;
		// Tilde patch ends
		double innerHeight = (double)inventory.PartsCount * 0.8 * iconSize + unscaledSlotPadding;
		ElementBounds outer = ElementStdBounds.SlotGrid(EnumDialogArea.None, unscaledSlotPadding, unscaledSlotPadding, num, rows);
		ElementBounds inner = ElementStdBounds.SlotGrid(EnumDialogArea.None, 0.0, 0.0, num, num2);
		ScrolledBounds scrolledBounds = new ScrolledBounds(outer, inner, 6.0);
		ScrolledBounds scrolledBounds2 = new ScrolledBounds(unscaledSlotPadding, unscaledSlotPadding, iconSize, innerHeight, scrolledBounds.Height, 0.0);
		// Tilde patch: no offset under a saved position, the title bar would add it to the saved Y
		ElementBounds bounds = scrolledBounds.Outer.ForkBoundingParent(elementToDialogPadding + scrolledBounds2.Width + 10.0, elementToDialogPadding + 30.0, elementToDialogPadding, elementToDialogPadding).WithFixedAlignmentOffset(0.0, savedPos ? 0.0 : -90.0).WithAlignment(EnumDialogArea.CenterBottom);
		// Tilde patch ends
		scrolledBounds2.Outer.ForkBoundingParent(elementToDialogPadding, elementToDialogPadding + 30.0).WithParent(bounds);
		// Tilde patch
		GuiComposer guiComposer = (SingleComposer = capi.Gui.CreateCompo(DialogKey, bounds));
		// Tilde patch ends
		GuiComposer composer = guiComposer;
		GuiElementDialogTitleBar guiElementDialogTitleBar = new GuiElementDialogTitleBar(capi, DialogTitle, composer, CloseAction);
		GuiElementHighlightItemSlotGrid guiElementHighlightItemSlotGrid = new GuiElementHighlightItemSlotGrid(capi, inventory, (object p) =>
		{
			InventorySync.SendPacket(capi, p);
		// Tilde patch
		}, num, scrolledBounds.Inner, inventory.Boundaries, visible);
		// Tilde patch ends
		GuiElementBlockList guiElementBlockList = new GuiElementBlockList(capi, scrolledBounds2.Inner, inventory);
		// Tilde patch
		guiElementBlockList.Collapsed = parts.Select(collapsed.Contains).ToArray();
		Dictionary<string, int> categories = Categories.Load(capi);
		guiElementBlockList.Labels = parts.Select((string p) => categories.TryGetValue(p, out int c) ? Categories.Names[c] : null).ToArray();
		int[] colors = ColorKey.For(capi, parts);
		guiElementBlockList.Colors = guiElementHighlightItemSlotGrid.Colors = colors;
		guiElementBlockList.OnColorClick += (int i) =>
		{
			picker?.TryClose();
			picker = new ColorPicker(capi, parts[i], colors[i], () =>
			{
				if (IsOpened())
				{
					Compose();
				}
			});
			picker.TryOpen();
		};
		guiElementBlockList.OnBlockClick += (int i, EnumMouseButton button) =>
		{
			if (button == EnumMouseButton.Right)
			{
				Categories.Cycle(capi, parts[i]);
			}
			else if (!collapsed.Remove(parts[i]))
			{
				collapsed.Add(parts[i]);
			}
			capi.Settings.Strings[CollapsedKey(capi)] = collapsed.ToList();
			Compose();
		};
		// 18 keeps the grip 2 px clear of the scrolled areas, which sit 20 px in
		grip = ElementBounds.Fixed(EnumDialogArea.RightBottom, 0.0, 0.0, 18.0, 18.0).WithParent(bounds);
		// Tilde patch ends
		guiElementBlockList.OnBlockHover += guiElementHighlightItemSlotGrid.SetHighlight;
		TitleBarAdditions.For(guiElementDialogTitleBar).Activate(capi, this);
		composer.AddShadedDialogBG(ElementBounds.Fill).AddInteractiveElement(guiElementDialogTitleBar).BeginScroll(scrolledBounds2, "blockscroll")
			.AddInteractiveElement(guiElementBlockList, "blocklist")
			.EndScroll()
			.BeginScroll(scrolledBounds, "scrollbar")
			.AddInteractiveElement(guiElementHighlightItemSlotGrid, "slotgrid")
			.EndScroll()
			// Tilde patch
			.AddStaticCustomDraw(grip, DrawGrip)
			// Tilde patch ends
			.Compose()
			.UnfocusOwnElements();
		// Tilde patch
		scrolledBounds2.SetupScrollbar(blockY);
		scrolledBounds.SetupScrollbar(slotY);
		// Tilde patch ends
	}

	// Tilde patch
	public static HashSet<string> Collapsed(ICoreClientAPI capi)
	{
		return new HashSet<string>(capi.Settings.Strings[CollapsedKey(capi)] ?? new List<string>());
	}

	private static void DrawGrip(Context ctx, ImageSurface surface, ElementBounds b)
	{
		double x = b.drawX + b.InnerWidth;
		double y = b.drawY + b.InnerHeight;
		for (int i = 1; i <= 3; i++)
		{
			double d = b.InnerWidth * i / 3.0;
			ctx.MoveTo(x - d, y);
			ctx.LineTo(x, y - d);
		}
		ctx.SetSourceRGBA(1.0, 1.0, 1.0, 0.9);
		ctx.LineWidth = GuiElement.scaled(2.0);
		ctx.Stroke();
	}

	public override void OnMouseDown(MouseEvent args)
	{
		if (!args.Handled && grip.PointInside(args.X, args.Y))
		{
			resizing = (args.X, args.Y, shownCols, shownRows);
			resizedCols = (resizedRows = false);
			args.Handled = true;
			return;
		}
		base.OnMouseDown(args);
	}

	// One step per slot dragged; Compose only when the size changes
	public override void OnMouseMove(MouseEvent args)
	{
		// A mouse-up handled by another dialog never reaches OnMouseUp
		if (resizing != null && !capi.Input.MouseButton.Left)
		{
			resizing = null;
		}
		if (resizing is var (x, y, cols, rows))
		{
			double step = GuiElement.scaled(GuiElementPassiveItemSlot.unscaledSlotSize + GuiElementItemSlotGridBase.unscaledSlotPadding);
			int newCols = GameMath.Clamp(cols + (int)Math.Round((args.X - x) / step), 9, 30);
			int newRows = GameMath.Clamp(rows + (int)Math.Round((args.Y - y) / step), 1, 20);
			// Each axis is untouched until its first whole step, so a click or a one-way drag doesn't pin the other
			resizedCols |= newCols != cols;
			resizedRows |= newRows != rows;
			int oldCols = capi.Settings.Int[ColsKey];
			int oldRows = capi.Settings.Int[RowsKey];
			if (resizedCols)
			{
				capi.Settings.Int[ColsKey] = newCols;
			}
			if (resizedRows)
			{
				capi.Settings.Int[RowsKey] = newRows;
			}
			if (oldCols != capi.Settings.Int[ColsKey] || oldRows != capi.Settings.Int[RowsKey])
			{
				Compose();
			}
			args.Handled = true;
			return;
		}
		base.OnMouseMove(args);
	}

	public override void OnMouseUp(MouseEvent args)
	{
		if (resizing != null)
		{
			resizing = null;
			args.Handled = true;
			return;
		}
		base.OnMouseUp(args);
	}
	// Tilde patch ends

	public override void OnGuiClosed()
	{
		// Tilde patch
		picker?.TryClose();
		// Tilde patch ends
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
