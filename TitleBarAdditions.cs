using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Cairo;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Util;
using Vintagestory.Client.NoObf;
using Vintagestory.GameContent;

public class TitleBarAdditions
{
	private class Icon
	{
		public readonly Action OnMouseUp;

		public readonly Rectangled rect = new Rectangled();

		private readonly Action<Context, double, double, double, double, double[]> icon;

		private readonly HoverText tooltip;

		private LoadedTexture hover;

		private LoadedTexture armedTexture;

		private LoadedTexture doneTexture;

		private long doneUntil;

		private readonly string normalTooltip;

		public bool Armed { get; private set; }

		public Icon(Action<Context, double, double, double, double, double[]> icon, Action onMouseUp, ICoreClientAPI api, string tooltip = null)
		{
			this.icon = icon;
			OnMouseUp = onMouseUp;
			hover = new LoadedTexture(api);
			armedTexture = new LoadedTexture(api);
			doneTexture = new LoadedTexture(api);
			normalTooltip = tooltip;
			if (tooltip != null)
			{
				this.tooltip = new HoverText(api, tooltip);
			}
		}

		public void SetArmed(bool armed, string armedTooltip = null)
		{
			Armed = armed;
			if (tooltip != null)
			{
				tooltip.Text = ((armed && armedTooltip != null) ? armedTooltip : normalTooltip);
			}
		}

		public void FlashDone(ICoreClientAPI api, int durationMs = 400)
		{
			doneUntil = api.ElapsedMilliseconds + durationMs;
		}

		private LoadedTexture StateTexture(ICoreClientAPI api)
		{
			if (!Armed)
			{
				if (api.ElapsedMilliseconds >= doneUntil)
				{
					return null;
				}
				return doneTexture;
			}
			return armedTexture;
		}

		public void RenderArmed(ElementBounds bounds, ICoreClientAPI api)
		{
			LoadedTexture loadedTexture = StateTexture(api);
			if (loadedTexture != null && loadedTexture.TextureId != 0)
			{
				api.Render.Render2DTexturePremultipliedAlpha(loadedTexture.TextureId, bounds.absX + rect.X, bounds.absY + rect.Y, rect.Width, rect.Height, 150f);
			}
		}

		public void Place(ref double x, double y, double size)
		{
			rect.X = x;
			rect.Y = y;
			rect.Width = size;
			rect.Height = size;
			x -= size + GuiElement.scaled(4.0);
		}

		public void Compose(Context ctx)
		{
			Icons.Draw(ctx, icon, rect);
			Icons.MakeTexture(ref hover, Icons.DrawHover, icon, (int)rect.Width);
			Icons.MakeTexture(ref armedTexture, Icons.DrawArmed, icon, (int)rect.Width);
			Icons.MakeTexture(ref doneTexture, Icons.DrawDone, icon, (int)rect.Width);
		}

		public bool Hit(double x, double y, float? deltaTime)
		{
			bool flag = rect.PointInside(x, y);
			if (deltaTime.HasValue)
			{
				tooltip?.Render(flag, deltaTime.Value);
			}
			return flag;
		}

		public void Hover(ElementBounds bounds, ICoreClientAPI api)
		{
			if (StateTexture(api) == null)
			{
				api.Render.Render2DTexturePremultipliedAlpha(hover.TextureId, bounds.absX + rect.X, bounds.absY + rect.Y, rect.Width, rect.Height, 200f);
			}
		}

		public void Dispose()
		{
			hover.Dispose();
			armedTexture.Dispose();
			doneTexture.Dispose();
			tooltip?.Dispose();
		}
	}

	private class Search
	{
		private readonly GuiDialog dialog;

		private readonly InventoryBase inventory;

		private readonly ICoreClientAPI api;

		private GuiElementTextInput textField;

		private LoadedTexture textStatic;

		private bool visible;

		private readonly Dictionary<int, string> dummyDict = new Dictionary<int, string>();

		public Search(GuiDialog dialog, InventoryBase inventory, ICoreClientAPI api)
		{
			this.dialog = dialog;
			this.inventory = inventory;
			this.api = api;
			textStatic = new LoadedTexture(api);
		}

