using System.Collections.Concurrent;

namespace Adaptive.Steering;

/// <summary>Something of the app's that can stand in the way of steering an item.</summary>
/// <param name="Id">Snake case, for logs.</param>
/// <param name="Closing"><c>null</c> while the gate is open.</param>
public sealed record Gate(
	string Id,
	SteeringReason Reason,
	bool StopsAutomatic,
	bool StopsPresses,
	Func<GateClosing?> Closing);

/// <summary>A gate's answer that it is closed.</summary>
/// <param name="EntityId">What closes it, where one entity does.</param>
public sealed record GateClosing(string? EntityId = null);

/// <summary>The first gate that stands in the way of an item.</summary>
public sealed record ClosedGate(string Id, SteeringReason Reason, string? EntityId = null);

/// <summary>What the gates are asked about.</summary>
public enum GateUse
{
	Automatic,
	Press,
}

/// <summary>A device's last usable value.</summary>
public sealed record Reading<T>(T Value, DateTimeOffset Since);

/// <summary>One device as it stands.</summary>
/// <param name="KeptOff">Wanted on, and left off since a restart switches nothing on.</param>
public sealed record DeviceStanding<T>(Commanded<T>? Commanded, Reading<T>? Reported, bool Following, bool KeptOff);

/// <summary>One item as it stands.</summary>
/// <param name="State">The app's own state id.</param>
/// <param name="Reason">What a page says: the hold's, else the closed gate's, else the wish's.</param>
/// <param name="Devices">By entity id.</param>
public sealed record ItemStanding<T>(
	string State,
	SteeringReason Reason,
	ClosedGate? Closed,
	Hold<T>? Hold,
	DateTimeOffset? HoldEndsAt,
	IReadOnlyDictionary<string, DeviceStanding<T>> Devices);

/// <summary>The one answer to what stands in the way, for the round, a button and a page alike.</summary>
internal sealed class Gates(SteeringWords words, ILogger logger, Func<bool> connected, Func<bool> masterOn)
{
	// What was last logged per item, so that a round that finds nothing new is silent.
	private readonly ConcurrentDictionary<string, (string Gate, string? Entity)> _closed = new(StringComparer.Ordinal);

	/// <summary>The first closed gate, or <c>null</c>. Gates after it are not asked.</summary>
	/// <param name="itemOn">The item's own switch, from the app's settings.</param>
	/// <param name="reporting">Whether any device of the item reports.</param>
	public ClosedGate? FirstClosed(
		string itemId,
		GateUse use,
		Func<bool> itemOn,
		Func<bool> reporting,
		IReadOnlyList<Gate> gates)
	{
		ClosedGate? closed = Ask(use, itemOn, reporting, gates);

		// A press is one moment's question and would make the log flap.
		if (use == GateUse.Automatic)
			Log(itemId, closed);

		return closed;
	}

	private ClosedGate? Ask(GateUse use, Func<bool> itemOn, Func<bool> reporting, IReadOnlyList<Gate> gates)
	{
		if (!connected())
			return Own(words.NoConnection);

		if (!masterOn())
			return Own(words.MasterOff);

		if (!itemOn())
			return Own(words.ItemOff);

		if (!reporting())
			return Own(words.NotReporting);

		foreach (Gate gate in gates)
		{
			if (use == GateUse.Automatic ? !gate.StopsAutomatic : !gate.StopsPresses)
				continue;

			if (gate.Closing() is { } closing)
				return new ClosedGate(gate.Id, gate.Reason, closing.EntityId);
		}

		return null;

		static ClosedGate Own(SteeringReason reason) => new(reason.Id, reason);
	}

	private void Log(string itemId, ClosedGate? closed)
	{
		if (closed is null)
		{
			if (_closed.TryRemove(itemId, out _))
				logger.LogInformation("Nothing stands in the way of {Item} any more.", itemId);

			return;
		}

		(string, string?) now = (closed.Id, closed.EntityId);

		if (_closed.TryGetValue(itemId, out (string, string?) before) && before == now)
			return;

		_closed[itemId] = now;
		logger.LogInformation("{Item} is stopped by {Gate} {Entity}.", itemId, closed.Id, closed.EntityId);
	}
}
