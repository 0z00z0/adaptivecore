using System.Globalization;
using System.Reactive.Subjects;
using System.Reflection;
using System.Text.Json;

using Adaptive.HomeAssistant;
using Adaptive.Logging;
using Adaptive.Notices;
using Adaptive.Steering;
using Adaptive.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.Client;
using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

namespace Adaptive.Core.Tests;

/// <summary>A house of numbers, where 0 is off, that goes on while the app over it is stopped and started.</summary>
/// <remarks>Time stands still between the steps a test takes.</remarks>
internal sealed class MadeUpHouse : IAsyncDisposable
{
	public const string Item = "item-1";
	public const string First = "number.example_1";
	public const string Second = "number.example_2";
	public const string Person = "person-user";

	private const string AppUser = "app-user";

	private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
	private static readonly SteeringReason Plan = new("plan", () => "The plan");

	private readonly TemporaryFolder _folder = new();
	private readonly Dictionary<string, EntityState> _states = new(StringComparer.Ordinal);

	private App? _app;
	private DateTimeOffset _homeAssistantStarted;

	public MadeUpHouse()
	{
		_homeAssistantStarted = Time.Now.AddDays(-1);

		foreach (string device in new[] { First, Second })
			Put(device, "0", null, Time.Now.AddHours(-1));
	}