		public void TextChanged(string text)
		{
			for (int i = dummyDict.Count; i < inventory.Count; i++)
			{
				dummyDict[i] = null;
			}
			GuiComposer guiComposer = dialog.SingleComposer ?? dialog.Composers["maininventory"];
			GuiElementItemSlotGridBase guiElementItemSlotGridBase = (guiComposer.GetElement("slotgrid") ?? guiComposer.GetElement("slots")) as GuiElementItemSlotGridBase;
			if (text != null && text.Length > 0)
			{
				guiElementItemSlotGridBase?.FilterItemsBySearchText(text ?? "", null, dummyDict);
			}
			else
			{
				// Tilde patch
				(guiElementItemSlotGridBase as GuiElementItemSlotGrid)?.DetermineAvailableSlots((guiElementItemSlotGridBase as GuiElementHighlightItemSlotGrid)?.Visible);
				// Tilde patch ends
				(guiElementItemSlotGridBase as GuiElementItemSlotGridExcl)?.ComposeElements(null, null);
			}
			(guiElementItemSlotGridBase as GuiElementHighlightItemSlotGrid)?.ComposeOutlines();
		}

		public void Compose(ElementBounds parent, ImageSurface parentSurface, Icon find)
		{
			float gUIScale = RuntimeEnv.GUIScale;
			double num = find.rect.Height / (double)gUIScale;
			double num2 = Math.Round(1.4 * num);
			double num3 = 4.0 * num2;
			double num4 = find.rect.X / (double)gUIScale - num3 - 3.0;
			double num5 = find.rect.Y / (double)gUIScale - (num2 - num) / 2.0 + 1.0;
			ElementBounds elementBounds = ElementBounds.Fixed(0.0, 0.0, num3, num2).WithParent(parent);
			textField = new GuiElementTextInput(api, elementBounds, TextChanged, CairoFont.WhiteSmallText());
			textField.SetMaxLines(1);
			Icons.MakeContext((int)num3, (int)num2, out var context, out var surface);
			Pattern pattern = Icons.CopyFrom(parentSurface, num4, num5);
			context.SetSource(pattern);
			context.Paint();
			surface.BlurFull(1.7);
			pattern.Dispose();
			textField.ComposeElements(context, surface);
			api.Gui.LoadOrUpdateCairoTexture(surface, linearMag: true, ref textStatic);
			elementBounds.fixedX = num4;
			elementBounds.fixedY = num5;
			textField.ComposeElements(context, surface);
			surface.Dispose();
			context.Dispose();
		}

		public void Toggle()
		{
			visible = !visible;
			if (visible)
			{
				textField.OnFocusGained();
				return;
			}
			textField.SetValue("");
			textField.OnFocusGained();
		}

		public void OnMouseUp(MouseEvent args)
		{
			if (visible)
			{
				textField.OnMouseUp(api, args);
			}
		}

		public void OnMouseDown(MouseEvent args)
		{
			if (visible)
			{
				textField.OnMouseDown(api, args);
				if (textField.IsPositionInside(args.X, args.Y))
				{
					textField.OnFocusGained();
				}
				else
				{
					textField.OnFocusLost();
				}
			}
		}

		public void OnMouseMove(MouseEvent args)
		{
			if (visible)
			{
				textField.OnMouseMove(api, args);
			}
		}

		public void OnKeyDown(KeyEvent args)
		{
			if (visible)
			{
				textField.OnKeyDown(api, args);
			}
		}

		public void OnKeyPress(KeyEvent args)
		{
			if (visible)
			{
				textField.OnKeyPress(api, args);
			}
		}

		public void Render(float deltaTime)
		{
			if (visible)
			{
				ElementBounds bounds = textField.Bounds;
				api.Render.Render2DTexturePremultipliedAlpha(textStatic.TextureId, bounds.renderX, bounds.renderY, bounds.OuterWidth, bounds.OuterHeight);
				textField.RenderInteractiveElements(deltaTime);
			}
		}

		public void Dispose()
		{
			textStatic.Dispose();
			textField.Dispose();
		}
	}

	private static readonly ConditionalWeakTable<GuiElementDialogTitleBar, TitleBarAdditions> table = new ConditionalWeakTable<GuiElementDialogTitleBar, TitleBarAdditions>();

	private readonly GuiElementDialogTitleBar bar;

	private List<Icon> icons;

	private Search search;

	private ICoreClientAPI api;

	private InventoryBase inventory;

	private GuiDialogBlockEntityInventory dialog;

	private InventoryBase customSender;

	private Icon sortIcon;

	private string fullTitle;

	public static TitleBarAdditions For(GuiElementDialogTitleBar titleBar)
	{
		return table.GetValue(titleBar, (GuiElementDialogTitleBar x) => new TitleBarAdditions(x));
	}

	public TitleBarAdditions(GuiElementDialogTitleBar bar)
	{
		this.bar = bar;
	}

