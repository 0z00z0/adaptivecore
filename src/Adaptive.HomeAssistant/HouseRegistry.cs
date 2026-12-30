using System.Text.Json;

namespace Adaptive.HomeAssistant;

/// <summary>Keeps the picture of Home Assistant's registries current, and is the one place they are read.</summary>
/// <remarks>
///     Read on each new connection, and after a registry has changed: once the changes have paused for
///     <see cref="Quiet"/>, and never sooner than <see cref="BetweenReadings"/> after the last reading began.
/// </remarks>
public sealed class HouseRegistry
{
	/// <summary>How long the changes have to pause, so that a run of them costs one reading.</summary>
	public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);

	public static readonly TimeSpan BetweenReadings = TimeSpan.FromSeconds(30);

	// In the order RegistrySnapshot.Read takes them.
	private static readonly string[] Commands =
	[
		"config/entity_registry/list",
		"config/device_registry/list",
		"config/area_registry/list",
		"config/floor_registry/list",
		"config/label_registry/list"
	];

	private static readonly HashSet<string> Events = new(StringComparer.Ordinal)
	{
		"entity_registry_updated",
		"device_registry_updated",
		"area_registry_updated",
		"floor_registry_updated",
		"label_registry_updated"
	};

	private readonly Func<string, CancellationToken, Task<JsonElement?>> _ask;
	private readonly Action _changed;
	private readonly TimeProvider _time;
	private readonly ILogger<HouseRegistry> _logger;
	private readonly SemaphoreSlim _reading = new(1, 1);
	private readonly Lock _gate = new();

	private volatile RegistrySnapshot? _current;
	private DateTimeOffset _began = DateTimeOffset.MinValue;
	private DateTimeOffset? _firstNews;
	private DateTimeOffset _lastNews;
	private bool _warned;

	/// <param name="ask">Sends one command to Home Assistant; <c>null</c> where no answer came.</param>
	/// <param name="changed">Told after a picture that differs from the one before it.</param>
	/// <param name="time">The clock the waits are measured on.</param>
	/// <param name="logger">Where a registry that cannot be read is told of, once per outage.</param>
	public HouseRegistry(
		Func<string, CancellationToken, Task<JsonElement?>> ask,
		Action changed,
		TimeProvider time,
		ILogger<HouseRegistry> logger)
	{
		_ask = ask ?? throw new ArgumentNullException(nameof(ask));
		_changed = changed ?? throw new ArgumentNullException(nameof(changed));
		_time = time ?? throw new ArgumentNullException(nameof(time));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
	}

	/// <summary>The last picture read, or <c>null</c> before the first.</summary>
	public RegistrySnapshot? Current => _current;

	/// <summary>Reads the registries at once. Never throws but for <paramref name="token"/>.</summary>
	/// <returns>Whether it succeeded. Where it did not, the last picture stays and is read again by itself.</returns>
	public Task<bool> ReadNowAsync(CancellationToken token = default) => ReadAsync(onlyWhenDue: false, token);

	/// <summary>Reads the registries where a change has been waited out. Asked often, so it costs nothing otherwise.</summary>
	internal async Task ReadWhenDueAsync(CancellationToken token)
	{
		if (IsDue())
			await ReadAsync(onlyWhenDue: true, token).ConfigureAwait(false);
	}

	/// <summary>An event from Home Assistant. One that is not about a registry is ignored.</summary>
	internal void Heard(string? eventType)
	{
		if (eventType is not null && Events.Contains(eventType))
			ThereIsNews(_time.GetUtcNow());
	}

	private async Task<bool> ReadAsync(bool onlyWhenDue, CancellationToken token)
	{
		RegistrySnapshot? read = null;
		bool differs = false;

		await _reading.WaitAsync(token).ConfigureAwait(false);

		try
		{
			if (onlyWhenDue && !IsDue())
				return true;

			DateTimeOffset began = _time.GetUtcNow();

			// Before the question, so a change made while it is answered is read again.
			lock (_gate)
			{
				_began = began;
				_firstNews = null;
			}

			try
			{
				read = await AskAsync(token).ConfigureAwait(false);
			}
			finally
			{
				// Unread is news, so it is tried again after the same wait.
				if (read is null)
					ThereIsNews(began);
			}

			if (read is not null)
			{
				_warned = false;
				differs = !read.SameAs(_current);
				_current = read;
			}
		}
		finally
		{
			_reading.Release();
		}

		if (differs)
			_changed();

		return read is not null;
	}

	private async Task<RegistrySnapshot?> AskAsync(CancellationToken token)
	{
		JsonElement?[] lists = await Task.WhenAll(Commands.Select(command => _ask(command, token))).ConfigureAwait(false);

		if (lists.All(list => list is { ValueKind: JsonValueKind.Array }))
			return RegistrySnapshot.Read(lists[0]!.Value, lists[1]!.Value, lists[2]!.Value, lists[3]!.Value, lists[4]!.Value);

		if (!_warned)
			_logger.LogWarning(
				"Home Assistant did not answer {Commands}, so what was last read of rooms, devices and labels stands until it does.",
				string.Join(", ", Commands.Where((_, at) => lists[at] is not { ValueKind: JsonValueKind.Array })));

		_warned = true;

		return null;
	}

	private void ThereIsNews(DateTimeOffset at)
	{
		lock (_gate)
		{
			_lastNews = _firstNews is null || at > _lastNews ? at : _lastNews;
			_firstNews ??= at;
		}
	}

	private bool IsDue()
	{
		lock (_gate)
		{
			if (_firstNews is not { } first)
				return false;

			// Changes that never pause are read all the same.
			DateTimeOffset paused = Earlier(_lastNews + Quiet, first + BetweenReadings);
			DateTimeOffset allowed = _began + BetweenReadings;

			return _time.GetUtcNow() >= (paused > allowed ? paused : allowed);
		}

		static DateTimeOffset Earlier(DateTimeOffset one, DateTimeOffset two) => one < two ? one : two;
	}
}
