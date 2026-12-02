using System;
using System.Collections.Generic;
using System.Linq;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

public class GuiElementBlockList : GuiElement
{
	private struct HoverIcon(ICoreClientAPI capi, string tooltip)
	{
		private readonly ICoreClientAPI api = capi;

		private bool tooltipRendered = false;

		public Rectangled Rect = null;

		public LoadedTexture Icon = new LoadedTexture(capi);

		public LoadedTexture Hover = new LoadedTexture(capi);

		public readonly HoverText Tooltip = new HoverText(capi, tooltip);

		public void EnsureTooltipRendered(float deltaTime)
		{
			if (!tooltipRendered)
			{
				Tooltip.Render(inside: false, deltaTime);
			}
			tooltipRendered = false;
		}

		public void Render(double x, double y, float deltaTime)
		{
			RenderTexture(Icon, x, y);
			if (Rect.PointInside((double)api.Input.MouseX - x, (double)api.Input.MouseY - y))
			{
				RenderTexture(Hover, x, y);
				Tooltip.Render(inside: true, deltaTime);
				tooltipRendered = true;
			}
		}

		public void DisposeTextures()
		{
			Icon.Dispose();
			Hover.Dispose();
		}

		private readonly void RenderTexture(LoadedTexture texture, double x, double y)
		{
			api.Render.Render2DTexturePremultipliedAlpha(texture.TextureId, x + Rect.X, y + Rect.Y, Rect.Width, Rect.Height, 200f);
		}
	}

	public static readonly double IconSize = 1.6 * GuiElementPassiveItemSlot.unscaledSlotSize;

	public static readonly double DragDistance = 6.0;

	public static readonly double DragWidthPct = 0.9;

	private readonly List<(ItemStack stack, BlockEntity entity)> blocks;

	private readonly MergedInventory inventory;

	private readonly DummySlot dummySlot = new DummySlot();

	private readonly Rectangled boundsRect = new Rectangled();

	private readonly BlockHighlight highlight;

	private HoverIcon close;

	private HoverIcon split;

	private Rectangled dragRect;

	private LoadedTexture dragLine;

	private int hoveredIndex = -1;

	private int dragFrom = -1;

	private int dragTo = -1;

	private double mouseDownX = -1.0;

	private double mouseDownY = -1.0;

	private float deltaTime;

	public event Action<int> OnBlockHover;

	// Tilde patch
	public event Action<int, EnumMouseButton> OnBlockClick;

	public bool[] Collapsed;

	// Category names, null for none
	public string[] Labels;

	private LoadedTexture[] labels = new LoadedTexture[0];

	private int clicked = -1;

	// Color key square, top left of each icon; a click on it raises OnColorClick
	public event Action<int> OnColorClick;

	public int[] Colors;

	private Rectangled swatchRect;

	private LoadedTexture swatch;
	// Tilde patch ends

	public GuiElementBlockList(ICoreClientAPI capi, ElementBounds bounds, MergedInventory inventory)
		: base(capi, bounds)
	{
		blocks = inventory.PartIcons.ToList();
		close = new HoverIcon(capi, Lang.Get("inventoryorganizer:close"));
		split = new HoverIcon(capi, Lang.Get("inventoryorganizer:detach"));
		dragLine = new LoadedTexture(capi);
		// Tilde patch
		swatch = new LoadedTexture(capi);
		// Tilde patch ends
		highlight = new BlockHighlight(capi);
		this.inventory = inventory;
	}