	public void Activate(ICoreClientAPI api, GuiDialog dialog)
	{
		if (dialog is GuiDialogBlockEntityInventory guiDialogBlockEntityInventory)
		{
			this.dialog = guiDialogBlockEntityInventory;
			Activate(api, guiDialogBlockEntityInventory.Inventory, dialog);
			AddTransferIcons();
			if (inventory.TakeLocked && inventory.PutLocked)
			{
				return;
			}
			bool flag = InventorySync.ContainerPos(api, guiDialogBlockEntityInventory.Inventory) != null;
			if (flag || GroundBags.IsBagInventory(guiDialogBlockEntityInventory.Inventory))
			{
				icons.Insert(0, new Icon(Icons.Merge, Merge, api, Lang.Get("inventoryorganizer:merge")));
			}
			if (!flag)
			{
				GuiDialogBlockEntityInventory d = guiDialogBlockEntityInventory;
				customSender = inventory;
				InventorySync.SetSender(inventory, (object p) =>
				{
					api.Network.SendBlockEntityPacketWithOffset(d.BlockEntityPosition.X, d.BlockEntityPosition.InternalY, d.BlockEntityPosition.Z, d.packetIdOffset, p);
				});
			}
			return;
		}
		GuiDialogCreatureContents creature = dialog as GuiDialogCreatureContents;
		if (creature != null && Traverse.Create(dialog).Field("inv").GetValue() is InventoryBase inv)
		{
			Activate(api, inv, dialog);
			customSender = inv;
			InventorySync.SetSender(inv, (object p) =>
			{
				if (Traverse.Create(creature).Field("owningEntity").GetValue() is Entity entity)
				{
					api.Network.SendEntityPacketWithOffset(entity.EntityId, creature.packetIdOffset, p);
				}
			});
			AddTransferIcons();
		}
		else if (dialog is GuiDialogInventory && api.World.Player.InventoryManager.GetOwnInventory("backpack") is InventoryBase inventoryBase)
		{
			Activate(api, inventoryBase, dialog);
		}
	}

	private void AddTransferIcons()
	{
		bool flag = !inventory.PutLocked;
		bool flag2 = !inventory.TakeLocked;
		if (!flag || !flag2)
		{
			icons.Remove(sortIcon);
		}
		if (flag2)
		{
			icons.Insert(0, new Icon(Icons.Restock, Restock, api, Lang.Get("inventoryorganizer:restock")));
		}
		if (flag)
		{
			icons.Insert(0, new Icon(Icons.QuickStack, QuickStack, api, Lang.Get("inventoryorganizer:quickstack")));
		}
	}

	public void Activate(ICoreClientAPI api, GuiDialogMergedInventory dialog)
	{
		Activate(api, dialog.Inventory, dialog);
		icons.Insert(0, new Icon(Icons.Split, DetachAll, api, Lang.Get("inventoryorganizer:detachall")));
		icons.Insert(1, new Icon(Icons.QuickStack, QuickStack, api, Lang.Get("inventoryorganizer:quickstack")));
		icons.Insert(2, new Icon(Icons.Restock, Restock, api, Lang.Get("inventoryorganizer:restock")));
	}

	public void Activate(ICoreClientAPI api, InventoryBase inventory, GuiDialog dialog)
	{
		this.api = api;
		this.inventory = inventory;
		search = new Search(dialog, inventory, api);
		sortIcon = new Icon(Icons.Sort, Sort, api, Lang.Get("inventoryorganizer:sort"));
		icons = new List<Icon>
		{
			sortIcon,
			new Icon(Icons.Find, Find, api, Lang.Get("inventoryorganizer:find"))
		};
	}

	private void Merge()
	{
		if (api.ModifierDown(Modifier.Shift))
		{
			api.OpenedGuis.OfType<GuiDialogBlockEntityInventory>().ToList().Foreach(MoveToMerged);
		}
		else
		{
			MoveToMerged(dialog);
		}
	}

	private void DetachAll()
	{
		(inventory as MergedInventory)?.Split();
	}

	private void Sort()
	{
		Comparer comparer;
		if (api.ModifierDown(Modifier.Control))
		{
			comparer = Comparer.TypeName;
		}
		else
		{
			comparer = (api.ModifierDown(Modifier.Shift) ? Comparer.Name : Comparer.Code);
		}
		SortNow(inventory, comparer);
	}

	private void SortNow(InventoryBase inv, Comparer comparer)
	{
		InventorySync.RunWhenSynced(api, inv, () =>
		{
			inv.Sort(comparer, api);
			InventorySync.RequestContents(api, inv);
			sortIcon.FlashDone(api);
		});
	}

	private void QuickStack()
	{
		if (api.ModifierDown(Modifier.Shift))
		{
			QuickStacker.DepositAll(api, inventory);
		}
		else
		{
			QuickStacker.QuickStack(api, inventory);
		}
	}

