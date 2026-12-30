using System.Globalization;
using System.Reactive.Linq;

using NetDaemon.HassModel;

namespace Adaptive.Steering;

/// <summary>What is steered as one.</summary>
/// <param name="Id">Never a name: it is what the item is remembered by.</param>
/// <param name="Name">For the command log.</param>
/// <param name="Devices">Entity ids. A device belongs to one item.</param>
public sealed record SteeredItem(string Id, string Name, IReadOnlyCollection<string> Devices);

/// <summary>The question of what an item is to be now.</summary>
/// <param name="BegunFor">The <see cref="Wish{T}.BegunFor"/> last given, also before a restart. <c>null</c> once it has passed.</param>
/// <param name="SwitchOnAt">
/// The <see cref="Wish{T}.SwitchOnAt"/> last given, also before a restart. Once it has passed the wait is over.
/// </param>
public sealed record WishAsked(string ItemId, DateTimeOffset At, DateTimeOffset? BegunFor, DateTimeOffset? SwitchOnAt);

/// <summary>What the app gives the steering. The functions are asked every time, so they are to be quick.</summary>
public sealed record SteeringSetup<T>
{
	/// <summary>What is steered. An item left out is forgotten; an empty list counts as not read yet.</summary>
	public required Func<IReadOnlyCollection<SteeredItem>> Items { get; init; }

	public required DeviceKind<T> Kind { get; init; }

	public required Func<WishAsked, Wish<T>> Wish { get; init; }

	/// <summary>How long a manual value stands, by item. <c>null</c>: until something else ends it.</summary>
	public required Func<string, TimeSpan?> HoldLength { get; init; }

	/// <summary>What a person calls a device, by entity id.</summary>
	public required Func<string, string> DeviceName { get; init; }

	/// <summary>The app's switch for the whole house.</summary>
	public Func<bool> MasterOn { get; init; } = static () => true;

	/// <summary>An item's own switch.</summary>
	public Func<string, bool> ItemOn { get; init; } = static _ => true;

	/// <summary>What else can stand in the way of an item, the first to be named first.</summary>
	public Func<string, IReadOnlyList<Gate>> Gates { get; init; } = static _ => [];

	/// <summary>Whether another automation's change counts as manual, by item.</summary>
	public Func<string, bool> AutomationsCount { get; init; } = static _ => true;

	/// <summary>The longest time from one round to the next.</summary>
	public TimeSpan Interval { get; init; } = TimeSpan.FromMinutes(1);
}

/// <summary>Keeps every item at what the app wishes, holds what is set manually, and remembers both over a restart.</summary>
public sealed class Steering<T> : IDisposable
{
	private const string NotFollowingKind = "not_following";

	private readonly SteeringSetup<T> _setup;
	private readonly CoreConnection _connection;
	private readonly TheHouseAsItIs _house;
	private readonly HomeAssistantFacts _facts;
	private readonly OwnCommands _own;
	private readonly StandingFaults _faults;
	private readonly CommandLog _commandLog;
	private readonly TimeZoneInfo _zone;
	private readonly TimeProvider _time;
	private readonly SteeringWords _words;
	private readonly ILogger _logger;
	private readonly Holds<T> _holds;
	private readonly Gates _gates;
	private readonly SteeringMemory<T> _memory;
	private readonly CancellationTokenSource _stopping = new();

	// Replaced whole by the loop alone, since pages and the change stream read them meanwhile.
	private volatile Dictionary<string, Item> _items = [];
	private volatile Dictionary<string, Device> _devices = [];

	private volatile Listening? _listening;
	private Task _reporting = Task.CompletedTask;

