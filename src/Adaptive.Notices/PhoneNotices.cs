using System.Text.Json;

using NetDaemon.HassModel;

namespace Adaptive.Notices;

/// <summary>One button under a notice on a phone.</summary>
/// <param name="Text">What it says, asked for in the house's language.</param>
/// <param name="Value">What the app gets back when it is pressed.</param>
public sealed record PhoneButton(Func<string> Text, string Value);

/// <summary>A pressed button: the kind and id its notice was shown under, and the button's value.</summary>
public sealed record PhoneAnswer(string Kind, string? About, string Value);

/// <summary>Notices through the Companion app, sent to a phone by its device id, in the house's language.</summary>
public sealed class PhoneNotices : IDisposable
{
	/// <summary>Android shows no more.</summary>
	public const int MostButtons = 3;

	internal const string AnswerEvent = "mobile_app_notification_action";

	private const string Clear = "clear_notification";
	private const char Between = '|';

	private readonly string _prefix;
	private readonly NoticeLanguage _language;
	private readonly Func<IReadOnlyDictionary<string, object?>, CancellationToken, Task<bool>> _run;
	private readonly ILogger<PhoneNotices> _logger;

	private IDisposable? _listening;

	/// <param name="prefix">What the id of every notice the app raises starts with.</param>
	/// <param name="language">The language the notices are written in.</param>
	/// <param name="run">Runs one device action and says whether Home Assistant took it.</param>
	/// <param name="logger">Where a receiver that fails is reported.</param>
	public PhoneNotices(
		string prefix,
		NoticeLanguage language,
		Func<IReadOnlyDictionary<string, object?>, CancellationToken, Task<bool>> run,
		ILogger<PhoneNotices> logger)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

		_prefix = prefix;
		_language = language ?? throw new ArgumentNullException(nameof(language));
		_run = run ?? throw new ArgumentNullException(nameof(run));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
	}

	/// <summary>Raised on a background thread when a button under one of the app's notices is pressed.</summary>
	public event Func<PhoneAnswer, Task>? Answered;

	/// <summary>Shows a notice, in place of the one of the same kind about the same thing on that phone.</summary>
	/// <param name="deviceId">The phone's device id in Home Assistant.</param>
	/// <param name="kind">What sort of notice it is, in snake case. Never changed once released.</param>
	/// <param name="about">The id of what it concerns, or <c>null</c> for the house.</param>
	/// <param name="title">The title, asked for in the house's language.</param>
	/// <param name="text">The text, asked for in the house's language.</param>
	/// <param name="buttons">At most <see cref="MostButtons"/>.</param>
	/// <param name="token">Ends the wait for the answer.</param>
	/// <returns>Whether Home Assistant took it, which is not whether the phone has shown it.</returns>
	public Task<bool> ShowAsync(
		string deviceId,
		string kind,
		string? about,
		Func<string> title,
		Func<string> text,
		IReadOnlyList<PhoneButton> buttons,
		CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(title);
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(buttons);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(buttons.Count, MostButtons, nameof(buttons));

		Dictionary<string, object?> data = Tagged(kind, about);

		(string shownTitle, string shownText) = _language.InTheHouses(() =>
		{
			if (buttons.Count > 0)
				data["actions"] = buttons
					.Select(button => new Dictionary<string, string>(StringComparer.Ordinal)
					{
						["action"] = ActionOf(kind, about, button.Value),
						["title"] = button.Text()
					})
					.ToArray();

			return (title(), text());
		});

		Dictionary<string, object?> step = Step(deviceId, shownText, data);
		step["title"] = shownTitle;

		return _run(step, token);
	}

	/// <summary>Removes a notice from a phone. One that is not there counts as removed.</summary>
	/// <returns>Whether Home Assistant took it.</returns>
	public Task<bool> RemoveAsync(string deviceId, string kind, string? about, CancellationToken token) =>
		_run(Step(deviceId, Clear, Tagged(kind, about)), token);

	/// <summary>Listens for pressed buttons over this connection, in place of the one before. Called for each connection.</summary>
	public void ListenTo(IHaContext house)
	{
		ArgumentNullException.ThrowIfNull(house);

		IDisposable listening = house.Events.Subscribe(happened =>
		{
			if (string.Equals(happened.EventType, AnswerEvent, StringComparison.Ordinal))
				Heard(happened.DataElement);
		});

		Interlocked.Exchange(ref _listening, listening)?.Dispose();
	}

	public void Dispose() => Interlocked.Exchange(ref _listening, null)?.Dispose();

	internal void Heard(JsonElement? data)
	{
		if (data is { ValueKind: JsonValueKind.Object } given
			&& given.TryGetProperty("action", out JsonElement action)
			&& action.ValueKind == JsonValueKind.String
			&& AnswerIn(action.GetString()!) is { } answer)
			foreach (Func<PhoneAnswer, Task> receiver in Answered?.GetInvocationList() ?? [])
				_ = HandOverAsync(receiver, answer);
	}

	private async Task HandOverAsync(Func<PhoneAnswer, Task> receiver, PhoneAnswer answer)
	{
		try
		{
			await receiver(answer).ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			_logger.LogWarning(failure, "The answer to the {Kind} notice on a phone was not taken care of.", answer.Kind);
		}
	}

	// Every app hears every answer, so the prefix goes first. Escaped, so a value may hold the mark between the parts.
	private string ActionOf(string kind, string? about, string value) =>
		string.Join(Between, _prefix, Uri.EscapeDataString(kind), Uri.EscapeDataString(about ?? ""), Uri.EscapeDataString(value));

	private PhoneAnswer? AnswerIn(string action) =>
		action.Split(Between) is [string prefix, { Length: > 0 } kind, string about, string value]
		&& string.Equals(prefix, _prefix, StringComparison.Ordinal)
			? new PhoneAnswer(
				Uri.UnescapeDataString(kind),
				about.Length > 0 ? Uri.UnescapeDataString(about) : null,
				Uri.UnescapeDataString(value))
			: null;

	private Dictionary<string, object?> Tagged(string kind, string? about) =>
		new(StringComparer.Ordinal) { ["tag"] = NoticeId.Of(_prefix, kind, about) };

	private static Dictionary<string, object?> Step(string deviceId, string message, Dictionary<string, object?> data)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);

		// A device action, because the notify action is named after the phone and a rename would lose it.
		return new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["domain"] = "mobile_app",
			["type"] = "notify",
			["device_id"] = deviceId,
			["message"] = message,
			["data"] = data
		};
	}
}