	private void Restock()
	{
		if (api.ModifierDown(Modifier.Shift))
		{
			QuickStacker.TakeAll(api, inventory);
		}
		else
		{
			QuickStacker.Restock(api, inventory);
		}
	}

	private void Find()
	{
		search.Toggle();
	}

	private void MoveToMerged(GuiDialogBlockEntityInventory dialog)
	{
		if (Patch_ChestDialog.BlockCloseInventory(dialog.TryClose))
		{
			MergedInventory.MergeFromDialog(dialog, api);
		}
	}

	public void FitTitle(Context ctx, ref string text)
	{
		if (api == null || icons == null || icons.Count == 0 || text == null)
		{
			return;
		}
		if (fullTitle == null)
		{
			fullTitle = text;
		}
		bar.Bounds.CalcWorldBounds();
		double num = bar.Bounds.OuterWidth - GuiElement.scaled(GuiElementDialogTitleBar.unscaledCloseIconSize) - GuiElement.scaled(GuiElementDialogTitleBar.unscaledCloseIconSize + 2) - GuiElement.scaled(20.0);
		double num2 = Math.Round(0.8 * GuiElement.scaled(GuiElementDialogTitleBar.unscaledCloseIconSize));
		double num3 = num - num2 - GuiElement.scaled(8.0) - (double)(icons.Count - 1) * (num2 + 4.0 + GuiElement.scaled(4.0)) - GuiElement.scaled(GuiStyle.ElementToDialogPadding) - GuiElement.scaled(4.0);
		bar.Font.SetupContext(ctx);
		string text2 = fullTitle;
		if (bar.Font.GetTextExtents(text2).Width > num3)
		{
			string text3 = text2.TrimEnd();
			while (text3.Length > 0 && bar.Font.GetTextExtents(text3 + "…").Width > num3)
			{
				text3 = text3.Substring(0, text3.Length - 1).TrimEnd();
			}
			text2 = ((text3.Length > 0) ? (text3 + "…") : "");
		}
		text = text2;
	}

	public void Compose(Context ctx, ImageSurface surface, Rectangled menuIconRect)
	{
		if (api == null)
		{
			return;
		}
		double num = Math.Round(0.8 * GuiElement.scaled(GuiElementDialogTitleBar.unscaledCloseIconSize));
		double x = menuIconRect.X - num - GuiElement.scaled(8.0);
		double y = menuIconRect.Y + (menuIconRect.Height + 1.0 - num) / 2.0;
		num += 4.0;
		foreach (Icon icon in icons)
		{
			icon.Place(ref x, y, num);
			icon.Compose(ctx);
		}
		Search search = this.search;
		ElementBounds bounds = bar.Bounds;
		List<Icon> list = icons;
		search.Compose(bounds, surface, list[list.Count - 1]);
	}

	public void Dispose()
	{
		if (api == null)
		{
			return;
		}
		foreach (Icon icon in icons)
		{
			icon.Dispose();
		}
		search.Dispose();
		if (customSender != null)
		{
			InventorySync.SetSender(customSender, null);
			customSender = null;
		}
	}

	public void Render(float deltaTime)
	{
		if (api == null)
		{
			return;
		}
		ElementBounds bounds = bar.Bounds;
		foreach (Icon icon in icons)
		{
			icon.RenderArmed(bounds, api);
		}
		CheckMouseHit((Icon icon) =>
		{
			icon.Hover(bounds, api);
		}, deltaTime);
		search.Render(deltaTime);
	}

	public void OnMouseUp(MouseEvent args)
	{
		if (api != null)
		{
			if (CheckMouseHit((Icon icon) =>
			{
				icon.OnMouseUp();
			}))
			{
				args.Handled = true;
			}
			search.OnMouseUp(args);
		}
	}

	public void OnMouseDown(MouseEvent args)
	{
		if (api != null)
		{
			search.OnMouseDown(args);
		}
	}

	public void OnMouseMove(MouseEvent args)
	{
		if (api != null)
		{
			search.OnMouseMove(args);
		}
	}

	public void OnKeyDown(KeyEvent args)
	{
		if (api != null)
		{
			search.OnKeyDown(args);
		}
	}

	public void OnKeyPress(KeyEvent args)
	{
		if (api != null)
		{
			search.OnKeyPress(args);
		}
	}

	private bool CheckMouseHit(Action<Icon> onHit, float? deltaTime = null)
	{
		ElementBounds bounds = bar.Bounds;
		double x = (double)api.Input.MouseX - bounds.absX;
		double y = (double)api.Input.MouseY - bounds.absY;
		foreach (Icon icon in icons)
		{
			if (icon.Hit(x, y, deltaTime))
			{
				onHit(icon);
				return true;
			}
		}
		return false;
	}
}
