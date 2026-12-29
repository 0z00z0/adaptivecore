namespace Adaptive.Overview;

/// <summary>The stretch of time a timeline draws. Both ends are whole hours on the household's clock.</summary>
public sealed record TimeWindow(DateTimeOffset Start, DateTimeOffset End, TimeZoneInfo Zone)
{
	// Whole hours, so the window steps once an hour and the labels hold still while being read.
	public static TimeWindow Around(DateTimeOffset now, TimeSpan back, TimeSpan ahead, TimeZoneInfo zone)
	{
		ArgumentNullException.ThrowIfNull(zone);

		DateTimeOffset start = FloorToHour(now - back, zone);
		DateTimeOffset end = FloorToHour(now + ahead, zone);

		if (end < now + ahead)
			end = end.AddHours(1);

		// PercentAt divides by the width.
		return new TimeWindow(start, end > start ? end : start.AddHours(1), zone);
	}

	public IReadOnlyList<TimeTick> Ticks => TimeTicks.Between(Start, End, Zone, most: 8);

	/// <summary>A position in per cent of the width. A moment outside the window falls outside 0 to 100.</summary>
	public double PercentAt(DateTimeOffset at) => (at - Start) / (End - Start) * 100;

	private static DateTimeOffset FloorToHour(DateTimeOffset at, TimeZoneInfo zone)
	{
		DateTimeOffset local = TimeZoneInfo.ConvertTime(at, zone);

		return new DateTimeOffset(local.Year, local.Month, local.Day, local.Hour, 0, 0, local.Offset);
	}
}
