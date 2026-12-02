using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.Common;
using Vintagestory.GameContent;

[HarmonyPatch]
public static class GroundBags
{
	private const long ExpectTimeout = 5000L;

	private static readonly HashSet<GuiDialogBlockEntityInventory> viewOnly = new HashSet<GuiDialogBlockEntityInventory>();

	private static readonly Dictionary<string, long> expected = new Dictionary<string, long>();

	private static InventoryBase movedViewOnly;

	public static void Setup()
	{
		viewOnly.Clear();
		expected.Clear();
		movedViewOnly = null;
	}

	public static bool TakeMovedViewOnly(InventoryBase inv)
	{
		bool result = inv != null && movedViewOnly == inv;
		movedViewOnly = null;
		return result;
	}

	public static bool Mounted(ICoreClientAPI api)
	{
		return api.World.Player?.Entity?.MountedOn != null;
	}

	private static string Key(BlockPos pos, int slot)
	{
		return pos?.ToString() + "|" + slot;
	}

	public static bool TakeExpected(ICoreClientAPI api, BlockPos pos, int slot)
	{
		string key = Key(pos, slot);
		if (!expected.TryGetValue(key, out var value))
		{
			return false;
		}
		expected.Remove(key);
		return api.InWorldEllapsedMilliseconds - value <= 5000;
	}

	[HarmonyPrefix]
	[HarmonyPatch(typeof(GuiDialogBlockEntityInventory), "OnGuiClosed")]
	public static bool BagDialog_OnGuiClosed(GuiDialogBlockEntityInventory __instance, ICoreClientAPI ___capi, GuiDialog.EnumPosFlag ___screenPos)
	{
		bool flag = __instance.packetIdOffset != 0 && !Patch_ChestDialog.AllowCloseInventory;
		bool flag2 = viewOnly.Contains(__instance);
		if (!flag && !flag2)
		{
			return true;
		}
		if (flag2 && !flag && __instance.Inventory != null)
		{
			___capi.World.Player.InventoryManager.CloseInventory(__instance.Inventory);
		}
		if (!flag)
		{
			___capi.Gui.PlaySound(__instance.CloseSound);
		}
		__instance.FreePos("smallblockgui", ___screenPos);
		return false;
	}

	// Tilde patch: 1.23 added this SerializedData overload, the byte[] one is now empty
	[HarmonyPrefix]
	[HarmonyPatch(typeof(BlockEntityContainedBagWorkspace), "OnReceivedServerPacket", new Type[] { typeof(int), typeof(SerializedData) })]
	public static bool Workspace_OnReceivedServerPacket(BlockEntityContainedBagWorkspace __instance, int packetId, SerializedData packetData, BlockEntityContainer ___be, int ___slotId, InventoryGeneric ___wrapperInv, GuiDialogBlockEntityInventory ___invDialog)
	{
		if (packetId != 5000 || ___invDialog != null || !(___be is BlockEntityGroundStorage { Api: ICoreClientAPI api } blockEntityGroundStorage) || !HasBag(blockEntityGroundStorage, ___slotId))
		{
			return true;
		}
		return !MergedInventory.OnBagServerPacket(api, blockEntityGroundStorage, ___slotId, ___wrapperInv, packetData);
	}
	// Tilde patch ends