	internal Steering(
		SteeringSetup<T> setup,
		CoreConnection connection,
		TheHouseAsItIs house,
		HomeAssistantFacts facts,
		OwnCommands own,
		StandingFaults faults,
		StateStoreRegistry registry,
		CommandLog commandLog,
		TimeZoneInfo zone,
		TimeProvider time,
		IStringLocalizer<SteeringStrings> words,
		ILoggerFactory loggers)
	{
		_setup = setup;
		_connection = connection;
		_house = house;
		_facts = facts;
		_own = own;
		_faults = faults;
		_commandLog = commandLog;
		_zone = zone;
		_time = time;
		_words = new SteeringWords(words);
		_logger = loggers.CreateLogger("Adaptive.Steering");
		_holds = new Holds<T>(setup.Kind, setup.HoldLength, _words, time);
		_gates = new Gates(_words, _logger, () => connection.IsOpen, setup.MasterOn);
		_memory = new SteeringMemory<T>(registry, time, _logger);
		Rounds = new Rounds(
			connection,
			new RoundWork { Items = ReadItems, Item = GoThroughAsync, Interval = setup.Interval },
			time,
			loggers.CreateLogger<Rounds>());
	}

	/// <summary>Asked for one, such as after a changed setting, it goes through every item again.</summary>
	public Rounds Rounds { get; }

	/// <summary>Every sending in progress.</summary>
	internal Task Sending => Task.WhenAll(_devices.Values.Select(device => device.Follower.Sending));

	/// <summary>Takes a press that chooses values, by entity id. They stand until the hold ends.</summary>
	/// <param name="length">
	/// The length the person chose, which is kept to even where the values are what the app wishes. <c>null</c>: the app's.
	/// </param>
	/// <param name="userId">The Home Assistant user who pressed.</param>
	public Task<PressAnswer> SetAsync(
		string itemId, IReadOnlyDictionary<string, T> values, TimeSpan? length = null, string? userId = null)
	{
		ArgumentNullException.ThrowIfNull(values);

		return PressAsync(itemId, closed => _holds.Press(itemId, values, closed, reporting: true, length, userId));
	}

	/// <summary>Takes a press on Automatic: what is held ends, and the app's wish counts again.</summary>
	public Task<PressAnswer> AutomaticAsync(string itemId) =>
		PressAsync(itemId, closed => _holds.Automatic(itemId, closed, reporting: true));

	/// <summary>Ends what is held for a reason of the app's own, such as a room being empty. May be called from the wish.</summary>
	/// <returns><c>false</c> where nothing was held.</returns>
	public bool EndHold(string itemId, SteeringReason reason)
	{
		ArgumentNullException.ThrowIfNull(reason);

		if (_holds.EndByApp(itemId, reason) is not { } end)
			return false;

		Ended(itemId, end);
		Save();
		Rounds.Ask();

		return true;
	}

	/// <summary>One item as it stands, or <c>null</c> before it has been gone through.</summary>
	public ItemStanding<T>? Standing(string itemId)
	{
		if (!_items.TryGetValue(itemId, out Item? item) || item.Last is not { } last)
			return null;

		Hold<T>? hold = _holds.Current(itemId);
		DateTimeOffset? endsAt = _holds.EndsAt(itemId);

		return new ItemStanding<T>(
			last.Wish.State,
			hold is not null ? HeldReason(endsAt) : last.Closed?.Reason ?? last.Wish.Reason,
			last.Closed,
			hold,
			endsAt,
			item.Devices.ToDictionary(device => device.EntityId, StandingOf, StringComparer.Ordinal));
	}

	public void Dispose()
	{
		_stopping.Cancel();
		_listening?.Dispose();
		Rounds.Dispose();
	}

	private static DeviceStanding<T> StandingOf(Device device)
	{
		FollowerState<T> state = device.Follower.State;

		return new DeviceStanding<T>(
			state.Commanded,
			state is { IsReporting: true, Since: { } since } ? new Reading<T>(state.Reported!, since) : null,
			device.NotFollowing is null,
			state.IsKeptOff);
	}

	private SteeringReason HeldReason(DateTimeOffset? endsAt) =>
		endsAt is { } end ? _words.HeldUntil(() => Moment(end, withDay: end - _time.GetUtcNow() >= TimeSpan.FromDays(1))) : _words.Held;

