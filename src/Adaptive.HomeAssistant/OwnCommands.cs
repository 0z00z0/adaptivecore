using System.Text.Json;

using Adaptive.Engine;

using NetDaemon.HassModel;

namespace Adaptive.HomeAssistant;

/// <summary>Decides whether an entity changed because of the app or because of somebody else.</summary>
// A call hands back no context id, so two things are combined: what was expected, declared before each command,
// and the change's context. A late change read wrongly has to fail towards the app, never towards a person.
public sealed class OwnCommands : IDisposable
{
	private static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(8);
	private static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(1);

	private readonly TimeProvider _time;
	private readonly CoreConnection? _core;
	private readonly ILogger? _logger;
	private readonly Lock _gate = new();
	private readonly Dictionary<string, (Func<EntityState, bool> Landed, DateTimeOffset Until)> _expected = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, DateTimeOffset> _anything = new(StringComparer.OrdinalIgnoreCase);

	private volatile string? _ownUserId;
	private int _askedOn;
	private DateTimeOffset _askNotBefore;

	public OwnCommands(CoreConnection core, TimeProvider time, ILogger<OwnCommands> logger)
	{
		_core = core ?? throw new ArgumentNullException(nameof(core));
		_time = time ?? throw new ArgumentNullException(nameof(time));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));

		_core.SomethingChanged += AskWhoTheAppIs;
		AskWhoTheAppIs();
	}

	internal OwnCommands(TimeProvider time, string? ownUserId)
	{
		_time = time;
		_ownUserId = ownUserId;
	}

	/// <summary>Declares a command about to be sent. <paramref name="landed"/> says whether a state is its work.</summary>
	public void Expect(string entityId, Func<EntityState, bool> landed, TimeSpan? window = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(entityId);
		ArgumentNullException.ThrowIfNull(landed);

		lock (_gate)
			_expected[entityId] = (landed, _time.GetUtcNow() + (window ?? DefaultWindow));
	}

	/// <summary>Declares a command that leaves the entity in <paramref name="state"/>.</summary>
	public void ExpectState(string entityId, string state, TimeSpan? window = null)
	{
		ArgumentNullException.ThrowIfNull(state);

		Expect(entityId, now => string.Equals(now.State, state, StringComparison.OrdinalIgnoreCase), window);
	}

	/// <summary>Declares a command whose effect cannot be read in advance, such as a scene.</summary>
	public void ExpectAnything(string entityId, TimeSpan? window = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(entityId);

		DateTimeOffset until = _time.GetUtcNow() + (window ?? DefaultWindow);

		// Kept apart and never shortened: a command sent inside the window must not narrow it.
		lock (_gate)
			if (!_anything.TryGetValue(entityId, out DateTimeOffset standing) || standing < until)
				_anything[entityId] = until;
	}

	public ChangeOrigin Classify(StateChange change)
	{
		ArgumentNullException.ThrowIfNull(change);

		return change.EntityId() is { } entityId && IsExpected(entityId, change.New)
			? ChangeOrigin.Self
			: Classify(change.New?.Context);
	}

	/// <summary>Who a context points at, without any expectation: never <see cref="ChangeOrigin.Self"/>.</summary>
	public ChangeOrigin Classify(Context? context)
	{
		if (context is null)
			return ChangeOrigin.Unknown;

		string? own = _ownUserId;

		// Every app on the Supervisor's connection has this user, so the user alone never means this app.
		if (own is not null && string.Equals(context.UserId, own, StringComparison.Ordinal))
			return ChangeOrigin.Automation;

		// Before the user: a script started by a person carries both, and the script set the value.
		if (context.ParentId is not null)
			return ChangeOrigin.Automation;

		if (context.UserId is null)
			return ChangeOrigin.PhysicalDevice;

		return own is null ? ChangeOrigin.Unknown : ChangeOrigin.HaUser;
	}

	/// <summary>Whether an app should yield to a change of this origin.</summary>
	public bool IsManual(ChangeOrigin origin, bool automationsCount) => origin switch
	{
		ChangeOrigin.PhysicalDevice or ChangeOrigin.HaUser => true,
		ChangeOrigin.Automation => automationsCount,
		_ => false
	};

	public void Dispose()
	{
		if (_core is not null)
			_core.SomethingChanged -= AskWhoTheAppIs;
	}

	private bool IsExpected(string entityId, EntityState? state)
	{
		DateTimeOffset now = _time.GetUtcNow();
		Func<EntityState, bool> landed;

		lock (_gate)
		{
			if (_anything.TryGetValue(entityId, out DateTimeOffset until))
			{
				if (now <= until)
					return true;

				_anything.Remove(entityId);
			}

			if (!_expected.TryGetValue(entityId, out (Func<EntityState, bool> Landed, DateTimeOffset Until) expected))
				return false;

			if (now > expected.Until)
			{
				_expected.Remove(entityId);

				return false;
			}

			// Kept until it runs out: one command gives a burst of changes as the device settles.
			landed = expected.Landed;
		}

		return state is not null && landed(state);
	}

	// Once per connection; a question that failed is asked again at a change a minute or more later.
	private void AskWhoTheAppIs()
	{
		if (_core is not { IsLive: true } core || _time.GetUtcNow() < _askNotBefore)
			return;

		int connection = core.TimesOpened;

		if (Interlocked.Exchange(ref _askedOn, connection) != connection)
			_ = AskAsync(core);
	}

	private async Task AskAsync(CoreConnection core)
	{
		try
		{
			ReplyFromTheCore reply = await core.AskAsync("auth/current_user", CancellationToken.None).ConfigureAwait(false);

			if (reply is { Succeeded: true, Result: { ValueKind: JsonValueKind.Object } result }
				&& result.TryGetProperty("id", out JsonElement id)
				&& id.GetString() is { Length: > 0 } own)
			{
				_ownUserId = own;

				return;
			}

			_logger?.LogWarning("Home Assistant did not say which user the app is: {Code} {Said}", reply.Code, reply.Said);
		}
		catch (Exception failure)
		{
			_logger?.LogWarning(failure, "Could not ask Home Assistant which user the app is.");
		}

		// Every change in the house comes past here, so a refusal is not asked about at each one.
		_askNotBefore = _time.GetUtcNow() + AskAgainAfter;
		Interlocked.Exchange(ref _askedOn, 0);
	}
}
