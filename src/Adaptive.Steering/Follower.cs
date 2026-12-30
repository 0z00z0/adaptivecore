using System.Diagnostics.CodeAnalysis;

using NetDaemon.HassModel;

namespace Adaptive.Steering;

/// <summary>A value somebody other than the app gave a device.</summary>
/// <param name="Context">Home Assistant's own record of who: the user id, or the run of an automation.</param>
public sealed record ManualChange<T>(T Value, DateTimeOffset At, ChangeOrigin Origin, Context? Context);

/// <summary>One device as it stands.</summary>
/// <param name="Commanded">The last command, or the value set manually after it. This is what is remembered over a restart.</param>
/// <param name="Reported">Means something only while <paramref name="IsReporting"/>.</param>
/// <param name="Since">When the reported value came.</param>
/// <param name="IsNotFollowing">Asked twice or more without doing it.</param>
/// <param name="Outcome">What the last send did; <c>null</c> before the first and while one is out.</param>
/// <param name="Said">Home Assistant's own sentence to the last send.</param>
/// <param name="LookAgainAt">When the value is due to be sent again.</param>
/// <param name="IsKeptOff">Wanted on, and left off since a restart switches nothing on.</param>
public sealed record FollowerState<T>(
	Commanded<T>? Commanded,
	bool IsReporting,
	T? Reported,
	DateTimeOffset? Since,
	bool IsNotFollowing,
	ActionOutcome? Outcome,
	string? Said,
	DateTimeOffset? LookAgainAt,
	bool IsKeptOff);

/// <summary>
/// Brings one device to the wanted value, asks again where it does not follow, and tells the app's own changes from
/// other people's.
/// </summary>
/// <remarks>
///     Nothing is sent before <see cref="FirstLook"/> has settled what the device already holds. Every change of the
///     entity goes to <see cref="Heard"/> as it arrives. Each round then calls <see cref="Want"/>,
///     <see cref="Stop"/> or <see cref="WantNothing"/>. A device a first look found off is switched on only once the
///     app has wished it off, or wished nothing, in between, or where <see cref="Want"/> is told that it may.
/// </remarks>
public sealed class Follower<T>
{
	// Not one of the app's reasons: tells a value set at the device from a command.
	internal const string SetAtTheDevice = "set_at_the_device";

	private static readonly TimeSpan AnswerWindow = TimeSpan.FromSeconds(8);
	private static readonly TimeSpan FirstRepeat = TimeSpan.FromMinutes(1);
	private static readonly TimeSpan LongestRepeat = TimeSpan.FromMinutes(16);
	private static readonly TimeSpan HomeAssistantSettles = TimeSpan.FromMinutes(1);
	private static readonly TimeSpan LongestWaitForWhoTheAppIs = TimeSpan.FromMinutes(2);

	// A device that stamps its changes in whole seconds dates an answer before the command it answers.
	private static readonly TimeSpan WholeSeconds = TimeSpan.FromSeconds(1);

	private readonly string _entityId;
	private readonly DeviceKind<T> _kind;
	private readonly OwnCommands _own;
	private readonly TimeProvider _time;
	private readonly ILogger _logger;
	private readonly Func<bool> _automationsCount;
	private readonly RoomCommandLog? _commandLog;
	private readonly Lock _gate = new();

	private CommandContext _context;
	private Commanded<T>? _commanded;
	private bool _answered = true;
	private (T Value, DateTimeOffset Until)? _overtaken;

	private EntityState? _state;
	private Known? _reported;
	private Known? _settled;
	private DateTimeOffset? _since;

	private bool _looked;
	private DateTimeOffset? _waitingSince;

	private bool _takenOver;
	private bool _firstWishSeen;
	private Known? _firstWish;

	private bool _switchesNothingOn;
	private bool _keptOff;

	private Order? _wanted;
	private Known? _asked;
	private int _sends;
	private DateTimeOffset? _due;
	private bool _notFollowing;

	private bool _isOut;
	private ActionOutcome? _outcome;
	private string? _said;