	private string Moment(DateTimeOffset at, bool withDay) =>
		TimeZoneInfo.ConvertTime(at, _zone).ToString(withDay ? "yyyy-MM-dd HH:mm" : "HH:mm", CultureInfo.InvariantCulture);

	private Task<PressAnswer> PressAsync(string itemId, Func<SteeringReason?, PressAnswer> press) => Rounds.ActAsync(_ =>
	{
		Item? item = _items.GetValueOrDefault(itemId);

		// An item that is not there reports nothing, so its press is refused.
		SteeringReason? closed = _gates.FirstClosed(
			itemId,
			GateUse.Press,
			() => _setup.ItemOn(itemId),
			() => item is not null && item.Devices.Any(IsReporting),
			_setup.Gates(itemId))?.Reason;

		if (item is null)
			return Task.FromResult(new PressAnswer(false, closed));

		PressAnswer answer;

		lock (item.Gate)
			answer = press(closed);

		if (answer.Taken)
		{
			item.AskedOn = _connection.TimesOpened;
			Save();
		}

		return Task.FromResult(answer);
	});

	private bool IsReporting(Device device) =>
		_house.StateOf(device.EntityId) is { } state && state.AsUsableState() is not null && _setup.Kind.Read(state, out _);

	// Called at the start of every round.
	private IReadOnlyCollection<string> ReadItems()
	{
		IReadOnlyCollection<SteeredItem> listed = _setup.Items();

		if (listed.Count == 0)
			return [];

		Dictionary<string, Item> before = _items;
		Dictionary<string, Item> items = new(StringComparer.Ordinal);
		Dictionary<string, Device> devices = new(StringComparer.Ordinal);

		foreach (SteeredItem one in listed)
		{
			Item item = before.GetValueOrDefault(one.Id) ?? Create(one.Id, isStart: before.Count == 0);

			item.Devices = [.. one.Devices.Distinct(StringComparer.Ordinal).Select(entityId =>
				item.Devices.FirstOrDefault(device => device.EntityId == entityId) ?? Create(item, one.Name, entityId))];
			items[one.Id] = item;

			foreach (Device device in item.Devices)
				devices[device.EntityId] = device;
		}

		foreach (string gone in before.Keys.Except(items.Keys))
			_holds.Forget(gone);

		_items = items;
		_devices = devices;

		Listen();
		Save();

		// What the last round found. Away from the round, which waits for no answer.
		if (_reporting.IsCompleted)
			_reporting = ReportAsync();

		return items.Keys;
	}

	private Item Create(string itemId, bool isStart)
	{
		ItemNotes<T>? notes = isStart ? _memory.Remembered.GetValueOrDefault(itemId) : null;

		_holds.Restore(itemId, notes?.Hold, notes?.LastEnd);

		return new Item(itemId, notes?.Devices ?? []) { BegunFor = notes?.BegunFor, SwitchOnAt = notes?.SwitchOnAt };
	}

	private Device Create(Item item, string itemName, string entityId)
	{
		// Once: a device that is left out and comes back is a new device.
		item.Notes.Remove(entityId, out DeviceNotes<T>? notes);

		Follower<T> follower = new(
			entityId,
			_setup.Kind,
			_own,
			_time,
			_logger,
			notes?.Commanded,
			() => _setup.AutomationsCount(item.Id),
			context => _commandLog.For(item.Id, itemName, () => TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _zone), context));

		follower.Changed += Save;

