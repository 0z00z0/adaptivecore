using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Adaptive.Steering;

/// <summary>What one item's work is told about the round it is part of.</summary>
/// <param name="At">When the round started. The same for every item in it.</param>
/// <param name="IsFirstLook">
/// Whether the item has not yet been gone through on this connection. It stays so until the item's work has
/// succeeded once, so a failure in the first round does not lose it.
/// </param>
public sealed record Round(DateTimeOffset At, bool IsFirstLook);

/// <summary>What the app gives the rounds.</summary>
public sealed record RoundWork
{
	/// <summary>The ids of what is steered, asked for in every round.</summary>
	public required Func<IReadOnlyCollection<string>> Items { get; init; }

	/// <summary>
	/// Goes through one item, and gives the next moment its answer may change by time alone, or <c>null</c>.
	/// It never waits for a device's answer: the whole house would wait with it.
	/// </summary>
	public required Func<string, Round, CancellationToken, Task<DateTimeOffset?>> Item { get; init; }

	/// <summary>The longest time from one round to the next.</summary>
	public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(1);
}

/// <summary>Goes through every item, one round at a time, when something has changed and at least once an interval.</summary>
public sealed class Rounds : BackgroundService
{
	private readonly CoreConnection _connection;
	private readonly RoundWork _work;
	private readonly TimeProvider _time;
	private readonly ILogger<Rounds> _logger;

	// Room for one: a round reads everything afresh, so whatever arrives before it starts is covered by it.
	private readonly Channel<byte> _wanted =
		Channel.CreateBounded<byte>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

	private readonly ConcurrentQueue<Press> _presses = new();

	// Per item, the connection it was last gone through on. Only the loop touches these two.
	private readonly Dictionary<string, int> _seenOn = new(StringComparer.Ordinal);
	private readonly Dictionary<string, string> _failing = new(StringComparer.Ordinal);

	private string? _roundFailing;
	private long _lastRoundAt;
	private volatile bool _stopped;

