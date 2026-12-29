using System.Globalization;

namespace Adaptive.Overview;

/// <summary>The hours a graph covers, and whether it marks the changes in a plan.</summary>
public sealed record GraphSpan(TimeSpan Behind, TimeSpan Ahead, bool Marks)
{
	public static readonly GraphSpan Default = new(TimeSpan.FromHours(24), TimeSpan.FromHours(6), false);

	/// <summary>The span an address asks for; a missing or unreadable value keeps its default, a number is held to its range.</summary>
	public static GraphSpan From(string? back, string? ahead, string? setpoints, double mostBack = 72, double mostAhead = 48) => new(
		Hours(back, 1, mostBack, Default.Behind),
		Hours(ahead, 0, mostAhead, Default.Ahead),
		string.Equals(setpoints, "true", StringComparison.OrdinalIgnoreCase));

	// Invariant: the address is written by a card, not typed by a person.
	private static TimeSpan Hours(string? text, double least, double most, TimeSpan fallback) =>
		TimeSpan.FromHours(Math.Clamp(
			double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double hours) && double.IsFinite(hours)
				? hours
				: fallback.TotalHours,
			least,
			Math.Max(least, most)));
}
