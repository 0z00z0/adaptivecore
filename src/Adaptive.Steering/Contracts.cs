namespace Adaptive.Steering;

/// <summary>Why something is done or not. <paramref name="Id"/> is snake case, for logs.</summary>
/// <param name="Text">The sentence, in the language of whoever asks.</param>
public sealed record SteeringReason(string Id, Func<string> Text);

/// <summary>What the app wants an item's devices to be now.</summary>
/// <param name="Values">By entity id. A device not named is left alone.</param>
/// <param name="State">The app's own state id.</param>
/// <param name="LookAgainAt">When the answer may change by time alone.</param>
/// <param name="EndsHoldsFrom">What was set manually before this moment ends.</param>
/// <param name="BegunFor">The deadline the item has begun for, from <see cref="StartInTime.BegunFor"/>. Remembered, and given back in the next question.</param>
/// <param name="SwitchOnAt">
/// When a wait ends and the item is to be switched on. Remembered, and given back in the next question. One that has
/// passed when the app is back is carried out at once, unlike any other switching on after a restart.
/// </param>
/// <param name="ReadAt">When the reading behind the wish was taken. A new one lets the wish switch on after a restart.</param>
public sealed record Wish<T>(
	IReadOnlyDictionary<string, T> Values,
	SteeringReason Reason,
	string State,
	DateTimeOffset? LookAgainAt = null,
	DateTimeOffset? EndsHoldsFrom = null,
	DateTimeOffset? BegunFor = null,
	DateTimeOffset? SwitchOnAt = null,
	DateTimeOffset? ReadAt = null);

/// <summary>Values set manually that stand instead of the wish for a while.</summary>
/// <param name="Values">By entity id. A device not named is left alone.</param>
/// <param name="Length">What the person chose. It stands for all of it, whatever the app wishes. <c>null</c> where the app's length counts.</param>
public sealed record Hold<T>(
	IReadOnlyDictionary<string, T> Values,
	DateTimeOffset Since,
	TimeSpan? Length,
	ChangeOrigin Origin,
	string? UserId = null,
	string? AutomationId = null);

/// <summary>How a device rounded a value it was sent.</summary>
// A record of its own: a bare T? of a number or a switch is never null.
public sealed record Rounding<T>(T Value);

/// <summary>The last command to a device.</summary>
public sealed record Commanded<T>(T Value, DateTimeOffset At, string ReasonId, Rounding<T>? LandedAs = null);

/// <summary>Reads a device's value from its state. <c>false</c> where the state says nothing usable.</summary>
public delegate bool ReadValue<T>(EntityState state, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out T value);

/// <summary>Sends a value to one device.</summary>
public delegate Task<(ActionOutcome Outcome, string? Said)> SendValue<in T>(
	string entityId, T value, SteeringReason reason, CancellationToken token);

/// <summary>What the library has to know about a kind of device, given by the app.</summary>
public sealed record DeviceKind<T>
{
	public required ReadValue<T> Read { get; init; }

	/// <summary>Whether two values are the same, within tolerance.</summary>
	public required Func<T, T, bool> Same { get; init; }

	public required SendValue<T> Send { get; init; }

	/// <summary>Whether going from the first value to the second switches the device on, which a restart alone never does.</summary>
	public required Func<T, T, bool> SwitchesOn { get; init; }

	/// <summary>Whether the second value can be the device's rounding of the first.</summary>
	public Func<T, T, bool> Rounded { get; init; } = static (_, _) => false;

	/// <summary>The nearest value the device can take, judged by what its state says it supports.</summary>
	public Func<T, EntityState, T> Fit { get; init; } = static (value, _) => value;

	/// <summary>How long, such as a fade, where the first value can be a step on the way to the second; otherwise <c>null</c>.</summary>
	public Func<T, T, TimeSpan?> Underway { get; init; } = static (_, _) => null;

	/// <summary>The device's own time of its last change, where it gives one.</summary>
	public Func<EntityState, DateTimeOffset?> SetAt { get; init; } =
		static state => state.LastChanged is { } at ? new DateTimeOffset(at) : null;
}

/// <summary>The answer to a press on a page.</summary>
/// <param name="Reason">Why it was not taken.</param>
public sealed record PressAnswer(bool Taken, SteeringReason? Reason = null);
