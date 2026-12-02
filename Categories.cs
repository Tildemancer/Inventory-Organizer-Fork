// Tilde patch: whole file ours
using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

public static class Categories
{
	// Right-click on a container icon cycles through these, then back to none
	public static readonly string[] Names = { "Perishables", "Healing", "Knappable", "Tools", "Keep" };

	// Gathers the item types already inside its container
	private const int Keep = 4;

	// ClientSettings list of "InventoryID=index into Names", per world; an entry goes when cycled back to none
	private static string Key(ICoreClientAPI capi) => "inventoryorganizer-categories-" + capi.World.SavegameIdentifier;

	public static Dictionary<string, int> Load(ICoreClientAPI capi)
	{
		return (capi.Settings.Strings[Key(capi)] ?? new List<string>()).ToDictionary((string s) => s[..s.LastIndexOf('=')], (string s) => int.Parse(s[(s.LastIndexOf('=') + 1)..]));
	}

	public static void Cycle(ICoreClientAPI capi, string id)
	{
		Dictionary<string, int> map = Load(capi);
		int next = map.TryGetValue(id, out int c) ? (c + 1) : 0;
		if (next < Names.Length)
		{
			map[id] = next;
		}
		else
		{
			map.Remove(id);
		}
		capi.Settings.Strings[Key(capi)] = map.Select((KeyValuePair<string, int> p) => p.Key + "=" + p.Value).ToList();
	}

	private static bool Matches(int category, ItemStack stack, IWorldAccessor world)
	{
		CollectibleObject c = stack.Collectible;
		return category switch
		{
			0 => Perishes(stack, world),
			1 => c.HasBehavior<CollectibleBehaviorHealingItem>(),
			2 => c.Attributes?["knappable"].AsBool() == true,
			_ => c.Tool != null,
		};
	}

	// Cooked pots, crocks, bowls and buckets perish by their contents
	private static bool Perishes(ItemStack stack, IWorldAccessor world)
	{
		return stack.Collectible.GetTransitionableProperties(world, stack, null)?.Any((TransitionableProperties p) => p.Type == EnumTransitionType.Perish) == true || (stack.Collectible as BlockContainer)?.GetNonEmptyContents(world, stack)?.Any((ItemStack s) => Perishes(s, world)) == true;
	}

	// Sort order for the merged window, see Routing.Route; group holds each slot's group, 0 unassigned
	public static int[] Route(List<ItemSlot> slots, IComparer<ItemStack> comparer, ICoreClientAPI capi, out int[] group)
	{
		Dictionary<string, int> map = Load(capi);
		int n = slots.Count;
		int[] cat = slots.Select((ItemSlot s) => (s.Inventory != null && map.TryGetValue(s.Inventory.InventoryID, out int c)) ? c : (-1)).ToArray();
		// A preset is one group across containers, each Keep container its own
		string[] key = Enumerable.Range(0, n).Select((int i) => (cat[i] < 0) ? null : (cat[i] == Keep) ? slots[i].Inventory.InventoryID : Names[cat[i]]).ToArray();
		List<(string key, Predicate<ItemStack> match)> groups = new List<(string, Predicate<ItemStack>)>();
		// Keep groups first, so a preset doesn't claim their items
		foreach (int i in Enumerable.Range(0, n).OrderBy((int i) => cat[i] != Keep))
		{
			if (key[i] != null && !groups.Any(g => g.key == key[i]))
			{
				int c = cat[i];
				HashSet<AssetLocation> codes = Enumerable.Range(0, n).Where((int j) => key[j] == key[i] && !slots[j].Empty).Select((int j) => slots[j].Itemstack.Collectible.Code).ToHashSet();
				groups.Add((key[i], (c == Keep) ? (Predicate<ItemStack>)((ItemStack s) => codes.Contains(s.Collectible.Code)) : ((ItemStack s) => Matches(c, s, capi.World))));
			}
		}
		int[] own = group = key.Select((string k) => groups.FindIndex(g => g.key == k) + 1).ToArray();
		// A stack its own group matches stays, so two Keep containers can share an item type
		int[] itemGroup = slots.Select((ItemSlot s, int i) => s.Empty ? (-1) : (own[i] > 0 && groups[own[i] - 1].match(s.Itemstack)) ? own[i] : (groups.FindIndex(g => g.match(s.Itemstack)) + 1)).ToArray();
		return Routing.Route(group, itemGroup, Comparer<int>.Create((int x, int y) => comparer.Compare(slots[x].Itemstack, slots[y].Itemstack)));
	}
}
