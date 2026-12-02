using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Cairo;
using HarmonyLib;
using OpenTK.Graphics.OpenGL;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;

[HarmonyPatch]
public static class SlotLocks
{
	private class Config
	{
		public List<string> Locked = new List<string>();
	}

	[HarmonyPatch]
	public static class Patch_DropItem
	{
		public static MethodBase TargetMethod()
		{
			return AccessTools.Method("Vintagestory.Client.NoObf.ClientPlayerInventoryManager:DropItem", new Type[2]
			{
				typeof(ItemSlot),
				typeof(bool)
			});
		}

		public static bool Prefix(ItemSlot slot, ref bool __result)
		{
			if (!IsLocked(slot))
			{
				InventoryTweaks.NoteDrop(slot);
				return true;
			}
			__result = false;
			api?.TriggerIngameError(typeof(SlotLocks), "inventoryorganizer-lockeddrop", Lang.Get("inventoryorganizer:lockeddrop"));
			return false;
		}
	}

	public const string FileName = "inventoryorganizer-locks.json";

	private const string OldFileName = "chestorganizerreborn-locks.json";

	private static ICoreClientAPI api;

	private static HashSet<string> locked = new HashSet<string>();

	private static LoadedTexture lockTexture;

	private static int lockTextureSize;

	private static LoadedTexture overlay;

	private static int overlayW;

	private static int overlayH;

	private static bool shapeFailed;

	public static void Setup(ICoreClientAPI capi)
	{
		api = capi;
		locked = new HashSet<string>();
		try
		{
			Config config = capi.LoadModConfig<Config>("inventoryorganizer-locks.json") ?? capi.LoadModConfig<Config>("chestorganizerreborn-locks.json");
			if (config?.Locked != null)
			{
				locked.UnionWith(config.Locked);
			}
		}
		catch (Exception ex)
		{
			capi.Logger.Warning("[inventoryorganizer] Could not load inventoryorganizer-locks.json: " + ex.Message);
		}
	}

	public static void Dispose()
	{
		lockTexture?.Dispose();
		lockTexture = null;
		lockTextureSize = 0;
		overlay?.Dispose();
		overlay = null;
		overlayW = 0;
		overlayH = 0;
		shapeFailed = false;
		api = null;
	}

	public static bool Lockable(ItemSlot slot)
	{
		return Key(slot) != null;
	}

	public static bool IsLocked(ItemSlot slot)
	{
		string text = Key(slot);
		if (text != null)
		{
			return locked.Contains(text);
		}
		return false;
	}

	private static string Key(ItemSlot slot)
	{
		if (slot == null || slot is ItemSlotOffhand || slot is ItemSlotBackpack)
		{
			return null;
		}
		if (!(slot.Inventory is InventoryBasePlayer inventoryBasePlayer) || api?.World?.Player?.InventoryManager == null)
		{
			return null;
		}
		string className = inventoryBasePlayer.ClassName;
		if ((className != "hotbar" && className != "backpack") || api.World.Player.InventoryManager.GetOwnInventory(className) != inventoryBasePlayer)
		{
			return null;
		}
		int slotId = inventoryBasePlayer.GetSlotId(slot);
		if (slotId >= 0)
		{
			return className + ":" + slotId;
		}
		return null;
	}