	/// <param name="remembered">The last <see cref="FollowerState{T}.Commanded"/> before a restart; <c>null</c> where there is none.</param>
	/// <param name="automationsCount">Whether another automation's change is manual. Asked at every change.</param>
	/// <param name="commandLog">Gives the item's command log, from a function saying why the command was sent.</param>
	public Follower(
		string entityId,
		DeviceKind<T> kind,
		OwnCommands own,
		TimeProvider time,
		ILogger logger,
		Commanded<T>? remembered = null,
		Func<bool>? automationsCount = null,
		Func<Func<CommandContext>, RoomCommandLog>? commandLog = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(entityId);

		_entityId = entityId;
		_kind = kind ?? throw new ArgumentNullException(nameof(kind));
		_own = own ?? throw new ArgumentNullException(nameof(own));
		_time = time ?? throw new ArgumentNullException(nameof(time));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
		_automationsCount = automationsCount ?? (static () => true);
		_commandLog = commandLog?.Invoke(() => _context);
		_commanded = remembered;
		_takenOver = remembered is null;
	}

	/// <summary>Raised when <see cref="FollowerState{T}.Commanded"/> has changed, before the command goes out.</summary>
	public event Action? Changed;

	/// <summary>Whether what the device held at the start is settled. While not, <see cref="FirstLook"/> is called each round.</summary>
	public bool HasLooked
	{
		get
		{
			lock (_gate)
				return _looked;
		}
	}

	public FollowerState<T> State
	{
		get
		{
			lock (_gate)
				return new FollowerState<T>(
					_commanded,
					_reported is not null,
					_reported is { } reported ? reported.Value : default,
					_since,
					_notFollowing,
					_outcome,
					_said,
					_wanted is null ? null : _due,
					_keptOff);
		}
	}

	/// <summary>The sending in progress, away from the round. Never fails.</summary>
	internal Task Sending { get; private set; } = Task.CompletedTask;

	/// <summary>Compares the device with what is remembered, after a restart and on each new connection.</summary>
	/// <param name="homeAssistantStarted"><see cref="HomeAssistantFacts.LastStarted"/>. Where it matters and is not read yet, the device waits.</param>
	/// <param name="releasedAt">When the item's last hold ended.</param>
	/// <returns>A change made while nobody listened that counts as manual.</returns>
	public ManualChange<T>? FirstLook(EntityState? state, DateTimeOffset? homeAssistantStarted, DateTimeOffset? releasedAt) =>
		Sorted(() => Look(state, homeAssistantStarted, releasedAt));

	/// <summary>Takes in one change of the entity, as it arrives.</summary>
	/// <returns>The change, where it counts as manual. The device is then left alone until the next <see cref="Want"/>.</returns>
	public ManualChange<T>? Heard(StateChange change)
	{
		ArgumentNullException.ThrowIfNull(change);

		return Sorted(() => Sort(change));
	}

	/// <summary>Says what the device is to be. Sends where needed, without waiting for the answer.</summary>
	/// <param name="state">The app's own state id, for the command log.</param>
	/// <param name="isChosen">Whether a person asked for the value, which is sent even to a device taken over as it stands.</param>
	/// <param name="maySwitchOn">Whether the value may switch on a device the first look found off.</param>
	public void Want(
		T value, SteeringReason reason, string state, bool isChosen, CancellationToken token, bool maySwitchOn = false)
	{
		ArgumentNullException.ThrowIfNull(reason);

		Order? order;
		bool changed;

		lock (_gate)
		{
			Commanded<T>? before = _commanded;

			_wanted = new Order(value, reason, state, isChosen, maySwitchOn || isChosen, token);
			order = Next();
			changed = !ReferenceEquals(before, _commanded);
		}

		if (changed)
			Announce();

		if (order is not null)
			Sending = Task.Run(() => SendAsync(order), CancellationToken.None);
	}

