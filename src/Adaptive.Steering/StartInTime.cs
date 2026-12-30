namespace Adaptive.Steering;

/// <summary>When to start what has a deadline.</summary>
/// <param name="BegunFor">Given back through <see cref="Wish{T}.BegunFor"/>.</param>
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
}