	public override void ComposeElements(Context unusedCtx, ImageSurface unusedSurface)
	{
		DisposeTextures();
		double num = GuiElement.scaled(IconSize);
		int num2 = (int)Math.Round(num / 8.0 + 4.0);
		double num3 = GuiElement.scaled(2.0);
		close.Rect = new Rectangled(num - (double)num2 - num3, num3, num2, num2);
		Icons.MakeTexture(ref close.Icon, Icons.Draw, Icons.Cross, num2, white: false);
		Icons.MakeTexture(ref close.Hover, Icons.DrawCloseHover, Icons.Cross, num2, white: false);
		split.Rect = new Rectangled(close.Rect.X - (double)num2 - num3, num3, num2, num2);
		Icons.MakeTexture(ref split.Icon, Icons.Draw, Icons.Split, num2, white: false);
		Icons.MakeTexture(ref split.Hover, Icons.DrawHover, Icons.Split, num2, white: false);
		double num4 = Bounds.OuterWidth * DragWidthPct;
		double num5 = Bounds.OuterWidth * (1.0 - DragWidthPct) / 2.0;
		dragRect = new Rectangled(num5 - 2.0, -0.05 * num4 - 2.0, num4 + 4.0, 0.1 * num4 + 4.0);
		Icons.MakeTexture(ref dragLine, Icons.Draw, Icons.Divider, (int)dragRect.Width, (int)dragRect.Height, white: false);
		// Tilde patch
		labels = Labels.Select((string l) => (l == null) ? null : api.Gui.TextTexture.GenTextTexture(l, CairoFont.WhiteDetailText())).ToArray();
		// Tilde patch ends
		// Tilde patch: white, tinted per container when rendered
		swatchRect = new Rectangled(num3, num3, num2, num2);
		Icons.MakeTexture(ref swatch, (Context ctx) =>
		{
			GuiElement.RoundRectangle(ctx, 1.0, 1.0, num2 - 2, num2 - 2, 2.0);
			ctx.SetSourceRGBA(1.0, 1.0, 1.0, 1.0);
			ctx.FillPreserve();
			ctx.SetSourceRGBA(0.0, 0.0, 0.0, 0.6);
			ctx.LineWidth = 1.0;
			ctx.Stroke();
		}, num2, num2);
		// Tilde patch ends
	}

	private void ForEachBlock(Action<int, double, Rectangled, double, double, bool> action, double mx = -1.0, double my = -1.0)
	{
		if (mx < 0.0)
		{
			mx = api.Input.MouseX;
		}
		if (my < 0.0)
		{
			my = api.Input.MouseY;
		}
		double num = GuiElement.scaled(IconSize);
		Rectangled rectangled = new Rectangled(Bounds.renderX, Bounds.renderY, num, 0.8 * num);
		for (int i = 0; i < blocks.Count; i++)
		{
			bool arg = rectangled.PointInside(mx, my);
			action(i, num, rectangled, mx, my, arg);
			rectangled.Y += rectangled.Height;
		}
	}

	public override void OnMouseMove(ICoreClientAPI api, MouseEvent args)
	{
		base.OnMouseMove(api, args);
		if (mouseDownX >= 0.0)
		{
			double num = (double)api.Input.MouseX - mouseDownX;
			double num2 = (double)api.Input.MouseY - mouseDownY;
			if (num * num + num2 * num2 >= DragDistance * DragDistance)
			{
				ForEachBlock(SetDragging, mouseDownX, mouseDownY);
				mouseDownX = (mouseDownY = -1.0);
			}
		}
	}

	private void SetDragging(int i, double size, Rectangled rect, double mx, double my, bool inside)
	{
		if (inside)
		{
			dragFrom = i;
		}
	}

	public override void OnMouseUp(ICoreClientAPI api, MouseEvent args)
	{
		base.OnMouseUpOnElement(api, args);
		ForEachBlock(OnMouseUp);
		if (dragFrom >= 0 && dragTo >= 0 && dragFrom != dragTo)
		{
			inventory.Reorder(dragFrom, dragTo);
		}
		dragFrom = (dragTo = -1);
		mouseDownX = (mouseDownY = -1.0);
		// Tilde patch: after the reset, Compose replaces this element
		if (clicked >= 0)
		{
			int i = clicked;
			clicked = -1;
			OnBlockClick?.Invoke(i, args.Button);
		}
		// Tilde patch ends
	}

	private void OnMouseUp(int i, double size, Rectangled rect, double mx, double my, bool inside)
	{
		if (dragFrom >= 0)
		{
			var (x, num) = boundsRect.ClosestInside(mx, my);
			if (IsOverBlock(rect, i, x, num))
			{
				bool flag = num <= rect.Y + rect.Height / 2.0;
				dragTo = i + ((!flag) ? 1 : 0);
				if (dragTo > dragFrom)
				{
					dragTo--;
				}
			}
		}
		else
		{
			bool flag2 = close.Rect.PointInside(mx - rect.X, my - rect.Y);
			bool flag3 = split.Rect.PointInside(mx - rect.X, my - rect.Y);
			if (flag2 | flag3)
			{
				inventory.Remove(i, flag3);
			}
			// Tilde patch
			// mouseDownX holds only for a press on this icon that didn't start a drag
			else if (swatchRect.PointInside(mx - rect.X, my - rect.Y) && mouseDownX >= 0.0)
			{
				OnColorClick?.Invoke(i);
			}
			else if (inside && mouseDownX >= 0.0)
			{
				clicked = i;
			}
			// Tilde patch ends
		}
	}

