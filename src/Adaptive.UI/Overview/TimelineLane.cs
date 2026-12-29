using Adaptive.HomeAssistant;

namespace Adaptive.UI;

public enum TimelineKind { On, Fading, Hand, Held }

/// <param name="Colour">A CSS colour, or <c>null</c> for the kind's own.</param>
public sealed record TimelineStretch(DateTimeOffset From, DateTimeOffset To, TimelineKind Kind, string? Colour = null, string? Title = null);

/// <summary>One instant worth a mark: past ones are a tick on the lane, coming ones a ring.</summary>
public sealed record TimelineMoment(DateTimeOffset At, string Title);

public sealed record TimelineGroup(string? Heading, IReadOnlyList<TimelineLane> Lanes);

/// <summary>One item's row.</summary>
public sealed record TimelineLane(
	string Key,
	string Name,
	string? Address,
	IReadOnlyList<TimelineStretch> Stretches,
	IReadOnlyList<TimelineMoment>? Moments = null,
	string? Title = null,
	string? ChipKind = null,
	string? ChipWord = null,
	bool Warns = false)
{
	/// <summary>Recorded states as stretches, each holding until the next. A gap, or <c>null</c> from <paramref name="of"/>, draws nothing.</summary>
	public static IReadOnlyList<TimelineStretch> StretchesOf(
		IReadOnlyList<HistoryState> states,
		DateTimeOffset now,
		Func<string, (TimelineKind Kind, string? Colour)?> of)
	{
		ArgumentNullException.ThrowIfNull(states);
		ArgumentNullException.ThrowIfNull(of);

		List<HistoryState> ordered = [.. states.OrderBy(state => state.At)];
		List<TimelineStretch> stretches = [];

		for (int index = 0; index < ordered.Count; index++)
		{
			DateTimeOffset to = index + 1 < ordered.Count ? ordered[index + 1].At : now;

			if (ordered[index].State is { } state && to >= ordered[index].At && of(state) is { } drawn)
				stretches.Add(new TimelineStretch(ordered[index].At, to, drawn.Kind, drawn.Colour));
		}

		return stretches;
	}
}

/// <summary>Where stretches and moments fall, in per cent of the window.</summary>
internal static class TimelineShape
{
	// The narrowest stretch, so a five-second visit is still a mark, and the closest two moments may be.
	private const double NarrowestStretch = 0.4;

	private const double ClosestMoments = 1;

	internal static IReadOnlyList<(double Left, double Width, TimelineStretch Stretch)> Stretches(
		IEnumerable<TimelineStretch> stretches, TimeWindow window)
	{
		List<TimelineStretch> joined = [];

		foreach (TimelineStretch stretch in stretches.Where(one => one.To > window.Start && one.From < window.End).OrderBy(one => one.From))
		{
			// Joined before widened, or neighbours would overlap.
			if (joined.Count > 0
				&& joined[^1] is { } last
				&& (last.Kind, last.Colour, last.Title) == (stretch.Kind, stretch.Colour, stretch.Title)
				&& last.To >= stretch.From)
			{
				joined[^1] = last with { To = stretch.To > last.To ? stretch.To : last.To };
				continue;
			}

			joined.Add(stretch);
		}

		return
		[
			.. joined.Select(one =>
			{
				double left = Math.Clamp(window.PercentAt(one.From), 0, 100 - NarrowestStretch);
				double width = Math.Max(NarrowestStretch, window.PercentAt(one.To) - left);

				return (left, Math.Min(width, 100 - left), one);
			})
		];
	}

	internal static IReadOnlyList<(double Left, bool Ahead, TimelineMoment Moment)> Moments(
		IEnumerable<TimelineMoment> moments, TimeWindow window, DateTimeOffset now)
	{
		List<(double Left, bool Ahead, TimelineMoment Moment)> drawn = [];

		foreach (TimelineMoment moment in moments.Where(one => one.At >= window.Start && one.At <= window.End).OrderBy(one => one.At))
		{
			double left = window.PercentAt(moment.At);
			bool ahead = moment.At > now;

			if (drawn.Count > 0 && drawn[^1].Ahead == ahead && left - drawn[^1].Left < ClosestMoments)
				continue;

			drawn.Add((left, ahead, moment));
		}

		return drawn;
	}
}
