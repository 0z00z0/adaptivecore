namespace Adaptive.Controls;

/// <summary>What a picker needs to know about an id it did not offer: what to call it, and whether it exists.</summary>
/// <param name="Knows">Answers yes also while nobody can tell, or everything is marked as gone when Home Assistant restarts.</param>
public sealed record PickLookup(Func<string, string> Name, Func<string, bool> Knows)
{
	/// <summary>A lookup that knows nothing: an id is its own name, and every id is taken on trust.</summary>
	public static readonly PickLookup Ids = new(id => id, _ => true);
}