	public override void OnMouseDownOnElement(ICoreClientAPI api, MouseEvent args)
	{
		base.OnMouseUpOnElement(api, args);
		dragFrom = (dragTo = -1);
		ForEachBlock(OnMouseDown);
	}

	private void OnMouseDown(int i, double size, Rectangled rect, double mx, double my, bool inside)
	{
		if (inside)
		{
			bool flag = close.Rect.PointInside(mx - rect.X, my - rect.Y);
			bool flag2 = split.Rect.PointInside(mx - rect.X, my - rect.Y);
			if (!flag && !flag2)
			{
				mouseDownX = mx;
				mouseDownY = my;
			}
		}
	}

	public override void RenderInteractiveElements(float deltaTime)
	{
		base.RenderInteractiveElements(deltaTime);
		boundsRect.X = Bounds.renderX;
		boundsRect.Y = Bounds.renderY;
		boundsRect.Width = Bounds.OuterWidth;
		boundsRect.Height = Bounds.OuterHeight;
		int num = hoveredIndex;
		hoveredIndex = -1;
		this.deltaTime = deltaTime;
		ForEachBlock(Render);
		if (num != hoveredIndex)
		{
			OnBlockHover?.Invoke(hoveredIndex);
			highlight.Entity = ((hoveredIndex >= 0) ? blocks[hoveredIndex].entity : null);
		}
		close.EnsureTooltipRendered(deltaTime);
		split.EnsureTooltipRendered(deltaTime);
	}

	private void Render(int i, double size, Rectangled rect, double mx, double my, bool inside)
	{
		bool num = inside && dragFrom < 0;
		float num2 = (float)(size / 2.0);
		if (num)
		{
			hoveredIndex = i;
			num2 *= 1.25f;
		}
		// Tilde patch
		if (Collapsed[i])
		{
			num2 *= 0.6f;
		}
		// Tilde patch ends
		(double, double) tuple = boundsRect.ClosestInside(mx, my);
		double num3 = tuple.Item1;
		double num4 = tuple.Item2;
		double posZ = 200.0;
		if (dragFrom != i)
		{
			if (dragFrom >= 0 && IsOverBlock(rect, i, num3, num4))
			{
				bool flag = num4 <= rect.Y + rect.Height / 2.0;
				double num5 = (flag ? rect.Y : (rect.Y + rect.Height));
				double num6 = (((i == 0) & flag) ? 0.0 : (-0.08));
				api.Render.Render2DTexturePremultipliedAlpha(dragLine.TextureId, rect.X + dragRect.X, num5 + num6 * size, dragRect.Width, dragRect.Height);
			}
			num3 = rect.X + 0.48 * size;
			num4 = rect.Y + 0.4 * size;
			posZ = 100.0;
		}
		dummySlot.Itemstack = blocks[i].stack;
		api.Render.RenderItemstackToGui(dummySlot, num3, num4, posZ, num2, -1, shading: true, rotate: false, showStackSize: false);
		// Tilde patch
		if (labels[i] is LoadedTexture label)
		{
			api.Render.Render2DTexturePremultipliedAlpha(label.TextureId, rect.X + GuiElement.scaled(2.0), rect.Y + rect.Height - label.Height, label.Width, label.Height, 300f);
		}
		api.Render.Render2DTexturePremultipliedAlpha(swatch.TextureId, rect.X + swatchRect.X, rect.Y + swatchRect.Y, swatchRect.Width, swatchRect.Height, 200f, ColorKey.Tint[Colors[i]]);
		// Tilde patch ends
		if (num)
		{
			close.Render(rect.X, rect.Y, deltaTime);
			split.Render(rect.X, rect.Y, deltaTime);
		}
	}

	private bool IsOverBlock(Rectangled rect, int index, double x, double y)
	{
		Rectangled rectangled = ((index == blocks.Count - 1) ? boundsRect : rect);
		if (x >= rect.X && x <= rect.X + rect.Width && y >= rect.Y)
		{
			return y <= rectangled.Y + rectangled.Height;
		}
		return false;
	}

	public override void Dispose()
	{
		base.Dispose();
		highlight.Dispose();
		close.Tooltip.Dispose();
		split.Tooltip.Dispose();
		DisposeTextures();
	}

	private void DisposeTextures()
	{
		close.DisposeTextures();
		split.DisposeTextures();
		dragLine.Dispose();
		// Tilde patch
		foreach (LoadedTexture label in labels)
		{
			label?.Dispose();
		}
		swatch.Dispose();
		// Tilde patch ends
	}
}