		return new Device(entityId, item, follower) { NotFollowing = notes?.NotFollowing };
	}

	private void Listen()
	{
		if (_house.Context is not { } house || ReferenceEquals(_listening?.House, house))
			return;

		_listening?.Dispose();

		ChangeNames names = new(house, _logger);

		_listening = new Listening(house, names, house.StateAllChanges().SubscribeSafe(change => Heard(change, names), _logger));
	}

	private void Heard(StateChange change, ChangeNames names)
	{
		if (change.EntityId() is not { } entityId || !_devices.TryGetValue(entityId, out Device? device))
			return;

		bool isManual = false;

		// The hold is in place before the round can hand this device another value.
		lock (device.Item.Gate)
			if (device.Follower.Heard(change) is { } manual)
			{
				Hold(device, manual, names);
				isManual = true;
			}

		if (isManual)
			Save();

		Rounds.Ask();
	}

	private void Hold(Device device, ManualChange<T> change, ChangeNames? names) => _holds.Changed(
		device.Item.Id,
		device.EntityId,
		change.Value,
		change.At,
		change.Origin,
		change.Origin is ChangeOrigin.Automation ? null : change.Context?.UserId,
		change.Origin is ChangeOrigin.Automation ? names?.AutomationEntityId(change.Context) : null);

	private Task<DateTimeOffset?> GoThroughAsync(string itemId, Round round, CancellationToken token) =>
		Task.FromResult(_items.TryGetValue(itemId, out Item? item) ? GoThrough(item, round, token) : null);

	private DateTimeOffset? GoThrough(Item item, Round round, CancellationToken token)
	{
		int opened = _connection.TimesOpened;

		if (item.LookedOn != opened)
			(item.LookedOn, item.LookedAt) = (opened, round.At);

		lock (item.Gate)
			foreach (Device device in item.Devices)
				if ((round.IsFirstLook || !device.Follower.HasLooked)
					&& device.Follower.FirstLook(
						_house.StateOf(device.EntityId), _facts.LastStarted, _holds.LastEnd(item.Id)?.At) is { } change)
					Hold(device, change, _listening?.Names);

		Wish<T> wish = _setup.Wish(new WishAsked(
			item.Id, round.At, item.BegunFor is { } begun && begun > round.At ? begun : null, item.SwitchOnAt));
		ClosedGate? closed = _gates.FirstClosed(
			item.Id,
			GateUse.Automatic,
			() => _setup.ItemOn(item.Id),
			() => item.Devices.Any(IsReporting),
			_setup.Gates(item.Id));

		if (closed?.Id == _words.MasterOff.Id || closed?.Id == _words.ItemOff.Id)
			item.WasSwitchedOff = true;
		else if (item.WasSwitchedOff)
			// Only a person turns these switches.
			(item.WasSwitchedOff, item.AskedOn) = (false, opened);

		bool waitIsOver = item.SwitchOnAt <= round.At;

		if (waitIsOver)
			item.WaitOverOn = opened;

		Hold<T>? hold;

		lock (item.Gate)
		{
			HoldEnd? end = _holds.Settle(item.Id, wish, item.Devices.ToDictionary(
				device => device.EntityId,
				device => new DeviceNow<T>(_house.StateOf(device.EntityId), device.Follower.State.Commanded),
				StringComparer.Ordinal));

			if (end is not null)
				Ended(item.Id, end);

			hold = _holds.Current(item.Id);

			bool isChosen = item.AskedOn == opened;
			bool maySwitchOn = item.WaitOverOn == opened || wish.ReadAt > item.LookedAt;

			// While no device reports, what each was asked for stands still until it is back.
			if (closed?.Id != _words.NotReporting.Id)
				foreach (Device device in item.Devices)
				{
					if (closed is null && hold is not null && hold.Values.TryGetValue(device.EntityId, out T? held))
						device.Follower.Want(held, _words.Held, wish.State, isChosen, token);
					else if (!wish.Values.TryGetValue(device.EntityId, out T? wished))
						device.Follower.WantNothing();
					else if (closed is not null || hold is not null)
						device.Follower.Stop(wished);
					else
						device.Follower.Want(wished, wish.Reason, wish.State, isChosen, token, maySwitchOn);
				}
		}

		foreach (Device device in item.Devices)
			Judge(device);

		item.BegunFor = wish.BegunFor;

		if (wish.SwitchOnAt > round.At)
			item.SwitchOnAt = wish.SwitchOnAt;
		// A wait that is over is kept until nothing stands in the way of carrying it out.
		else if (!waitIsOver || (closed is null && hold is null))
			item.SwitchOnAt = null;

		item.Last = new Outcome(wish, closed);
		Save();

		return item.Devices
			.Select(device => device.Follower.State.LookAgainAt)
			.Append(wish.LookAgainAt)
			.Append(item.SwitchOnAt)
			.Append(_holds.EndsAt(item.Id))
			.Where(moment => moment > round.At)
			.Min();
	}

	private void Judge(Device device)
	{
		FollowerState<T> state = device.Follower.State;

		if (state.IsNotFollowing)
		{
			// Not before the answer is in, or Home Assistant's own sentence would come as another fault.
			if (state.Outcome is not null)
				device.NotFollowing ??= new NotFollowing(state.Since ?? _time.GetUtcNow(), state.Said);
		}
		else if (device.Follower.HasLooked && state is { IsReporting: true, LookAgainAt: null })
			device.NotFollowing = null;
	}

	private void Ended(string itemId, HoldEnd end) =>
		_logger.LogInformation("What was set manually in {Item} ended: {Reason}.", itemId, end.ReasonId);

	private void Save()
	{
		if (_items.Count > 0)
			_memory.Save(() => _items.Values.ToDictionary(item => item.Id, NotesOf, StringComparer.Ordinal));
	}

	private ItemNotes<T> NotesOf(Item item) => new(
		_holds.Current(item.Id),
		_holds.LastEnd(item.Id),
		item.BegunFor,
		item.SwitchOnAt,
		item.Devices.ToDictionary(
			device => device.EntityId,
			device => new DeviceNotes<T>(device.Follower.State.Commanded, device.NotFollowing),
			StringComparer.Ordinal));

	private async Task ReportAsync()
	{
		try
		{
			await _faults.ReportAsync(
				NotFollowingKind,
				() => _words.NotFollowingTitle,
				() => _words.NotFollowingHeading,
				[.. _devices.Values.Select(FaultOf).OfType<StandingFault>()],
				_stopping.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The app is stopping, or the connection closed under the call.
		}
		catch (Exception failure)
		{
			_logger.LogWarning(failure, "Devices that do not respond could not be told about.");
		}
	}

	private StandingFault? FaultOf(Device device) =>
		device.NotFollowing is not { } fault ? null : new StandingFault(device.EntityId, () =>
		{
			string name = _setup.DeviceName(device.EntityId);

			// The day always, or the text would change by itself and be told again.
			string since = Moment(fault.Since, withDay: true);

			return fault.Said is { Length: > 0 } said ? _words.NotFollowingSaid(name, since, said) : _words.NotFollowing(name, since);
		});

	/// <summary>What the last round found.</summary>
	private sealed record Outcome(Wish<T> Wish, ClosedGate? Closed);

	private sealed record Listening(IHaContext House, ChangeNames Names, IDisposable Subscription) : IDisposable
	{
		public void Dispose()
		{
			Subscription.Dispose();
			Names.Dispose();
		}
	}

	private sealed class Item(string id, Dictionary<string, DeviceNotes<T>> notes)
	{
		public volatile IReadOnlyList<Device> Devices = [];

		public volatile Outcome? Last;

		public string Id => id;

		/// <summary>What is remembered of devices not made yet.</summary>
		public Dictionary<string, DeviceNotes<T>> Notes => notes;

		/// <summary>Held from a change being sorted until its hold is in place, and while values are handed out.</summary>
		public Lock Gate { get; } = new();

		// These three are a connection's number, so that a new connection starts afresh.
		public int LookedOn { get; set; }

		public int AskedOn { get; set; }

		public int WaitOverOn { get; set; }

		public DateTimeOffset LookedAt { get; set; }

		public bool WasSwitchedOff { get; set; }

		public DateTimeOffset? BegunFor { get; set; }

		public DateTimeOffset? SwitchOnAt { get; set; }
	}

	private sealed class Device(string entityId, Item item, Follower<T> follower)
	{
		public volatile NotFollowing? NotFollowing;

		public string EntityId => entityId;

		public Item Item => item;

		public Follower<T> Follower => follower;
	}
}