	private static void Toggle(ItemSlot slot)
	{
		string text = Key(slot);
		if (text == null)
		{
			return;
		}
		if (!locked.Remove(text))
		{
			locked.Add(text);
		}
		api.Gui.PlaySound("toggleswitch");
		try
		{
			List<string> list = new List<string>(locked);
			list.Sort(StringComparer.Ordinal);
			api.StoreModConfig(new Config
			{
				Locked = list
			}, "inventoryorganizer-locks.json");
		}
		catch (Exception ex)
		{
			api.Logger.Warning("[inventoryorganizer] Could not save inventoryorganizer-locks.json: " + ex.Message);
		}
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(GuiElementItemSlotGridBase), "SlotClick")]
	public static bool SlotClick(IInventory ___inventory, int slotId, EnumMouseButton mouseButton)
	{
		if (mouseButton != EnumMouseButton.Middle || api == null)
		{
			return true;
		}
		ItemSlot slot = ___inventory?[slotId];
		if (!Lockable(slot))
		{
			return true;
		}
		Toggle(slot);
		return false;
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(GuiElementItemSlotGridBase), "RenderInteractiveElements")]
	public static void Render(GuiElementItemSlotGridBase __instance)
	{
		if (api == null || locked.Count == 0 || __instance.SlotBounds == null)
		{
			return;
		}
		ElementBounds elementBounds = __instance.Bounds?.ParentBounds;
		int num = 0;
		foreach (KeyValuePair<int, ItemSlot> renderedSlot in __instance.renderedSlots)
		{
			if (num >= __instance.SlotBounds.Length)
			{
				break;
			}
			ElementBounds elementBounds2 = __instance.SlotBounds[num++];
			if (elementBounds2 != null && (elementBounds == null || elementBounds2.PartiallyInside(elementBounds)) && IsLocked(renderedSlot.Value))
			{
				LoadedTexture loadedTexture = ShapedOverlay(__instance.slotTexture);
				if (loadedTexture != null)
				{
					api.Render.Render2DTexturePremultipliedAlpha(loadedTexture.TextureId, elementBounds2, 300f);
					continue;
				}
				int num2 = (int)Math.Round(elementBounds2.InnerWidth);
				EnsureTexture(num2);
				api.Render.Render2DTexturePremultipliedAlpha(lockTexture.TextureId, elementBounds2.renderX, elementBounds2.renderY, num2, num2, 300f);
			}
		}
	}

	private static LoadedTexture ShapedOverlay(LoadedTexture slotTexture)
	{
		if (slotTexture == null || slotTexture.TextureId == 0 || shapeFailed)
		{
			return null;
		}
		if (overlay != null && overlayW == slotTexture.Width && overlayH == slotTexture.Height)
		{
			return overlay;
		}
		int textureId = slotTexture.TextureId;
		try
		{
			int integer = GL.GetInteger(GetPName.TextureBinding2D);
			GL.BindTexture(TextureTarget.Texture2D, textureId);
			GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureWidth, out int @params);
			GL.GetTexLevelParameter(TextureTarget.Texture2D, 0, GetTextureParameter.TextureHeight, out int params2);
			byte[] array = null;
			if (@params > 0 && params2 > 0 && @params <= 1024 && params2 <= 1024)
			{
				array = new byte[@params * params2 * 4];
				GL.GetTexImage(TextureTarget.Texture2D, 0, PixelFormat.Bgra, PixelType.UnsignedByte, array);
			}
			GL.BindTexture(TextureTarget.Texture2D, integer);
			if (array == null)
			{
				shapeFailed = true;
				return null;
			}
			byte[] array2 = new byte[@params * params2];
			for (int i = 0; i < array2.Length; i++)
			{
				array2[i] = array[i * 4 + 3];
			}
			byte[] sourceArray = SlotCornerMask.Build(array2, @params, params2, GuiElement.scaled(2.25), GuiElement.scaled(12.0), new double[3] { 0.98, 0.78, 0.3 });
			LoadedTexture intoTexture = overlay ?? new LoadedTexture(api);
			using (ImageSurface imageSurface = new ImageSurface(Format.Argb32, @params, params2))
			{
				imageSurface.Flush();
				int stride = imageSurface.Stride;
				byte[] array3 = new byte[stride * params2];
				for (int j = 0; j < params2; j++)
				{
					Array.Copy(sourceArray, j * @params * 4, array3, j * stride, @params * 4);
				}
				Marshal.Copy(array3, 0, imageSurface.DataPtr, array3.Length);
				imageSurface.MarkDirty();
				api.Gui.LoadOrUpdateCairoTexture(imageSurface, linearMag: true, ref intoTexture);
			}
			overlay = intoTexture;
			overlayW = slotTexture.Width;
			overlayH = slotTexture.Height;
			return intoTexture;
		}
		catch (Exception ex)
		{
			shapeFailed = true;
			api.Logger.Warning("[inventoryorganizer] Could not read slot texture, using plain lock marks: " + ex.Message);
			return null;
		}
	}

	private static void EnsureTexture(int size)
	{
		if (lockTexture == null || lockTextureSize != size)
		{
			lockTexture?.Dispose();
			lockTexture = new LoadedTexture(api);
			lockTextureSize = size;
			Icons.MakeContext(size, size, out var context, out var surface);
			double height = GuiElement.scaled(2.25);
			double num = GuiElement.scaled(12.0);
			context.SetSourceRGBA(0.98, 0.78, 0.3, 1.0);
			context.Rectangle(((double)size - num) / 2.0, 0.0, num, height);
			context.Fill();
			Icons.CompleteTexture(ref lockTexture, context, surface);
		}
	}
}
