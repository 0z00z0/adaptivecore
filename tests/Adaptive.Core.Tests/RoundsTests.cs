using System.Reactive.Subjects;
using System.Reflection;

using Adaptive.HomeAssistant;
using Adaptive.Steering;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.Client;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class RoundsTests : IAsyncLifetime
{
	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

	// Long enough for a round that should not come to have come.
	private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(250);

	private readonly FixedTime _time = new(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));
	private readonly TheHouseAsItIs _house = new(_ => true);
	private readonly Runner _runner = new();
	private readonly Warnings _warnings = new();
	private readonly CoreConnection _connection;

	private Rounds? _rounds;

	public RoundsTests() => _connection = new CoreConnection(
		_runner, () => new HomeAssistantAddress("example", 1, false, string.Empty, null), _house, _time, NullLogger<CoreConnection>.Instance);

	public async ValueTask InitializeAsync()
	{
		await _connection.StartAsync(default);
		await _runner.Running.Task.WaitAsync(Patience);
	}

	public async ValueTask DisposeAsync()
	{
		if (_rounds is not null)
			await _rounds.StopAsync(default);

		await _connection.StopAsync(default);
		_rounds?.Dispose();
		_connection.Dispose();
	}

	[Fact]
	public async Task Ten_changes_during_one_round_give_one_more()
	{
		TaskCompletionSource started = new(), goOn = new(), second = new();
		int count = 0;

		Open();
		await StartAsync(["a"], async (_, _) =>
		{
			switch (Interlocked.Increment(ref count))
			{
				case 1:
					started.SetResult();
					await goOn.Task;
					break;
				case 2:
					second.SetResult();
					break;
			}
		});

		await started.Task.WaitAsync(Patience);

		for (int change = 0; change < 10; change++)
			_connection.Changed();

		goOn.SetResult();
		await second.Task.WaitAsync(Patience);
		await Task.Delay(Quiet);

		Assert.Equal(2, Volatile.Read(ref count));
	}

	[Fact]
	public async Task One_failing_item_leaves_the_others_done_and_is_warned_about_once()
	{
		List<string> done = [];
		TaskCompletionSource twice = new();

		Open();
		await StartAsync(["a", "b", "c"], (item, _) =>
		{
			if (item == "b")
				throw new InvalidOperationException("Broken.");

			done.Add(item);

			if (done.Count == 2)
				_rounds!.Ask();
			else if (done.Count == 4)
				twice.SetResult();

			return Task.CompletedTask;
		});

		await twice.Task.WaitAsync(Patience);

		Assert.Equal(["a", "c", "a", "c"], done);
		Assert.Contains("b", Assert.Single(_warnings.Told), StringComparison.Ordinal);
	}

	[Fact]
	public async Task A_press_during_a_round_runs_before_the_next_and_in_the_order_pressed()
	{
		List<string> order = [];
		TaskCompletionSource started = new(), goOn = new(), second = new();

		Open();
		await StartAsync(["a"], async (_, _) =>
		{
			order.Add("round");

			if (order.Count > 1)
			{
				second.TrySetResult();
				return;
			}

			started.SetResult();
			await goOn.Task;
			order.Add("round over");
		});

		await started.Task.WaitAsync(Patience);
		_connection.Changed();

		Task<int> first = Press("first", 1);
		Task<int> last = Press("last", 2);

		goOn.SetResult();
		await second.Task.WaitAsync(Patience);

		Assert.Equal(1, await first);
		Assert.Equal(2, await last);
		Assert.Equal(["round", "round over", "first", "last", "round"], order);

		Task<int> Press(string name, int answer) => _rounds!.ActAsync(_ =>
		{
			order.Add(name);
			return Task.FromResult(answer);
		});
	}

	[Fact]
	public async Task No_round_runs_without_a_connection_and_the_first_on_each_is_a_first_look()
	{
		System.Threading.Channels.Channel<bool> looks = System.Threading.Channels.Channel.CreateUnbounded<bool>();

		await StartAsync(["a"], async (_, round) => await looks.Writer.WriteAsync(round.IsFirstLook));

		_rounds!.Ask();
		await Task.Delay(Quiet);
		Assert.False(looks.Reader.TryRead(out _));
		Assert.Null(_rounds.LastRoundAt);

		Open();
		Assert.True(await NextAsync());

		_rounds.Ask();
		Assert.False(await NextAsync());

		_runner.Closed.OnNext(default);
		_rounds.Ask();
		await Task.Delay(Quiet);
		Assert.False(looks.Reader.TryRead(out _));

		Open();
		Assert.True(await NextAsync());

		async Task<bool> NextAsync() => await looks.Reader.ReadAsync().AsTask().WaitAsync(Patience);
	}

	private void Open()
	{
		_house.CameUp(null!, null!);
		_runner.Opened.OnNext(DispatchProxy.Create<IHomeAssistantConnection, Nothing>());
	}

	private Task StartAsync(string[] items, Func<string, Round, Task> item)
	{
		_rounds = new Rounds(
			_connection,
			new RoundWork
			{
				Items = () => items,
				Item = async (id, round, _) =>
				{
					await item(id, round);
					return null;
				},

				// Out of the way: only what a test does starts a round.
				Interval = TimeSpan.FromHours(1)
			},
			_time,
			_warnings);

		return _rounds.StartAsync(default);
	}

	/// <summary>A connection that is only ever there or not.</summary>
	public class Nothing : DispatchProxy
	{
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
	}

	private sealed class Runner : IHomeAssistantRunner
	{
		public Subject<IHomeAssistantConnection> Opened { get; } = new();

		public Subject<DisconnectReason> Closed { get; } = new();

		public TaskCompletionSource Running { get; } = new();

		public IObservable<IHomeAssistantConnection> OnConnect => Opened;

		public IObservable<DisconnectReason> OnDisconnect => Closed;

		public IHomeAssistantConnection? CurrentConnection => null;

		public Task RunAsync(string host, int port, bool ssl, string token, TimeSpan timeout, CancellationToken cancelToken) =>
			RunAsync(host, port, ssl, token, string.Empty, timeout, cancelToken);

		public Task RunAsync(
			string host, int port, bool ssl, string token, string websocketPath, TimeSpan timeout, CancellationToken cancelToken)
		{
			Running.TrySetResult();

			return Task.Delay(Timeout.InfiniteTimeSpan, cancelToken);
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	private sealed class Warnings : ILogger<Rounds>
	{
		public List<string> Told { get; } = [];

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(
			LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (logLevel >= LogLevel.Warning)
				Told.Add(formatter(state, exception));
		}
	}
}