	public Rounds(CoreConnection connection, RoundWork work, TimeProvider time, ILogger<Rounds> logger)
	{
		_connection = connection ?? throw new ArgumentNullException(nameof(connection));
		_work = work ?? throw new ArgumentNullException(nameof(work));
		_time = time ?? throw new ArgumentNullException(nameof(time));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));

		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(work.Interval, TimeSpan.Zero, nameof(work));
	}

	/// <summary>When a round last finished, or <c>null</c> before the first.</summary>
	public DateTimeOffset? LastRoundAt =>
		Volatile.Read(ref _lastRoundAt) is > 0 and long ticks ? new DateTimeOffset(ticks, TimeSpan.Zero) : null;

	/// <summary>Asks for a round. However many ask during one, exactly one more follows it.</summary>
	public void Ask() => _wanted.Writer.TryWrite(0);

	/// <summary>
	/// Runs what a person asked for between two rounds, in the order asked, and lets a round follow. It runs
	/// without a connection too, so that a press is always answered.
	/// </summary>
	/// <remarks>Awaited from an item's work or from another press it would wait for itself.</remarks>
	/// <returns>What <paramref name="act"/> gives. A failure in it reaches the caller and nobody else.</returns>
	public Task<TAnswer> ActAsync<TAnswer>(Func<CancellationToken, Task<TAnswer>> act)
	{
		ArgumentNullException.ThrowIfNull(act);

		// The caller goes on by itself, not inside the loop.
		TaskCompletionSource<TAnswer> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		_presses.Enqueue(new Press(
			async token =>
			{
				try
				{
					answer.TrySetResult(await act(token).ConfigureAwait(false));
				}
				catch (OperationCanceledException)
				{
					answer.TrySetCanceled(CancellationToken.None);
				}
				catch (Exception failure)
				{
					answer.TrySetException(failure);
				}
			},
			() => answer.TrySetCanceled(CancellationToken.None)));

		if (_stopped)
			DropPresses();
		else
			Ask();

		return answer.Task;
	}

	/// <inheritdoc/>
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		using ITimer timer = _time.CreateTimer(_ => Ask(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

		_connection.SomethingChanged += Ask;
		Ask();

		try
		{
			while (true)
			{
				await _wanted.Reader.ReadAsync(stoppingToken).ConfigureAwait(false);
				await RunPressesAsync(stoppingToken).ConfigureAwait(false);

				DateTimeOffset? next = await RunRoundAsync(stoppingToken).ConfigureAwait(false);

				timer.Change(Until(next), Timeout.InfiniteTimeSpan);
			}
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
			// The app is stopping.
		}
		finally
		{
			_connection.SomethingChanged -= Ask;
			_stopped = true;
			DropPresses();
		}
	}

	private async Task RunPressesAsync(CancellationToken stopping)
	{
		while (true)
		{
			// Taken before the queue is looked at: a press that comes after the look asks again by itself.
			_wanted.Reader.TryRead(out _);

			if (stopping.IsCancellationRequested || !_presses.TryDequeue(out Press? press))
				return;

			await press.Run(stopping).ConfigureAwait(false);
		}
	}

	private void DropPresses()
	{
		while (_presses.TryDequeue(out Press? press))
			press.Drop();
	}

	private async Task<DateTimeOffset?> RunRoundAsync(CancellationToken stopping)
	{
		stopping.ThrowIfCancellationRequested();

		// Read before asking whether it is open, so a connection that comes between the two gets its own first look.
		int opened = _connection.TimesOpened;

		if (!_connection.IsOpen)
			return null;

		DateTimeOffset at = _time.GetUtcNow();
		DateTimeOffset? next = null;

		try
		{
			IReadOnlyCollection<string> items = _work.Items();

			ForgetAllBut(items);

			foreach (string item in items)
			{
				// Without the connection the house reads as empty. The next one asks for a round of its own.
				if (!_connection.IsOpen || _connection.TimesOpened != opened)
					return null;

				DateTimeOffset? again = await RunItemAsync(item, at, opened, stopping).ConfigureAwait(false);

				// A moment already covered by this round would start the next one at once, without end.
				if (again > at && (next is null || again < next))
					next = again;
			}

			_roundFailing = null;
			Volatile.Write(ref _lastRoundAt, _time.GetUtcNow().UtcTicks);
		}
		catch (Exception failure) when (!stopping.IsCancellationRequested)
		{
			string what = Described(failure);

			_logger.Log(
				_roundFailing == what ? LogLevel.Debug : LogLevel.Warning,
				failure,
				"The round could not be run; the next one runs as usual.");
			_roundFailing = what;
		}

		return next;
	}

	private async Task<DateTimeOffset?> RunItemAsync(string item, DateTimeOffset at, int opened, CancellationToken stopping)
	{
		try
		{
			bool isFirstLook = _seenOn.GetValueOrDefault(item) != opened;
			DateTimeOffset? again = await _work.Item(item, new Round(at, isFirstLook), stopping).ConfigureAwait(false);

			_seenOn[item] = opened;
			_failing.Remove(item);

			return again;
		}
		catch (Exception failure) when (!stopping.IsCancellationRequested)
		{
			string what = Described(failure);

			_logger.Log(
				_failing.GetValueOrDefault(item) == what ? LogLevel.Debug : LogLevel.Warning,
				failure,
				"{Item} could not be gone through; it is tried again in the next round.",
				item);
			_failing[item] = what;

			return null;
		}
	}

	private void ForgetAllBut(IReadOnlyCollection<string> items)
	{
		foreach (string gone in _seenOn.Keys.Union(_failing.Keys).Except(items, StringComparer.Ordinal).ToList())
		{
			_seenOn.Remove(gone);
			_failing.Remove(gone);
		}
	}

	private TimeSpan Until(DateTimeOffset? next)
	{
		if (next is not { } moment)
			return _work.Interval;

		// Rounded up: a timer cuts to whole milliseconds, and a round just before the moment would change nothing.
		TimeSpan left = TimeSpan.FromMilliseconds(Math.Ceiling((moment - _time.GetUtcNow()).TotalMilliseconds));

		return left <= TimeSpan.Zero ? TimeSpan.Zero : left < _work.Interval ? left : _work.Interval;
	}

	private static string Described(Exception failure) => $"{failure.GetType().FullName}: {failure.Message}";

	private sealed record Press(Func<CancellationToken, Task> Run, Action Drop);
}
