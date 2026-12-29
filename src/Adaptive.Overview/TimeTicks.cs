using System.Globalization;

namespace Adaptive.Overview;

public sealed record TimeTick(DateTimeOffset At, string Label);

/// <summary>Where a time axis is labelled: whole steps on the household's clock.</summary>
public static class TimeTicks
{
	// Shortest first; the first that leaves few enough labels is used.
	private static readonly TimeSpan[] Steps =
	[
		TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30),
		.. new[] { 1, 2, 3, 4, 6, 12, 24, 48, 72, 96, 168 }.Select(hours => TimeSpan.FromHours(hours))
	];

	/// <param name="most">The most labels there is room for.</param>
	/// <param name="margin">Labels nearer an end than this share of the width, in per cent, are left out.</param>
	public static IReadOnlyList<TimeTick> Between(DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone, int most, double margin = 0)
	{
		ArgumentNullException.ThrowIfNull(zone);

		List<TimeTick> ticks = [];

		foreach (TimeSpan step in Steps)
		{
			ticks = Every(step, start, end, zone, margin);

			if (ticks.Count <= most)
				break;
		}

		return ticks;
	}

	// Stepped on the wall clock and each step taken back through the zone, so a DST change moves no label off the hour.
	private static List<TimeTick> Every(TimeSpan step, DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone, double margin)
	{
		DateTime local = TimeZoneInfo.ConvertTime(start, zone).DateTime;
		string format = step < TimeSpan.FromHours(24) ? "HH:mm" : end - start > TimeSpan.FromDays(7) ? "d MMM" : "ddd";
		List<TimeTick> ticks = [];

		for (DateTime wall = local.Date + (step * Math.Floor((local - local.Date) / step)); ; wall += step)
		{
			// The hour the spring change skips is on no clock.
			if (zone.IsInvalidTime(wall))
				continue;

			DateTimeOffset tick = new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(wall, DateTimeKind.Unspecified), zone));

			if (tick > end)
				return ticks;

			double x = (tick - start) / (end - start) * 100;

			if (tick >= start && x >= margin && x <= 100 - margin)
				ticks.Add(new TimeTick(tick, wall.ToString(format, CultureInfo.CurrentCulture)));
		}
	}
}