	/// <summary>Leaves the device alone. Not for a device that is only away: its steps stand still by themselves.</summary>
	public void WantNothing()
	{
		lock (_gate)
		{
			LeaveAlone();

			if (_looked && _reported is not null)
			{
				_firstWishSeen = true;
				_firstWish = null;
				_switchesNothingOn = false;
			}
		}
	}

	/// <summary>Leaves the device alone while something stands in the way of what the app wishes.</summary>
	/// <remarks>The way opening is not a new wish, so it switches on nothing the first look left off.</remarks>
	public void Stop(T wished)
	{
		lock (_gate)
		{
			LeaveAlone();

			if (!_looked || _reported is not { } reported || _state is not { } state)
				return;

			if (!_firstWishSeen)
			{
				_firstWishSeen = true;
				_firstWish = new Known(wished);
			}

			if (!_kind.SwitchesOn(reported.Value, _kind.Fit(wished, state)))
				_switchesNothingOn = false;
		}
	}

	private void LeaveAlone()
	{
		_wanted = null;
		_asked = null;
		_notFollowing = false;
		_keptOff = false;
		Rest();
	}

	// A listener that fails, such as a full disk, must not stop a command already noted as sent.
	private void Announce()
	{
		try
		{
			Changed?.Invoke();
		}
		catch (Exception failure)
		{
			_logger.LogWarning(failure, "What {Entity} was last asked for could not be passed on.", _entityId);
		}
	}

	private async Task SendAsync(Order first)
	{
		for (Order? order = first; order is not null;)
		{
			ActionOutcome outcome;
			string? said;

			try
			{
				(outcome, said) = await _kind.Send(_entityId, order.Value, order.Reason, order.Token).ConfigureAwait(false);
			}
			catch (Exception failure)
			{
				(outcome, said) = (ActionOutcome.Failed, failure.Message);

				if (failure is not OperationCanceledException)
					_logger.LogWarning(failure, "Sending to {Entity} failed.", _entityId);
			}

			_logger.LogInformation(
				"{Entity} was asked for {Value} ({Reason}): {Outcome} {Said}", _entityId, order.Value, order.Reason.Id, outcome, said);

			_context = new CommandContext(order.Reason.Id, order.State);
			_commandLog?.Write(
				_entityId, "set", [new("value", order.Value), new("said", said)], outcome.ToString().ToLowerInvariant());

			bool changed;

			lock (_gate)
			{
				Commanded<T>? before = _commanded;

				_isOut = false;
				_outcome = outcome;
				_said = said;
				order = Next();
				changed = !ReferenceEquals(before, _commanded);
			}

			if (changed)
				Announce();
		}
	}

	/// <summary>What to send now, noted as sent; <c>null</c> where there is nothing.</summary>
	private Order? Next()
	{
		if (_isOut || !_looked || _wanted is not { } wanted || _reported is not { } reported || _state is not { } state
			|| wanted.Token.IsCancellationRequested)
			return null;

		DateTimeOffset now = _time.GetUtcNow();
		T value = _kind.Fit(wanted.Value, state);

		if (_kind.Same(reported.Value, value)
			|| (_commanded is { LandedAs: { } landed } last
				&& _kind.Same(last.Value, value)
				&& _kind.Same(reported.Value, landed.Value)))
		{
			// Counts as commanded without a send, or a later change back to the older command would pass for the app's own.
			if (_commanded is not { } standing || !_kind.Same(standing.Value, value))
				Command(new Commanded<T>(value, now, wanted.Reason.Id), answered: true);

			_asked = new Known(value);
			_notFollowing = false;
			_switchesNothingOn = _keptOff = false;
			Rest();

			return null;
		}

		_keptOff = _switchesNothingOn && !wanted.MaySwitchOn && _kind.SwitchesOn(reported.Value, value);

		if (_keptOff)
			return null;

		_switchesNothingOn = false;

		if (_takenOver && !wanted.IsChosen)
		{
			if (!_firstWishSeen)
			{
				_firstWishSeen = true;
				_firstWish = new Known(wanted.Value);
			}

			if (_firstWish is { } first && _kind.Same(first.Value, wanted.Value))
				return null;
		}

		if (_asked is not { } asked || !_kind.Same(asked.Value, value))
			Rest();

		if (_due is { } due && now < due)
			return null;

		if (_sends >= 2)
			_notFollowing = true;

		TimeSpan fade = _kind.Underway(reported.Value, value) ?? TimeSpan.Zero;

		_asked = new Known(value);
		_sends++;
		_due = now + fade + RepeatAfter(_sends);
		_outcome = null;
		_said = null;
		_isOut = true;

		Command(
			new Commanded<T>(
				value,
				now,
				wanted.Reason.Id,
				_commanded is { } previous && _kind.Same(previous.Value, value) ? previous.LandedAs : null),
			answered: false);

		_own.Expect(
			_entityId,
			answer => TryRead(answer, out T? seen)
				&& (_kind.Same(seen, value) || _kind.Rounded(value, seen) || _kind.Underway(seen, value) is not null),
			AnswerWindow + fade);

		return wanted with { Value = value };
	}

