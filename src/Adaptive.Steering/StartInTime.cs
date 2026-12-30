namespace Adaptive.Steering;

/// <summary>When to start what has a deadline.</summary>
/// <param name="BegunFor">The app keeps it and passes it back.</param>
/// <param name="LateBy">How long after the deadline it finishes.</param>
public sealed record StartInTime(DateTimeOffset StartAt, DateTimeOffset? BegunFor, TimeSpan LateBy)
{
	/// <summary>The part of the expected speed that is planned on, so that the start is early rather than late.</summary>
	public const double DefaultShare = 0.8;

	public bool StartNow => BegunFor is not null;

	/// <param name="takes">How long what is left takes at the expected speed.</param>
	public static StartInTime For(
		DateTimeOffset now,
		DateTimeOffset deadline,
		TimeSpan takes,
		DateTimeOffset? begunFor = null,
		double share = DefaultShare)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(share);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(share, 1);

		TimeSpan left = deadline - now;
		TimeSpan needed = takes > TimeSpan.Zero ? takes / share : TimeSpan.Zero;

		if (left <= TimeSpan.Zero)
			return new(deadline, null, TimeSpan.Zero);

		// Also when it goes faster than expected: stopping again would leave it unfinished.
		bool begun = begunFor == deadline || (needed > TimeSpan.Zero && needed >= left);

		return begun
			? new(now, deadline, needed > left ? needed - left : TimeSpan.Zero)
			: new(deadline - needed, null, TimeSpan.Zero);
	}

	/// <summary>The next deadline ahead, or <c>null</c>.</summary>
	public static DateTimeOffset? Earliest(
		DateTimeOffset now,
		TimeZoneInfo zone,
		IEnumerable<DateTimeOffset?> moments,
		IEnumerable<TimeOnly?> wallTimes) =>
		moments.Where(moment => moment > now)
			.Concat(wallTimes.Select(time => time is { } daily ? WallClock.Next(now, daily, zone) : (DateTimeOffset?)null))
			.Min();
}
