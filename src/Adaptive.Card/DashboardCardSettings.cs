namespace Adaptive.Card;

/// <summary>One thing the card can show.</summary>
public sealed record CardItem(string Id, string Name);

/// <summary>What the card's address asked for.</summary>
public sealed record CardOptions(GraphSpan Span, TileHeader Header);

/// <summary>What an app says about its dashboard card. The three texts are asked once per language.</summary>
public sealed record DashboardCardSettings
{
	/// <summary>The custom element's name, with a hyphen. Never changed once released.</summary>
	public required string ElementType { get; init; }

	public required Func<string> Name { get; init; }

	public required Func<string> Description { get; init; }

	/// <summary>What the editor calls the field that chooses the item.</summary>
	public required Func<string> ItemLabel { get; init; }

	public required Func<IServiceProvider, IReadOnlyList<CardItem>> Items { get; init; }

	/// <summary>The field of the card's configuration that holds the item.</summary>
	public string ItemField { get; init; } = "item";

	/// <summary>The card page is <c>{Address}/{id}/card</c>, and a press opens <c>{Address}/{id}</c>.</summary>
	public string Address { get; init; } = "item";

	public int MostBack { get; init; } = 72;

	/// <summary>0 leaves the field out.</summary>
	public int MostAhead { get; init; } = 48;

	public bool HasMarks { get; init; }
}
