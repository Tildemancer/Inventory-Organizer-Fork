// Tilde patch: whole file ours
using System.Collections.Generic;
using System.Linq;

public static class Routing
{
	// slotGroup: each position's group, 0 unassigned
	// itemGroup: the group each position's stack belongs in, 0 for none, -1 for empty
	// Returns, for each position, the position whose stack ends up there
	public static int[] Route(int[] slotGroup, int[] itemGroup, IComparer<int> order)
	{
		int n = slotGroup.Length;
		int[] target = Enumerable.Repeat(-1, n).ToArray();
		List<int> spill = new List<int>();
		// Unassigned last, so the groups' overflow sorts in with its stacks
		foreach (int g in slotGroup.Where((int g) => g > 0).Distinct().Append(0))
		{
			IEnumerable<int> own = Enumerable.Range(0, n).Where((int i) => itemGroup[i] == g);
			List<int> stacks = ((g == 0) ? own.Concat(spill) : own).OrderBy((int i) => i, order).ToList();
			int k = 0;
			for (int i = 0; i < n && k < stacks.Count; i++)
			{
				if (slotGroup[i] == g)
				{
					target[i] = stacks[k++];
				}
			}
			spill = ((g == 0) ? stacks.Skip(k) : spill.Concat(stacks.Skip(k))).ToList();
		}
		// Unassigned overflow, then the empties, into whatever is left
		using IEnumerator<int> next = spill.Concat(Enumerable.Range(0, n).Where((int i) => itemGroup[i] < 0)).GetEnumerator();
		for (int i = 0; i < n; i++)
		{
			if (target[i] < 0 && next.MoveNext())
			{
				target[i] = next.Current;
			}
		}
		return target;
	}
}
