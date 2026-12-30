namespace Adaptive.Controls;

/// <summary>What a picker's list shows for a search, and in which order.</summary>
public static class PickList
{
	/// <summary>The matches by group: the current group first, then in the order offered, those in no group last.</summary>
	/// <param name="noGroup">The heading of those in no group, where others are in one.</param>
	/// <param name="search">Words that must all appear in the name, the group or the id. Blank matches all.</param>
	/// <param name="currentGroupId">The group to put first.</param>
	public static IReadOnlyList<PickGroup> Groups(
		IEnumerable<PickOption> options,
		string noGroup,
		string? search = null,
		string? currentGroupId = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		string[] words = (search ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		List<PickOption> matches = [.. options.Where(option => Matches(option, words))];

		if (matches.TrueForAll(option => GroupOf(option) is null))
			return matches.Count == 0 ? [] : [new PickGroup(null, null, matches)];

		// Both the grouping and the sort keep the order offered.
		return
		[
			.. matches
				.GroupBy(GroupOf, StringComparer.Ordinal)
				.OrderBy(group => group.Key is null ? 2 : string.Equals(group.Key, currentGroupId, StringComparison.Ordinal) ? 0 : 1)
				.Select(group => new PickGroup(
					group.Key,
					group.Key is null ? noGroup : group.First().GroupName ?? group.Key,
					[.. group]))
		];
	}

	/// <summary>The first <paramref name="count"/> options, under the headings they have.</summary>
	public static IReadOnlyList<PickGroup> First(IReadOnlyList<PickGroup> groups, int count)
	{
		ArgumentNullException.ThrowIfNull(groups);

		List<PickGroup> first = [];

		foreach (PickGroup group in groups)
		{
			if (count <= 0)
				break;

			first.Add(group.Options.Count <= count ? group : group with { Options = [.. group.Options.Take(count)] });
			count -= group.Options.Count;
		}

		return first;
	}

	/// <summary><paramref name="others"/> without what <paramref name="options"/> already offers.</summary>
	public static IReadOnlyList<PickOption> Beyond(IEnumerable<PickOption> others, IEnumerable<PickOption> options)
	{
		ArgumentNullException.ThrowIfNull(others);
		ArgumentNullException.ThrowIfNull(options);

		HashSet<string> offered = new(options.Select(option => option.Id), StringComparer.Ordinal);

		return [.. others.Where(option => !offered.Contains(option.Id))];
	}

	/// <summary>The id a text holds when it names one no list has, or <c>null</c>.</summary>
	/// <param name="anyText">Whether any single word is an id here, as a room's is; otherwise one reads <c>domain.name</c>.</param>
	public static string? TypedId(string? text, IEnumerable<PickOption> known, bool anyText = false)
	{
		ArgumentNullException.ThrowIfNull(known);

		string typed = text?.Trim() ?? string.Empty;

		if (typed.Length == 0 || typed.Any(char.IsWhiteSpace))
			return null;

		int dot = typed.IndexOf('.', StringComparison.Ordinal);

		if (!anyText && (dot <= 0 || dot == typed.Length - 1))
			return null;

		return Find(typed, known) is null ? typed : null;
	}

	/// <summary>What a chosen id is called: as offered, else as looked up, else the id.</summary>
	public static string NameOf(string id, IEnumerable<PickOption> known, PickLookup? lookup)
	{
		ArgumentNullException.ThrowIfNull(known);

		return Find(id, known)?.Name ?? lookup?.Name(id) ?? id;
	}

	/// <summary>Whether a chosen id is no longer there. Without a lookup, a list that is not empty holds all there is.</summary>
	public static bool IsGone(string id, IReadOnlyCollection<PickOption> known, PickLookup? lookup)
	{
		ArgumentNullException.ThrowIfNull(known);

		return Find(id, known) is null && !(lookup?.Knows(id) ?? known.Count == 0);
	}

	private static PickOption? Find(string id, IEnumerable<PickOption> known) =>
		known.FirstOrDefault(option => string.Equals(option.Id, id, StringComparison.Ordinal));

	private static string? GroupOf(PickOption option) =>
		option.GroupId is { Length: > 0 } id ? id
		: option.GroupName is { Length: > 0 } name ? name
		: null;

	private static bool Matches(PickOption option, string[] words) =>
		Array.TrueForAll(words, word =>
			option.Name.Contains(word, StringComparison.CurrentCultureIgnoreCase)
			|| option.Id.Contains(word, StringComparison.OrdinalIgnoreCase)
			|| option.GroupName?.Contains(word, StringComparison.CurrentCultureIgnoreCase) is true);
}
