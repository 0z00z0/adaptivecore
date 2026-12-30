namespace Adaptive.Languages;

/// <summary>Between moments and the wall clock of a zone, across both clock changes.</summary>
public static class WallClock
{
	/// <summary>The wall time of a moment in <paramref name="zone"/>.</summary>
	public static TimeOnly TimeIn(this DateTimeOffset moment, TimeZoneInfo zone) =>
		TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, zone).DateTime);

	/// <summary>The date of a moment in <paramref name="zone"/>.</summary>
	public static DateOnly DayIn(this DateTimeOffset moment, TimeZoneInfo zone) =>
		DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, zone).DateTime);

	/// <summary>The next moment the wall clock shows <paramref name="time"/>, always later than <paramref name="now"/>.</summary>
	/// <remarks>
	///     A time the clock skips is the first moment after the gap. A time it shows twice is the first of the two only,
	///     so asked between them the answer is the next day.
	/// </remarks>
	public static DateTimeOffset Next(DateTimeOffset now, TimeOnly time, TimeZoneInfo zone)
	{
		ArgumentNullException.ThrowIfNull(zone);

		DateOnly day = now.DayIn(zone);
		DateTimeOffset next = On(day, time, zone);

		return next > now ? next : On(day.AddDays(1), time, zone);
	}

	private static DateTimeOffset On(DateOnly day, TimeOnly time, TimeZoneInfo zone)
	{
		DateTime wall = day.ToDateTime(time);

		if (zone.IsInvalidTime(wall))
		{
			// Clock changes fall on whole minutes, so the first minute that exists is the end of the gap.
			wall = day.ToDateTime(new TimeOnly(time.Hour, time.Minute));

			while (zone.IsInvalidTime(wall))
				wall = wall.AddMinutes(1);
		}

		// The larger offset is the earlier of two moments.
		TimeSpan offset = zone.IsAmbiguousTime(wall) ? zone.GetAmbiguousTimeOffsets(wall).Max() : zone.GetUtcOffset(wall);

		return new DateTimeOffset(wall, offset);
	}
}
