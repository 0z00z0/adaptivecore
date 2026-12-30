namespace Adaptive.Steering;

/// <summary>When and why an item's last hold ended.</summary>
/// <param name="At">A change made at a device no later than this begins no new hold.</param>
/// <param name="ReasonId">One of <see cref="HoldEndings"/>, or the id of the app's own reason.</param>
public sealed record HoldEnd(DateTimeOffset At, string ReasonId);

/// <summary>The library's own reasons for a hold to end, for logs.</summary>
public static class HoldEndings
{
	public const string TimeUp = "time_up";
	public const string Automatic = "automatic";
	public const string SetToWish = "set_to_wish";
	public const string NewerWish = "newer_wish";
}

/// <summary>What one device reports now, and the last command to it.</summary>
internal readonly record struct DeviceNow<T>(EntityState? State, Commanded<T>? Commanded = null);

/// <summary>The values set manually, at most one hold per item. It sends nothing itself.</summary>
/// <param name="lengthFor">The app's length for an item, asked every time. <c>null</c>: until something else ends it.</param>
// A lock, since a page reads while a round writes.
internal sealed class Holds<T>(DeviceKind<T> kind, Func<string, TimeSpan?> lengthFor, SteeringWords words, TimeProvider time)
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, Hold<T>> _holds = new(StringComparer.Ordinal);
	private readonly Dictionary<string, HoldEnd> _ends = new(StringComparer.Ordinal);

	// Per device, since a newer wish ends only what was set before it.
	private readonly Dictionary<string, Dictionary<string, DateTimeOffset>> _setAt = new(StringComparer.Ordinal);

	// Only a touch can set an item to the wish: a plan that happens to pass the held value ends nothing.
	private readonly HashSet<string> _touched = new(StringComparer.Ordinal);

	public Hold<T>? Current(string itemId)
	{
		lock (_gate)
			return _holds.GetValueOrDefault(itemId);
	}

	public HoldEnd? LastEnd(string itemId)
	{
		lock (_gate)
			return _ends.GetValueOrDefault(itemId);
	}

	/// <summary>The exact moment time ends the item's hold, or <c>null</c> where time does not.</summary>
	public DateTimeOffset? EndsAt(string itemId)
	{
		lock (_gate)
			return _holds.TryGetValue(itemId, out Hold<T>? hold) ? EndOf(itemId, hold) : null;
	}

	/// <summary>Takes a manual change at a device.</summary>
	/// <param name="at">When the device was changed, also where the app was stopped then.</param>
	/// <returns><c>false</c> for a change from before the last release.</returns>
	public bool Changed(
		string itemId,
		string entityId,
		T value,
		DateTimeOffset at,
		ChangeOrigin origin,
		string? userId = null,
		string? automationId = null)
	{
		lock (_gate)
		{
			if (_ends.TryGetValue(itemId, out HoldEnd? end) && at <= end.At)
				return false;

			Touch(itemId, new Hold<T>(new Dictionary<string, T> { [entityId] = value }, at, null, origin, userId, automationId));

			return true;
		}
	}

	/// <summary>Takes a press that chooses values. A hold it begins stands until <see cref="Settle"/> ends it.</summary>
	/// <param name="closed">The reason of the first closed gate that stops presses.</param>
	/// <param name="reporting">Whether any device of the item reports.</param>
	/// <param name="length">The length the person chose; <c>null</c> for the app's.</param>
	public PressAnswer Press(
		string itemId,
		IReadOnlyDictionary<string, T> values,
		SteeringReason? closed,
		bool reporting,
		TimeSpan? length = null,
		string? userId = null)
	{
		if (Refusal(closed, reporting) is { } refusal)
			return refusal;

		lock (_gate)
			Touch(itemId, new Hold<T>(values, time.GetUtcNow(), length, ChangeOrigin.HaUser, userId));

		return new PressAnswer(true);
	}

	/// <summary>Takes a press on Automatic.</summary>
	public PressAnswer Automatic(string itemId, SteeringReason? closed, bool reporting)
	{
		if (Refusal(closed, reporting) is { } refusal)
			return refusal;

		// Kept without a hold too: a change made before the press may not have been sorted yet.
		lock (_gate)
			End(itemId, time.GetUtcNow(), HoldEndings.Automatic);

		return new PressAnswer(true);
	}

	/// <summary>Ends the item's hold for a reason of the app's own.</summary>
	/// <returns><c>null</c> where nothing was held.</returns>
	public HoldEnd? EndByApp(string itemId, SteeringReason reason)
	{
		lock (_gate)
			return _holds.ContainsKey(itemId) ? End(itemId, time.GetUtcNow(), reason.Id) : null;
	}

	/// <summary>Ends the item's hold where it is over. Called each round, after changes are sorted and before a value is
	/// picked, also while a gate is closed: time runs on then.</summary>
	/// <param name="devices">All the item's devices, by entity id.</param>
	/// <returns>The end, where the hold ended now.</returns>
	public HoldEnd? Settle(string itemId, Wish<T> wish, IReadOnlyDictionary<string, DeviceNow<T>> devices)
	{
		lock (_gate)
		{
			bool touched = _touched.Remove(itemId);

			if (!_holds.TryGetValue(itemId, out Hold<T>? hold))
				return null;

			DateTimeOffset now = time.GetUtcNow();

			if (EndOf(itemId, hold) is { } end && end <= now)
				return End(itemId, end, HoldEndings.TimeUp);

			// A chosen length is kept to, also where the value is what the app wishes already.
			if (hold.Length is not null)
				return null;

			if (wish.EndsHoldsFrom is { } from && from <= now)
			{
				Dictionary<string, T> left = hold.Values
					.Where(value => SetAt(itemId, value.Key, hold) >= from)
					.ToDictionary(StringComparer.Ordinal);

				if (left.Count == 0)
					return End(itemId, from, HoldEndings.NewerWish);

				if (left.Count < hold.Values.Count)
					_holds[itemId] = hold = hold with { Values = left };
			}

			return touched && IsAsWished(hold, wish, devices) ? End(itemId, now, HoldEndings.SetToWish) : null;
		}
	}

	/// <summary>Puts back what was remembered from before a restart.</summary>
	public void Restore(string itemId, Hold<T>? hold, HoldEnd? lastEnd)
	{
		lock (_gate)
		{
			if (hold is not null)
				_holds[itemId] = hold;

			if (lastEnd is not null)
				_ends[itemId] = lastEnd;
		}
	}

	/// <summary>Drops everything about an item the app no longer has.</summary>
	public void Forget(string itemId)
	{
		lock (_gate)
		{
			_holds.Remove(itemId);
			_ends.Remove(itemId);
			_touched.Remove(itemId);
			_setAt.Remove(itemId);
		}
	}

	private PressAnswer? Refusal(SteeringReason? closed, bool reporting) =>
		(closed ?? (reporting ? null : words.NotReporting)) is { } reason ? new PressAnswer(false, reason) : null;

	private void Touch(string itemId, Hold<T> touch)
	{
		// A hold that ran out before this touch, but is not settled yet, must not live on in the new one.
		if (_holds.TryGetValue(itemId, out Hold<T>? standing) && EndOf(itemId, standing) is { } end && end <= touch.Since)
		{
			End(itemId, end, HoldEndings.TimeUp);
			standing = null;
		}

		Dictionary<string, T> values = new(standing?.Values ?? touch.Values, StringComparer.Ordinal);

		// What is held from before a restart has only the hold's own time.
		if (standing is null || !_setAt.TryGetValue(itemId, out Dictionary<string, DateTimeOffset>? setAt))
			_setAt[itemId] = setAt = values.Keys.ToDictionary(
				entityId => entityId, _ => standing?.Since ?? touch.Since, StringComparer.Ordinal);

		foreach ((string entityId, T value) in touch.Values)
		{
			values[entityId] = value;
			setAt[entityId] = touch.Since;
		}

		_holds[itemId] = touch with
		{
			Values = values,
			// Changes from several devices may arrive out of order; the newest one counts.
			Since = standing is not null && standing.Since > touch.Since ? standing.Since : touch.Since
		};

		_touched.Add(itemId);
	}

	private DateTimeOffset? EndOf(string itemId, Hold<T> hold) => hold.Since + (hold.Length ?? lengthFor(itemId));

	private DateTimeOffset SetAt(string itemId, string entityId, Hold<T> hold) =>
		_setAt.TryGetValue(itemId, out Dictionary<string, DateTimeOffset>? setAt) && setAt.TryGetValue(entityId, out DateTimeOffset at)
			? at
			: hold.Since;

	private HoldEnd End(string itemId, DateTimeOffset at, string reasonId)
	{
		// Never before the change that began the hold, also where the device's clock is ahead.
		if (_holds.Remove(itemId, out Hold<T>? hold) && hold.Since > at)
			at = hold.Since;

		_touched.Remove(itemId);
		_setAt.Remove(itemId);

		return _ends[itemId] = new HoldEnd(at, reasonId);
	}

	private bool IsAsWished(Hold<T> hold, Wish<T> wish, IReadOnlyDictionary<string, DeviceNow<T>> devices)
	{
		// A held device the app wishes nothing for would be left as it is, so the hold still says something.
		if (hold.Values.Keys.Any(entityId => !wish.Values.ContainsKey(entityId)))
			return false;

		foreach ((string entityId, T wished) in wish.Values)
		{
			DeviceNow<T> device = devices.GetValueOrDefault(entityId);
			T? reported = default;
			bool reports = device.State is not null && kind.Read(device.State, out reported);

			if (hold.Values.TryGetValue(entityId, out T? held))
			{
				if (!IsSame(wished, held, reports ? device : default))
					return false;
			}
			// A silent device nobody has set cannot be at the wish or away from it.
			else if (reports && !IsSame(wished, reported!, device))
				return false;
		}

		return true;
	}

	private bool IsSame(T wished, T value, DeviceNow<T> device)
	{
		if (device.State is { } state)
			(wished, value) = (kind.Fit(wished, state), kind.Fit(value, state));

		return kind.Same(wished, value)
			|| (device.Commanded is { LandedAs: { } landed } commanded
				&& kind.Same(commanded.Value, wished)
				&& kind.Same(landed.Value, value));
	}
}
