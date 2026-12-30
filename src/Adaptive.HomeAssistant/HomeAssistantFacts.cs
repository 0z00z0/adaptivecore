using System.Text.Json;

namespace Adaptive.HomeAssistant;

/// <summary>What Home Assistant says about itself: its language, and when it last started.</summary>
public sealed class HomeAssistantFacts
{
	private const string ConfigCommand = "get_config";
	private const string StatesCommand = "get_states";
	private const string ConfigUpdated = "core_config_updated";

	private static readonly TimeSpan AfterAFailure = TimeSpan.FromSeconds(30);

	private readonly Func<string, CancellationToken, Task<JsonElement?>> _ask;
	private readonly TimeProvider _time;
	private readonly Lock _gate = new();

	private volatile string? _language;
	private DateTimeOffset? _lastStarted;
	private volatile bool _languageIsUnread;
	private bool _startIsUnread;
	private DateTimeOffset _notBefore;

	/// <param name="ask">Sends one command to Home Assistant; <c>null</c> where no answer came.</param>
	/// <param name="time">The clock a failed question waits on.</param>
	public HomeAssistantFacts(Func<string, CancellationToken, Task<JsonElement?>> ask, TimeProvider time)
	{
		_ask = ask ?? throw new ArgumentNullException(nameof(ask));
		_time = time ?? throw new ArgumentNullException(nameof(time));
	}

	/// <summary>The house's language as Home Assistant writes it, such as <c>nb</c> or <c>en-GB</c>; <c>null</c> until read.</summary>
	public string? Language => _language;

	/// <summary>When Home Assistant last started, to within seconds; <c>null</c> until read on this connection.</summary>
	/// <remarks>
	///     The earliest update of any entity. Without a restart it can move forward between two connections, when the
	///     entity it was read from has been updated since.
	/// </remarks>
	public DateTimeOffset? LastStarted
	{
		get
		{
			lock (_gate)
				return _lastStarted;
		}
	}

	internal void Heard(string? eventType)
	{
		if (string.Equals(eventType, ConfigUpdated, StringComparison.Ordinal))
			_languageIsUnread = true;
	}

	/// <summary>Reads both over a new connection. What fails is tried again by <see cref="ReadWhenDueAsync"/>.</summary>
	internal Task ReadAfreshAsync(CancellationToken token)
	{
		_languageIsUnread = true;
		_startIsUnread = true;
		_notBefore = DateTimeOffset.MinValue;

		lock (_gate)
			_lastStarted = null;

		return ReadWhenDueAsync(token);
	}

	internal async Task ReadWhenDueAsync(CancellationToken token)
	{
		if ((!_languageIsUnread && !_startIsUnread) || _time.GetUtcNow() < _notBefore)
			return;

		if (_languageIsUnread)
		{
			// Before the question, so a change made while it is answered is read again.
			_languageIsUnread = false;

			if (LanguageIn(await _ask(ConfigCommand, token).ConfigureAwait(false)) is { } language)
				_language = language;
			else
				_languageIsUnread = true;
		}

		// Not from the entity model: it keeps entities that vanished while the connection was down, older than the start.
		if (_startIsUnread && EarliestIn(await _ask(StatesCommand, token).ConfigureAwait(false)) is { } started)
		{
			_startIsUnread = false;

			lock (_gate)
				_lastStarted = started;
		}

		if (_languageIsUnread || _startIsUnread)
			_notBefore = _time.GetUtcNow() + AfterAFailure;
	}

	private static string? LanguageIn(JsonElement? config) =>
		config is { ValueKind: JsonValueKind.Object } found
		&& found.TryGetProperty("language", out JsonElement language)
		&& language.ValueKind == JsonValueKind.String
		&& language.GetString() is { Length: > 0 } text
			? text
			: null;

	private static DateTimeOffset? EarliestIn(JsonElement? states)
	{
		if (states is not { ValueKind: JsonValueKind.Array } list)
			return null;

		DateTimeOffset? earliest = null;

		foreach (JsonElement state in list.EnumerateArray())
			if (state.ValueKind == JsonValueKind.Object
				&& state.TryGetProperty("last_updated", out JsonElement updated)
				&& updated.ValueKind == JsonValueKind.String
				&& updated.TryGetDateTimeOffset(out DateTimeOffset at)
				&& (earliest is null || at < earliest))
				earliest = at;

		return earliest;
	}
}
