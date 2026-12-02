using System;
using System.Collections.Generic;
using System.Linq;

// Positions hold stacks named by letters, '.' for empty; slot groups are digits, 0 unassigned
// Expect: the letters at each position after Route, '.' for empty
static class Test
{
	static int failed;

	static void Check(string name, string slots, string groups, string itemGroups, string expect)
	{
		int[] slotGroup = groups.Select(c => c - '0').ToArray();
		int[] itemGroup = itemGroups.Select(c => c == '.' ? -1 : c - '0').ToArray();
		Comparer<int> order = Comparer<int>.Create((x, y) => slots[x].CompareTo(slots[y]));
		int[] target = Routing.Route(slotGroup, itemGroup, order);
		string got = new string(target.Select(i => slots[i]).ToArray());
		bool perm = target.OrderBy(i => i).SequenceEqual(Enumerable.Range(0, slots.Length));
		bool ok = perm && got == expect;
		if (!ok) failed++;
		Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}: {got}{(perm ? "" : " (not a permutation)")} expected {expect}");
	}

	static int Main()
	{
		// No categories: plain sort, empties last
		Check("plain", "c.ab", "0000", "0.00", "abc.");
		// Matching stacks move into their group, others out of it
		Check("route", "pq.x", "0011", "11.0", "x.pq");
		// A full group's overflow goes to unassigned slots
		Check("overflow", "qrp..", "00011", "111..", "r..pq");
		// Unassigned overflow takes leftover empties in a group's slots
		Check("leftover", "dcba.", "00011", "0000.", "abcd.");
		// Two groups keep their own stacks
		Check("two groups", "kpxk.p", "112200", "1201.2", "kkppx.");
		Console.WriteLine($"Failed:     {failed}");
		return failed;
	}
}