	public FixedTime Time { get; } = new(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));

	/// <summary>What is steered. Replaced by a test that changes it.</summary>
	public List<SteeredItem> Items { get; set; } = [new(Item, "Room A", [First])];

	/// <summary>The app's wish. Without one of its own: every device at <see cref="Wished"/>.</summary>
	public Func<WishAsked, Wish<double>>? Wish { get; set; }

	public double Wished { get; set; } = 21;

	public bool MasterOn { get; set; } = true;

	/// <summary>Devices that take a command and do nothing.</summary>
	public HashSet<string> Stuck { get; } = [];

	/// <summary>Every command sent, in order, over all runs.</summary>
	public List<(string Device, double Value)> Sent { get; } = [];

	/// <summary>The notices asked for: <c>create</c> or <c>dismiss</c>, and the text.</summary>
	public List<(string Action, string? Text)> Notices { get; } = [];

	public string MemoryPath => Path.Combine(_folder.Path, "state", "example-steering.json");

	public Steering<double> Steering => _app!.Steering;

	public ItemStanding<double> Standing => Steering.Standing(Item)!;

	public Wish<double> At(double value) => new(
		Items.SelectMany(item => item.Devices).ToDictionary(device => device, _ => value), Plan, "home");

	public async Task StartAsync()
	{
		_app = new App(this);
		await _app.StartAsync();
		await RoundAsync();
	}

	public async Task StopAsync()
	{
		if (_app is not null)
			await _app.DisposeAsync();

		_app = null;
	}

	/// <summary>Goes one whole round, and waits for what it sent.</summary>
	/// <remarks>One more round may follow by itself, so what a restart is to find changed is changed while the app is away.</remarks>
	public async Task RoundAsync()
	{
		int before = _app!.Rounds;
		Steering.Rounds.Ask();

		while (Volatile.Read(ref _app.Rounds) == before)
			await Task.Delay(1).WaitAsync(Patience);

		// Runs between rounds, so after the one just seen to begin.
		await Steering.Rounds.ActAsync(_ => Task.FromResult(0)).WaitAsync(Patience);
		await Steering.Sending.WaitAsync(Patience);
	}

	/// <summary>Lets time pass, with a round each minute.</summary>
	public async Task PassAsync(int minutes)
	{
		for (int minute = 0; minute < minutes; minute++)
		{
			Time.Now = Time.Now.AddMinutes(1);
			await RoundAsync();
		}
	}

	/// <summary>Somebody sets a device, also while the app is stopped.</summary>
	public void Set(string device, string value, string? user = Person) => Put(device, value, user, Time.Now);

	/// <summary>Home Assistant starts again: a new connection, and new times on everything.</summary>
	/// <param name="value">What every device then reports, where it is another value.</param>
	/// <param name="wished">The wish that has come meanwhile.</param>
	public async Task RestartHomeAssistantAsync(string? value = null, double? wished = null)
	{
		_app?.Close();
		_homeAssistantStarted = Time.Now;
		Wished = wished ?? Wished;

		foreach (string device in _states.Keys.ToList())
			_states[device] = State(device, value ?? _states[device].State!, null, Time.Now);

		if (_app is null)
			return;

		await _app.OpenAsync();
		await RoundAsync();
	}

	public async ValueTask DisposeAsync()
	{
		await StopAsync();
		_folder.Dispose();
	}

	private void Put(string device, string value, string? user, DateTimeOffset at)
	{
		EntityState? old = _states.GetValueOrDefault(device);
		EntityState now = _states[device] = State(device, value, user, at);

		_app?.Heard(old, now);
	}

	private static EntityState State(string device, string value, string? user, DateTimeOffset at) => new()
	{
		EntityId = device,
		State = value,
		LastChanged = at.UtcDateTime,
		LastUpdated = at.UtcDateTime,
		Context = new Context { Id = "context", UserId = user }
	};

	private Task<(ActionOutcome, string?)> SendAsync(string device, double value)
	{
		lock (Sent)
			Sent.Add((device, value));

		if (!Stuck.Contains(device))
			Put(device, value.ToString(CultureInfo.InvariantCulture), AppUser, Time.Now);

		return Task.FromResult<(ActionOutcome, string?)>((ActionOutcome.Called, null));
	}

	/// <summary>One run of the app.</summary>
	private sealed class App : IAsyncDisposable
	{
		public int Rounds;

		private readonly MadeUpHouse _house;
		private readonly Runner _runner = new();
		private readonly TheHouseAsItIs _model = new(_ => true);
		private readonly HomeAssistantFacts _facts;
		private readonly CoreConnection _connection;
		private readonly ServiceProvider _services;

		private Model? _context;

		public App(MadeUpHouse house)
		{
			_house = house;
			_facts = new HomeAssistantFacts(
				(command, _) => Task.FromResult<JsonElement?>(command == "get_states"
					? JsonSerializer.SerializeToElement(new[] { new { last_updated = house._homeAssistantStarted } })
					: null),
				house.Time);
			_connection = new CoreConnection(
				_runner,
				() => new HomeAssistantAddress("example", 1, false, string.Empty, null),
				_model,
				house.Time,
				NullLogger<CoreConnection>.Instance);

			NoticeLanguage language = new(() => "en-GB", [CultureInfo.GetCultureInfo("en-GB")]);

			ServiceCollection services = new();
			services.AddLogging().AddLocalization();
			services.AddSingleton<TimeProvider>(house.Time);
			services.AddSingleton(TimeZoneInfo.Utc);
			services.AddSingleton(_model);
			services.AddSingleton(_facts);
			services.AddSingleton(_connection);
			services.AddSingleton(new OwnCommands(house.Time, AppUser));
			services.AddSingleton(new CommandLog(house._folder.Path, () => false, NullLogger.Instance));
			services.AddSingleton(new StateStoreRegistry(
				house._folder.File("example.json"), NullLogger<StateStoreRegistry>.Instance));
			services.AddSingleton(language);
			services.AddSingleton(new HouseNotices("adaptive_example_", language, (action, fields, _) =>
			{
				lock (house.Notices)
					house.Notices.Add((action, fields.GetValueOrDefault("message") as string));

				return Task.FromResult(true);
			}));
			services.AddSingleton<StandingFaults>();
			services.AddAdaptiveSteering(_ => new SteeringSetup<double>
			{
				Items = () =>
				{
					Interlocked.Increment(ref Rounds);

					return house.Items;
				},
				Kind = new DeviceKind<double>
				{
					Read = static (EntityState state, out double value) =>
						double.TryParse(state.State, NumberStyles.Float, CultureInfo.InvariantCulture, out value),
					Same = static (one, other) => Math.Abs(one - other) < 0.05,
					SwitchesOn = static (from, to) => from == 0 && to > 0,
					Send = (device, value, _, _) => house.SendAsync(device, value)
				},
				Wish = asked => house.Wish?.Invoke(asked) ?? house.At(house.Wished),
				HoldLength = _ => TimeSpan.FromHours(2),
				DeviceName = device => device == First ? "Device A" : "Device B",
				MasterOn = () => house.MasterOn
			});

			_services = services.BuildServiceProvider();
			Steering = _services.GetRequiredService<Steering<double>>();
		}

		public Steering<double> Steering { get; }

		public async Task StartAsync()
		{
			await _connection.StartAsync(default);
			await _runner.Running.Task.WaitAsync(Patience);
			await OpenAsync();
			await Steering.Rounds.StartAsync(default);
		}

		public async Task OpenAsync()
		{
			await _facts.ReadAfreshAsync(default);

			IHaContext context = DispatchProxy.Create<IHaContext, Model>();
			_context = (Model)(object)context;
			_context.House = _house;
			_model.CameUp(context, null!);
			_runner.Opened.OnNext(DispatchProxy.Create<IHomeAssistantConnection, Nothing>());
		}

		public void Close()
		{
			_model.HasGone();
			_runner.Closed.OnNext(default);
		}

		public void Heard(EntityState? old, EntityState now) =>
			_context?.Changes.OnNext(new StateChange(new Entity((IHaContext)(object)_context, now.EntityId), old, now));

		public async ValueTask DisposeAsync()
		{
			await Steering.Rounds.StopAsync(default);
			await _connection.StopAsync(default);
			await _services.DisposeAsync();
		}
	}

	/// <summary>The house as the entity model gives it over one connection.</summary>
	public class Model : DispatchProxy
	{
		internal MadeUpHouse House { get; set; } = null!;

		internal Subject<StateChange> Changes { get; } = new();

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name switch
		{
			nameof(IHaContext.StateAllChanges) => Changes,
			"get_" + nameof(IHaContext.Events) => new Subject<Event>(),
			nameof(IHaContext.GetState) => House._states.GetValueOrDefault((string)args![0]!),
			nameof(IHaContext.GetAllEntities) => Array.Empty<Entity>(),
			_ => null
		};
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
}
