// Tilde patch: whole file
using System;
using System.Collections.Generic;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.Client.NoObf;
using Vintagestory.GameContent;

public static class Nearby
{
	// The chest half of Main.OpenAll's walk, minus skip
	public static List<BlockEntityGenericTypedContainer> ChestsInRange(ICoreClientAPI api, HashSet<BlockPos> skip)
	{
		IClientPlayer player = api.World.Player;
		float range = player.WorldData.PickingRange;
		Vec3d eye = Reach.EyePos(player);
		int r = (int)Math.Ceiling(range) + 1;
		int dim = player.Entity.Pos.Dimension;
		int x0 = (int)Math.Floor(eye.X);
		int y0 = (int)Math.Floor(eye.Y);
		int z0 = (int)Math.Floor(eye.Z);
		IBlockAccessor accessor = api.World.BlockAccessor;
		BlockPos pos = new BlockPos(dim);
		List<BlockEntityGenericTypedContainer> found = new List<BlockEntityGenericTypedContainer>();
		accessor.WalkBlocks(new BlockPos(x0 - r, y0 - r, z0 - r, dim), new BlockPos(x0 + r, y0 + r, z0 + r, dim), (Block b, int x, int y, int z) =>
		{
			pos.Set(x, y, z);
			if (accessor.GetBlockEntity(pos) is BlockEntityGenericTypedContainer chest && !chest.Inventory.HasOpened(player) && !skip.Contains(pos) && Reach.DistanceTo(api, pos) <= range)
			{
				found.Add(chest);
			}
		});
		return found;
	}
}

// Chests in reach beside the survival inventory; a click adds one to the merged window
[HarmonyPatch]
public class NearbyStrip : GuiDialog
{
	private static NearbyStrip strip;

	private static readonly HashSet<BlockPos> NoSkip = new HashSet<BlockPos>();

	private readonly DummySlot slot = new DummySlot();

	private readonly HoverText tooltip;

	private List<BlockEntityGenericTypedContainer> chests = new List<BlockEntityGenericTypedContainer>();

	private ItemStack[] icons = new ItemStack[0];

	private GuiDialogInventory owner;

	private float scanTimer;

	private int perCol = 1;

	// (count, perCol) of the composed background
	private (int, int) composed;

	private static double Step => GuiElementPassiveItemSlot.unscaledSlotSize + GuiElementItemSlotGridBase.unscaledSlotPadding;

	private static double Pad => GuiStyle.ElementToDialogPadding / 2.0;

	public override string ToggleKeyCombinationCode => null;

	public override bool PrefersUngrabbedMouse => false;

	public override bool Focusable => false;

	public override bool ShouldReceiveMouseEvents()
	{
		return chests.Count > 0 && IsOpened();
	}

	private NearbyStrip(ICoreClientAPI capi)
		: base(capi)
	{
		tooltip = new HoverText(capi, "");
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(GuiDialogInventory), "OnGuiOpened")]
	public static void InventoryOpened(GuiDialogInventory __instance, ICoreClientAPI ___capi)
	{
		if (strip?.capi != ___capi)
		{
			strip = new NearbyStrip(___capi);
		}
		strip.owner = __instance;
		if (strip.Inv() == null)
		{
			return;
		}
		strip.scanTimer = 0.5f;
		strip.TryOpen(withFocus: false);
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(GuiDialogInventory), "OnGuiClosed")]
	public static void InventoryClosed()
	{
		strip?.TryClose();
	}

	// Survival inventory composer; vanilla replaces it when the backpack size or game mode changes
	private GuiComposer Inv()
	{
		GuiComposer main = owner.Composers["maininventory"];
		if (main?.DialogName != "inventory-backpack")
		{
			return null;
		}
		return main;
	}

	private void Scan()
	{
		GuiComposer inv = Inv();
		if (inv == null)
		{
			chests.Clear();
			return;
		}
		chests = Nearby.ChestsInRange(capi, NoSkip);
		icons = chests.ConvertAll((BlockEntityGenericTypedContainer c) => MergedInventory.IncludedInventory.ChestStack(c)).ToArray();
		perCol = Math.Max(1, (int)((inv.Bounds.OuterHeight / RuntimeEnv.GUIScale - 2.0 * Pad) / Step));
		if (composed == (chests.Count, perCol))
		{
			return;
		}
		composed = (chests.Count, perCol);
		int cols = (chests.Count + perCol - 1) / perCol;
		int rows = Math.Min(chests.Count, perCol);
		ElementBounds bounds = ElementBounds.Fixed(0.0, 0.0, cols * Step + 2.0 * Pad, rows * Step + 2.0 * Pad);
		SingleComposer = capi.Gui.CreateCompo("inventoryorganizer-nearby", bounds).AddShadedDialogBG(ElementBounds.Fill, withTitleBar: false).Compose();
	}

	// (x, y) of icon i's top left, in screen pixels
	private (double x, double y) IconPos(int i)
	{
		ElementBounds b = SingleComposer.Bounds;
		return (b.renderX + GuiElement.scaled(Pad + i / perCol * Step), b.renderY + GuiElement.scaled(Pad + i % perCol * Step));
	}

	private int HoveredIcon(int mx, int my)
	{
		double size = GuiElement.scaled(Step);
		for (int i = 0; i < chests.Count; i++)
		{
			var (x, y) = IconPos(i);
			if (mx >= x && mx < x + size && my >= y && my < y + size)
			{
				return i;
			}
		}
		return -1;
	}

	public override void OnRenderGUI(float deltaTime)
	{
		if ((scanTimer += deltaTime) >= 0.5f)
		{
			scanTimer = 0f;
			Scan();
		}
		GuiComposer inv = Inv();
		if (inv == null || chests.Count == 0)
		{
			return;
		}
		// Left of the inventory, top aligned; it can be moved while open
		ElementBounds b = SingleComposer.Bounds;
		double fx = inv.Bounds.absX / RuntimeEnv.GUIScale - b.fixedWidth - 4.0;
		double fy = inv.Bounds.absY / RuntimeEnv.GUIScale;
		if (b.fixedX != fx || b.fixedY != fy)
		{
			b.fixedX = fx;
			b.fixedY = fy;
			b.CalcWorldBounds();
		}
		base.OnRenderGUI(deltaTime);
		int hovered = HoveredIcon(capi.Input.MouseX, capi.Input.MouseY);
		double half = GuiElement.scaled(Step) / 2.0;
		for (int i = 0; i < chests.Count; i++)
		{
			var (x, y) = IconPos(i);
			slot.Itemstack = icons[i];
			capi.Render.RenderItemstackToGui(slot, x + half, y + half, 100.0, (float)(half * ((i == hovered) ? 0.9 : 0.75)), -1, shading: true, rotate: false, showStackSize: false);
		}
		if (hovered >= 0)
		{
			tooltip.Text = chests[hovered].GetDialogTitle();
		}
		tooltip.Render(hovered >= 0, deltaTime);
	}

	public override void OnMouseDown(MouseEvent args)
	{
		int i = HoveredIcon(args.X, args.Y);
		if (i < 0)
		{
			base.OnMouseDown(args);
			return;
		}
		args.Handled = true;
		MergedInventory.MergeOne(chests[i], capi);
		Scan();
	}

	public override void Dispose()
	{
		base.Dispose();
		tooltip.Dispose();
	}
}
