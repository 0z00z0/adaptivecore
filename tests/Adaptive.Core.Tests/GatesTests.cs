using Adaptive.Steering;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class GatesTests : IDisposable
{
	private readonly ServiceProvider _services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();

	private readonly List<string> _asked = [];

	private readonly Lines _log = new();

	private bool _masterOn = true;

	public void Dispose() => _services.Dispose();

	[Fact]
	public void The_first_closed_gate_is_named_and_later_ones_are_never_asked()
	{
		Gate[] gates = [Gate("open", closed: false), Gate("first", closed: true), Gate("second", closed: true)];
		Gates judge = Judge();

		ClosedGate? closed = Ask(judge, GateUse.Automatic, gates);

		Assert.Equal(("first", "switch.first"), (closed!.Id, closed.EntityId));
		Assert.Equal(["open", "first"], _asked);

		_asked.Clear();
		_masterOn = false;

		Assert.Equal("master_off", Ask(judge, GateUse.Press, gates)!.Id);
		Assert.Empty(_asked);
	}

	[Fact]
	public void A_gate_that_stops_only_automatic_steering_lets_a_press_through()
	{
		Gate[] gates = [Gate("away", closed: true, stopsPresses: false)];
		Gates judge = Judge();

		Assert.Null(Ask(judge, GateUse.Press, gates));
		Assert.Equal("away", Ask(judge, GateUse.Automatic, gates)!.Id);
	}

	[Fact]
	public void A_change_of_closed_gate_is_logged_once()
	{
		Gates judge = Judge();
		Gate[] closed = [Gate("window", closed: true)];
		Gate[] open = [Gate("window", closed: false)];

		Ask(judge, GateUse.Automatic, open);
		Assert.Empty(_log.Written);

		Ask(judge, GateUse.Automatic, closed);
		Ask(judge, GateUse.Automatic, closed);
		Ask(judge, GateUse.Press, open);
		Ask(judge, GateUse.Automatic, closed);
		Assert.Single(_log.Written);

		Ask(judge, GateUse.Automatic, open);
		Ask(judge, GateUse.Automatic, open);
		Assert.Equal(2, _log.Written.Count);
	}

	private Gates Judge() => new(
		new SteeringWords(_services.GetRequiredService<IStringLocalizer<SteeringStrings>>()),
		_log,
		() => true,
		() => _masterOn);

	private static ClosedGate? Ask(Gates judge, GateUse use, Gate[] gates) =>
		judge.FirstClosed("room_a", use, () => true, () => true, gates);

	private Gate Gate(string id, bool closed, bool stopsPresses = true) => new(
		id,
		new SteeringReason(id, () => id),
		StopsAutomatic: true,
		stopsPresses,
		() =>
		{
			_asked.Add(id);
			return closed ? new GateClosing("switch." + id) : null;
		});

	private sealed class Lines : ILogger
	{
		public List<string> Written { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(
			LogLevel logLevel,
			EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter) => Written.Add(formatter(state, exception));
	}
}