	private ManualChange<T>? Sorted(Func<ManualChange<T>?> sort)
	{
		ManualChange<T>? manual;
		bool changed;

		lock (_gate)
		{
			Commanded<T>? before = _commanded;

			manual = sort();
			changed = !ReferenceEquals(before, _commanded);
		}

		if (manual is not null)
			_logger.LogInformation("{Entity} was set to {Value} by {Origin}.", _entityId, manual.Value, manual.Origin);

		if (changed)
			Announce();

		return manual;
	}

	private ManualChange<T>? Look(EntityState? state, DateTimeOffset? homeAssistantStarted, DateTimeOffset? releasedAt)
	{
		_state = state;
		_looked = true;
		_switchesNothingOn = true;
		Rest();

		if (!TryRead(state, out T? value))
		{
			_reported = _settled = null;

			return null;
		}

		_reported = _settled = new Known(value);

		DateTimeOffset? setAt = _kind.SetAt(state);
		_since = setAt ?? _time.GetUtcNow();

		if (_commanded is not { } last || IsAnswerTo(last, value, setAt))
			return null;

		if (setAt is not { } at || at <= last.At || at <= releasedAt)
			return null;

		// A restart gives every entity new times, so only a time of the device's own says anything around one.
		if (IsHomeAssistantsTime(at, state))
		{
			if (homeAssistantStarted is not { } started)
			{
				_looked = false;

				return null;
			}

			if (at <= started + HomeAssistantSettles)
				return null;
		}

		ChangeOrigin origin = _own.Classify(state.Context);

		// Who the app is gets known a moment after the connection opens. It is waited for only so long, or a house
		// that never answers would leave the device unsteered.
		if (MayBeAPerson(origin, state.Context) && !_automationsCount())
		{
			_waitingSince ??= _time.GetUtcNow();

			if (_time.GetUtcNow() - _waitingSince < LongestWaitForWhoTheAppIs)
			{
				_looked = false;

				return null;
			}
		}

		_waitingSince = null;

		return SortByOrigin(value, at, origin, state.Context);
	}

	private ManualChange<T>? Sort(StateChange change)
	{
		EntityState? state = change.New;
		_state = state;

		if (!TryRead(state, out T? value))
		{
			_reported = _settled = null;

			return null;
		}

		Known now = new(value);
		_reported = now;

		// A device that comes back says what it holds, not that somebody set it.
		if (!TryRead(change.Old, out T? old))
		{
			_settled = now;
			_since = TimeOf(state);
			Rest();

			return null;
		}

		// Against the value last sorted, not the one before: many small steps within the tolerance add up to a change.
		if (_kind.Same((_settled ?? new Known(old)).Value, value))
		{
			_settled ??= now;

			return null;
		}

		DateTimeOffset at = TimeOf(state);
		_settled = now;
		_since = at;

		if (_commanded is { } last)
		{
			if (IsAnswerTo(last, value, at))
				return null;

			if (at < last.At)
				return null;
		}

		if (_overtaken is { } earlier && _time.GetUtcNow() < earlier.Until
			&& (_kind.Same(earlier.Value, value) || _kind.Rounded(earlier.Value, value)))
		{
			_overtaken = null;

			return null;
		}

		ChangeOrigin origin = _own.Classify(change);

		return origin is ChangeOrigin.Self ? null : SortByOrigin(value, at, origin, state.Context);
	}

