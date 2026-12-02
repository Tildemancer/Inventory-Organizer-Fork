using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

public static class Reach
{
	public const float ServerSlack = 0.25f;

	public const float OpenSlack = 0f;

	public static Vec3d EyePos(IClientPlayer player)
	{
		EntityPlayer entity = player.Entity;
		return new Vec3d(entity.Pos.X + entity.LocalEyePos.X, entity.Pos.Y + entity.LocalEyePos.Y, entity.Pos.Z + entity.LocalEyePos.Z);
	}

	public static double DistanceTo(ICoreClientAPI api, BlockPos pos)
	{
		IClientPlayer player = api.World.Player;
		if (player?.Entity == null || player.Entity.Pos.Dimension != pos.dimension)
		{
			return double.PositiveInfinity;
		}
		Vec3d vec3d = EyePos(player);
		IBlockAccessor blockAccessor = api.World.BlockAccessor;
		Cuboidf[] selectionBoxes = blockAccessor.GetBlock(pos).GetSelectionBoxes(blockAccessor, pos);
		if (selectionBoxes == null || selectionBoxes.Length == 0)
		{
			return Math.Sqrt(vec3d.SquareDistanceTo(pos.X, pos.Y, pos.Z));
		}
		double num = double.PositiveInfinity;
		Cuboidf[] array = selectionBoxes;
		foreach (Cuboidf cuboidf in array)
		{
			num = Math.Min(num, cuboidf.ToDouble().Translate(pos.X, pos.Y, pos.Z).ShortestDistanceFrom(vec3d.X, vec3d.Y, vec3d.Z));
		}
		return num;
	}

	public static bool InRange(ICoreClientAPI api, BlockPos pos, float slack)
	{
		return DistanceTo(api, pos) <= (double)(api.World.Player.WorldData.PickingRange + slack);
	}
}
