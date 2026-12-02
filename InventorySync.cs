using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.Common;
using Vintagestory.GameContent;

[HarmonyPatch]
public static class InventorySync
{
	public const long Timeout = 5000L;

	private static readonly Dictionary<string, long> pending = new Dictionary<string, long>();

	private static ICoreClientAPI api;

	private static readonly Dictionary<string, Action<object>> senders = new Dictionary<string, Action<object>>();

	public static void Setup(ICoreClientAPI capi)
	{
		api = capi;
		pending.Clear();
		senders.Clear();
	}

	public static void SetSender(InventoryBase inv, Action<object> send)
	{
		if (inv != null && inv.InventoryID != null)
		{
			if (send == null)
			{
				senders.Remove(inv.InventoryID);
			}
			else
			{
				senders[inv.InventoryID] = send;
			}
		}
	}

	public static bool IsPending(InventoryBase inv)
	{
		if (inv != null)
		{
			return pending.ContainsKey(inv.InventoryID);
		}
		return false;
	}

	public static bool IsTimedOut(InventoryBase inv)
	{
		if (inv == null || api == null || !pending.TryGetValue(inv.InventoryID, out var value))
		{
			return false;
		}
		return api.InWorldEllapsedMilliseconds - value > 5000;
	}

	public static void Forget(InventoryBase inv)
	{
		if (inv != null)
		{
			pending.Remove(inv.InventoryID);
		}
	}

	public static void RequestContents(ICoreClientAPI capi, InventoryBase inv, BlockPos pos)
	{
		if (inv != null && !(pos == null) && inv.Count != 0)
		{
			Packet_Client packet_Client = new Packet_Client
			{
				Id = 7,
				ActivateInventorySlot = new Packet_ActivateInventorySlot
				{
					TargetInventoryId = inv.InventoryID,
					TargetSlot = 0,
					TargetLastChanged = long.MaxValue,
					MouseButton = 0,
					Modifiers = 0
				}
			};
			if (!pending.ContainsKey(inv.InventoryID))
			{
				pending[inv.InventoryID] = capi.InWorldEllapsedMilliseconds;
			}
			if (senders.TryGetValue(inv.InventoryID, out var value))
			{
				value(packet_Client);
			}
			else
			{
				capi.Network.SendBlockEntityPacket(pos.X, pos.InternalY, pos.Z, packet_Client);
			}
		}
	}

	public static void RequestContents(ICoreClientAPI capi, InventoryBase inventory)
	{
		foreach (var (inv, pos) in Containers(capi, inventory))
		{
			RequestContents(capi, inv, pos);
		}
	}

	public static IEnumerable<(InventoryBase inv, BlockPos pos)> Containers(ICoreClientAPI capi, InventoryBase inventory)
	{
		if (inventory is MergedInventory mergedInventory)
		{
			return mergedInventory.Parts;
		}
		BlockPos blockPos = ContainerPos(capi, inventory);
		if (blockPos != null)
		{
			return new (InventoryBase, BlockPos)[1] { (inventory, blockPos) };
		}
		if (inventory != null && !(inventory is InventoryBasePlayer))
		{
			return new (InventoryBase, BlockPos)[1] { (inventory, null) };
		}
		return Array.Empty<(InventoryBase, BlockPos)>();
	}

	public static BlockPos ContainerPos(ICoreClientAPI capi, IInventory inventory)
	{
		if (!(inventory is InventoryBase inventoryBase) || inventoryBase.Pos == null || inventoryBase is InventoryBasePlayer)
		{
			return null;
		}
		BlockEntityOpenableContainer blockEntity = capi.World.BlockAccessor.GetBlockEntity<BlockEntityOpenableContainer>(inventoryBase.Pos);
		if (blockEntity == null || blockEntity.Inventory != inventoryBase)
		{
			return null;
		}
		return inventoryBase.Pos;
	}

	public static void SendPacket(ICoreClientAPI capi, object obj)
	{
		if (!(obj is Packet_Client packet_Client))
		{
			return;
		}
		IPlayerInventoryManager inventoryManager = capi.World.Player.InventoryManager;
		string[] array = packet_Client.Id switch
		{
			7 => new string[1] { packet_Client.ActivateInventorySlot?.TargetInventoryId }, 
			8 => new string[2]
			{
				packet_Client.MoveItemstack?.SourceInventoryId,
				packet_Client.MoveItemstack?.TargetInventoryId
			}, 
			9 => new string[2]
			{
				packet_Client.Flipitemstacks?.TargetInventoryId,
				packet_Client.Flipitemstacks?.SourceInventoryId
			}, 
			_ => Array.Empty<string>(), 
		};
		foreach (string text in array)
		{
			if (text != null && senders.TryGetValue(text, out var value))
			{
				value(packet_Client);
				return;
			}
		}
		BlockPos blockPos = null;
		switch (packet_Client.Id)
		{
		case 7:
			blockPos = ContainerPos(capi, inventoryManager.GetInventory(packet_Client.ActivateInventorySlot?.TargetInventoryId ?? ""));
			break;
		case 8:
			blockPos = ContainerPos(capi, inventoryManager.GetInventory(packet_Client.MoveItemstack?.SourceInventoryId ?? "")) ?? ContainerPos(capi, inventoryManager.GetInventory(packet_Client.MoveItemstack?.TargetInventoryId ?? ""));
			break;
		case 9:
			blockPos = ContainerPos(capi, inventoryManager.GetInventory(packet_Client.Flipitemstacks?.TargetInventoryId ?? "")) ?? ContainerPos(capi, inventoryManager.GetInventory(packet_Client.Flipitemstacks?.SourceInventoryId ?? ""));
			break;
		}
		if (blockPos != null)
		{
			capi.Network.SendBlockEntityPacket(blockPos.X, blockPos.InternalY, blockPos.Z, packet_Client);
		}
		else
		{
			capi.Network.SendPacketClient(packet_Client);
		}
	}

	public static void RunWhenSynced(ICoreClientAPI capi, InventoryBase inventory, Action action)
	{
		long start = capi.InWorldEllapsedMilliseconds;
		Try(0f);
		void Try(float dt)
		{
			if (!Containers(capi, inventory).Any(((InventoryBase inv, BlockPos pos) c) => IsPending(c.inv)))
			{
				action();
			}
			else if (capi.InWorldEllapsedMilliseconds - start > 5000)
			{
				capi.TriggerIngameError(typeof(InventorySync), "inventoryorganizer-nosync", Lang.Get("inventoryorganizer:nosync"));
				RequestContents(capi, inventory);
			}
			else
			{
				capi.Event.RegisterCallback(Try, 50);
			}
		}
	}

	[HarmonyPostfix]
	[HarmonyPatch(typeof(InventoryNetworkUtil), "UpdateFromPacket", new Type[]
	{
		typeof(IWorldAccessor),
		typeof(Packet_InventoryContents)
	})]
	public static void OnContentsReceived(InventoryBase ___inv)
	{
		if (___inv != null)
		{
			pending.Remove(___inv.InventoryID);
		}
	}
}