	private ManualChange<T>? SortByOrigin(T value, DateTimeOffset at, ChangeOrigin origin, Context? context)
	{
		bool automationsCount = _automationsCount();

		if (_own.IsManual(origin, automationsCount) || (automationsCount && MayBeAPerson(origin, context)))
		{
			Command(new Commanded<T>(value, at, SetAtTheDevice), answered: true);

			// The wish is not sent over it before the app has asked for a value again.
			_wanted = null;
			_asked = new Known(value);
			_notFollowing = false;
			Rest();

			return new ManualChange<T>(value, at, origin, context);
		}

		// Two automations must not answer each other without a pause.
		if (_due is null && _commanded is { } last)
		{
			_asked ??= new Known(last.Value);
			_sends = 1;
			_due = _time.GetUtcNow() + FirstRepeat;
		}

		return null;
	}

	/// <summary>Whether a value is the device doing what it was last asked. Notes a rounding.</summary>
	private bool IsAnswerTo(Commanded<T> last, T value, DateTimeOffset? at)
	{
		if (_kind.Same(last.Value, value) || (last.LandedAs is { } landed && _kind.Same(landed.Value, value)))
		{
			_answered = true;
			_notFollowing = false;
			Rest();

			return true;
		}

		if (last.ReasonId == SetAtTheDevice || at is not { } moment || moment < last.At - WholeSeconds)
			return false;

		// Before the step on the way, since the last step may be both.
		if (moment <= last.At + AnswerWindow && _kind.Rounded(last.Value, value))
		{
			_commanded = last with { LandedAs = new Rounding<T>(value) };
			_answered = true;
			_notFollowing = false;
			Rest();

			return true;
		}

		return _kind.Underway(value, last.Value) is { } fade && moment <= last.At + AnswerWindow + fade;
	}

	private void Command(Commanded<T> next, bool answered)
	{
		// The answer to a command that was overtaken can still come, and is not somebody else's change.
		if (!_answered && _commanded is { } last && !_kind.Same(last.Value, next.Value))
			_overtaken = (last.Value, last.At + FirstRepeat);

		_commanded = next;
		_answered = answered;
		_takenOver = false;
	}

	private void Rest()
	{
		_sends = 0;
		_due = null;
	}

	private bool TryRead([NotNullWhen(true)] EntityState? state, [MaybeNullWhen(false)] out T value)
	{
		value = default;

		return state.AsUsableState() is not null && _kind.Read(state!, out value);
	}

	// The state's last change does not move with an attribute, and a value may be one.
	private DateTimeOffset TimeOf(EntityState state) =>
		_kind.SetAt(state) is { } at && at != Moment(state.LastChanged)
			? at
			: Moment(state.LastUpdated) ?? Moment(state.LastChanged) ?? _time.GetUtcNow();

	private static bool IsHomeAssistantsTime(DateTimeOffset at, EntityState state) =>
		at == Moment(state.LastChanged) || at == Moment(state.LastUpdated);

	private static DateTimeOffset? Moment(DateTime? at) => at is { } known ? new DateTimeOffset(known) : null;

	// The app's own user is not read yet, so a user id is a person's or another app's.
	private static bool MayBeAPerson(ChangeOrigin origin, Context? context) =>
		origin is ChangeOrigin.Unknown && context?.UserId is not null;

	private static TimeSpan RepeatAfter(int sends) =>
		sends > 5 ? LongestRepeat : FirstRepeat * (1 << (sends - 1));

	private sealed record Known(T Value);

	private sealed record Order(T Value, SteeringReason Reason, string State, bool IsChosen, bool MaySwitchOn, CancellationToken Token);
}
