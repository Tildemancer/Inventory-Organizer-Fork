// Tilde patch: whole file
using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

public static class ColorKey
{
	public static readonly int[] Palette = new int[]
	{
		0xE6194B, 0x3CB44B, 0xFFE119, 0x4363D8, 0xF58231, 0x42D4F4, 0xF032E6, 0xBFEF45,
		0xFABED4, 0xDCBEFF, 0x911EB4, 0x469990, 0xFFFAC8, 0xAAFFC3, 0x9A6324, 0xFFD8B1
	}.Select((int c) => c | unchecked((int)0xFF000000)).ToArray();

	public static readonly Vec4f[] Tint = Palette.Select((int c) => ColorUtil.ToRGBAVec4f(c)).ToArray();

	// ClientSettings list of "InventoryID=palette index", per world
	private static string Key(ICoreClientAPI capi) => "inventoryorganizer-colors-" + capi.World.SavegameIdentifier;

	private static Dictionary<string, int> Load(ICoreClientAPI capi)
	{
		return (capi.Settings.Strings[Key(capi)] ?? new List<string>()).ToDictionary((string s) => s.Substring(0, s.LastIndexOf('=')), (string s) => int.Parse(s.Substring(s.LastIndexOf('=') + 1)));
	}

	public static void Set(ICoreClientAPI capi, string id, int color)
	{
		Dictionary<string, int> saved = Load(capi);
		saved[id] = color;
		Save(capi, saved);
	}

	private static void Save(ICoreClientAPI capi, Dictionary<string, int> saved)
	{
		capi.Settings.Strings[Key(capi)] = saved.Select((KeyValuePair<string, int> e) => e.Key + "=" + e.Value).ToList();
	}

	// Palette index per InventoryID, saved on first sight
	// A new container takes the color least used in this window, then in this world
	public static int[] For(ICoreClientAPI capi, List<string> ids)
	{
		Dictionary<string, int> saved = Load(capi);
		int[] world = new int[Palette.Length];
		int[] window = new int[Palette.Length];
		foreach (int c in saved.Values)
		{
			world[c]++;
		}
		foreach (string id in ids)
		{
			if (saved.TryGetValue(id, out int c))
			{
				window[c]++;
			}
		}
		int known = saved.Count;
		foreach (string id in ids)
		{
			if (!saved.ContainsKey(id))
			{
				int c = Enumerable.Range(0, Palette.Length).MinBy((int p) => (window[p], world[p]));
				saved[id] = c;
				window[c]++;
				world[c]++;
			}
		}
		if (saved.Count > known)
		{
			Save(capi, saved);
		}
		return ids.Select((string id) => saved[id]).ToArray();
	}
}

public class ColorPicker : GuiDialog
{
	public override string ToggleKeyCombinationCode => null;

	public ColorPicker(ICoreClientAPI capi, string id, int current, Action onPick)
		: base(capi)
	{
		ElementBounds bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
		bg.BothSizing = ElementSizing.FitToChildren;
		SingleComposer = capi.Gui.CreateCompo("inventoryorganizer-color", ElementStdBounds.AutosizedMainDialog)
			.AddShadedDialogBG(bg)
			.AddDialogTitleBar("Outline color", () => TryClose())
			.BeginChildElements(bg)
			// 8 swatches of 25 + 5 a row
			.AddColorListPicker(ColorKey.Palette, (int c) =>
			{
				ColorKey.Set(capi, id, c);
				TryClose();
				onPick();
			}, ElementBounds.Fixed(0.0, 30.0, 25.0, 25.0), 239, "swatch")
			.EndChildElements()
			.Compose();
		SingleComposer.ColorListPickerSetValue("swatch", current);
	}

	public override void OnGuiClosed()
	{
		Dispose();
	}
}