	public static bool NoAccess(ICoreClientAPI api, BlockPos pos)
	{
		IClientPlayer player = api.World.Player;
		if (api.World.Claims.TestAccess(player, pos, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted)
		{
			return true;
		}
		return api.ModLoader.GetModSystem<ModSystemBlockReinforcement>()?.IsLockedForInteract(pos, player) ?? false;
	}

	public static bool IsBagInventory(IInventory inv)
	{
		return inv?.ClassName == "blockcontainedbaginv";
	}

	public static List<GuiDialogBlockEntityInventory> OpenedDialogs(ICoreClientAPI api)
	{
		return (from d in api.OpenedGuis.OfType<GuiDialogBlockEntityInventory>()
			where IsBagInventory(d.Inventory)
			select d).ToList();
	}

	public static BlockEntityContainedBagWorkspace Workspace(BlockEntityGroundStorage be, int slot)
	{
		BlockEntityContainedBagWorkspace[] array = be?.GetBehavior<BEBehaviorContainedBagInventory>()?.BagInventories;
		if (array == null || slot < 0 || slot >= array.Length)
		{
			return null;
		}
		return array[slot];
	}

	public static InventoryBase WrapperInventory(BlockEntityContainedBagWorkspace workspace)
	{
		if (workspace != null)
		{
			return Traverse.Create(workspace).Field("wrapperInv").GetValue() as InventoryBase;
		}
		return null;
	}

	public static bool HasBag(BlockEntityGroundStorage be, int slot)
	{
		if (be == null || slot < 0 || slot >= be.Inventory.Count || Workspace(be, slot) == null)
		{
			return false;
		}
		CollectibleObject collectibleObject = be.Inventory[slot].Itemstack?.Collectible;
		if (collectibleObject?.GetBehavior<CollectibleBehaviorGroundStoredHeldBag>() != null)
		{
			return collectibleObject.GetCollectibleInterface<IHeldBag>() != null;
		}
		return false;
	}

	public static InventoryBase LoadInventory(BlockEntityGroundStorage be, int slot)
	{
		BlockEntityContainedBagWorkspace blockEntityContainedBagWorkspace = Workspace(be, slot);
		ItemSlot itemSlot = be.Inventory[slot];
		if (blockEntityContainedBagWorkspace == null || !blockEntityContainedBagWorkspace.TryLoadBagInv(itemSlot, itemSlot.Itemstack?.Collectible.GetBehavior<CollectibleBehaviorGroundStoredHeldBag>()))
		{
			return null;
		}
		return WrapperInventory(blockEntityContainedBagWorkspace);
	}

	private static SoundAttributes Sound(Traverse ws, string field)
	{
		object value = ws.Field(field).GetValue();
		if (value is SoundAttributes)
		{
			return (SoundAttributes)value;
		}
		return new SoundAttributes();
	}

	public static string Title(BlockEntityContainedBagWorkspace workspace)
	{
		string text = Traverse.Create(workspace).Field("dialogTitleLangCode").GetValue() as string;
		return Lang.Get(string.IsNullOrEmpty(text) ? "backpackcontents" : text);
	}

	public static IEnumerable<int> BagSlots(BlockEntityGroundStorage be, IPlayer player)
	{
		for (int i = 0; i < (be?.Inventory.Count ?? 0); i++)
		{
			if (HasBag(be, i))
			{
				BlockEntityContainedBagWorkspace blockEntityContainedBagWorkspace = Workspace(be, i);
				if (Traverse.Create(blockEntityContainedBagWorkspace).Field("invDialog").GetValue() == null && !(WrapperInventory(blockEntityContainedBagWorkspace)?.HasOpened(player) ?? false))
				{
					yield return i;
				}
			}
		}
	}

	public static void Open(ICoreClientAPI api, BlockEntityGroundStorage be, int slotId)
	{
		IClientPlayer player = api.World.Player;
		if (!Mounted(api) && LoadInventory(be, slotId) != null)
		{
			expected[Key(be.Pos, slotId)] = api.InWorldEllapsedMilliseconds;
			BlockSelection sel = new BlockSelection
			{
				Position = be.Pos.Copy(),
				Face = BlockFacing.UP,
				HitPosition = HitFor(be, slotId),
				SelectionBoxIndex = 0
			};
			bool down = api.InWorldControls()?.CtrlKey ?? false;
			SetServerCtrl(api, down: true);
			SendBlockUse(api, player, sel, EnumHandInteractNw.StartBlockUse);
			SendBlockUse(api, player, sel, EnumHandInteractNw.StopBlockUse);
			SetServerCtrl(api, down);
		}
	}

	public static void OpenDialog(ICoreClientAPI api, BlockEntityGroundStorage be, int slotId, InventoryBase inv)
	{
		BlockEntityContainedBagWorkspace blockEntityContainedBagWorkspace = Workspace(be, slotId);
		Traverse ws = Traverse.Create(blockEntityContainedBagWorkspace);
		GuiDialogBlockEntityInventory dlg = new GuiDialogBlockEntityInventory(Title(blockEntityContainedBagWorkspace), inv, be.Pos, slotId << 16, 4, api)
		{
			OpenSound = Sound(ws, "OpenSound"),
			CloseSound = Sound(ws, "CloseSound")
		};
		ws.Field("invDialog").SetValue(dlg);
		dlg.OnClosed += () =>
		{
			if (ws.Field("invDialog").GetValue() == dlg)
			{
				ws.Field("invDialog").SetValue(null);
			}
			dlg.Dispose();
		};
		dlg.TryOpen();
	}

	public static void OpenViewOnly(ICoreClientAPI api, BlockEntityGroundStorage be, int slotId)
	{
		InventoryBase inv = LoadInventory(be, slotId);
		BlockEntityContainedBagWorkspace blockEntityContainedBagWorkspace = Workspace(be, slotId);
		if (inv == null)
		{
			return;
		}
		Traverse ws = Traverse.Create(blockEntityContainedBagWorkspace);
		bool prevTake = inv.TakeLocked;
		bool prevPut = inv.PutLocked;
		inv.TakeLocked = true;
		inv.PutLocked = true;
		GuiDialogBlockEntityInventory dlg = new GuiDialogBlockEntityInventory(Title(blockEntityContainedBagWorkspace), inv, be.Pos, slotId << 16, 4, api)
		{
			OpenSound = Sound(ws, "OpenSound"),
			CloseSound = Sound(ws, "CloseSound")
		};
		viewOnly.Add(dlg);
		ws.Field("invDialog").SetValue(dlg);
		dlg.OnClosed += () =>
		{
			viewOnly.Remove(dlg);
			if (!Patch_ChestDialog.AllowCloseInventory)
			{
				movedViewOnly = inv;
			}
			inv.TakeLocked = prevTake;
			inv.PutLocked = prevPut;
			if (ws.Field("invDialog").GetValue() == dlg)
			{
				ws.Field("invDialog").SetValue(null);
			}
			dlg.Dispose();
		};
		if (!dlg.TryOpen())
		{
			viewOnly.Remove(dlg);
			ws.Field("invDialog").SetValue(null);
			inv.TakeLocked = prevTake;
			inv.PutLocked = prevPut;
		}
	}

	private static Vec3d HitFor(BlockEntityGroundStorage be, int slotId)
	{
		double[] array = new double[3] { 0.5, 0.25, 0.75 };
		double[] array2 = array;
		foreach (double x in array2)
		{
			double[] array3 = array;
			foreach (double z in array3)
			{
				Vec3d vec3d = new Vec3d(x, 0.1, z);
				ItemSlot slotAt = be.GetSlotAt(new BlockSelection
				{
					Position = be.Pos,
					HitPosition = vec3d,
					Face = BlockFacing.UP
				});
				if (slotAt != null && be.Inventory.GetSlotId(slotAt) == slotId)
				{
					return vec3d;
				}
			}
		}
		return new Vec3d(0.5, 0.1, 0.5);
	}

	private static void SetServerCtrl(ICoreClientAPI api, bool down)
	{
		api.Network.SendPacketClient(new Packet_Client
		{
			Id = 21,
			MoveKeyChange = new Packet_MoveKeyChange
			{
				Down = (down ? 1 : 0),
				Key = 13
			}
		});
	}

	private static void SendBlockUse(ICoreClientAPI api, IClientPlayer player, BlockSelection sel, EnumHandInteractNw state)
	{
		api.Network.SendPacketClient(new Packet_Client
		{
			Id = 25,
			HandInteraction = new Packet_ClientHandInteraction
			{
				SlotId = player.InventoryManager.ActiveHotbarSlotNumber,
				MouseButton = 2,
				X = sel.Position.X,
				Y = sel.Position.InternalY,
				Z = sel.Position.Z,
				HitX = CollectibleNet.SerializeDoublePrecise(sel.HitPosition.X),
				HitY = CollectibleNet.SerializeDoublePrecise(sel.HitPosition.Y),
				HitZ = CollectibleNet.SerializeDoublePrecise(sel.HitPosition.Z),
				OnBlockFace = sel.Face.Index,
				SelectionBoxIndex = sel.SelectionBoxIndex,
				EnumHandInteract = (int)state,
				UsingCount = 0,
				UseType = 3,
				CancelReason = 0,
				FirstEvent = ((state == EnumHandInteractNw.StartBlockUse) ? 1 : 0)
			}
		});
	}
}
