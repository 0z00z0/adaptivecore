namespace Adaptive.Notices;

/// <summary>Notices inside Home Assistant, in the house's language.</summary>
public sealed class HouseNotices
{
	internal const string Create = "create";
	internal const string Dismiss = "dismiss";

	private readonly string _prefix;
	private readonly NoticeLanguage _language;
	private readonly Func<string, IReadOnlyDictionary<string, object?>, CancellationToken, Task<bool>> _call;

	/// <param name="prefix">What the id of every notice the app raises starts with.</param>
	/// <param name="language">The language the notices are written in.</param>
	/// <param name="call">Calls one <c>persistent_notification</c> action and says whether Home Assistant took it.</param>
	public HouseNotices(
		string prefix,
		NoticeLanguage language,
		Func<string, IReadOnlyDictionary<string, object?>, CancellationToken, Task<bool>> call)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(prefix);

		_prefix = prefix;
		_language = language ?? throw new ArgumentNullException(nameof(language));
		_call = call ?? throw new ArgumentNullException(nameof(call));
	}

	/// <summary>Shows a notice, in place of the one of the same kind about the same thing.</summary>
	/// <param name="kind">What sort of notice it is, in snake case. Never changed once released.</param>
	/// <param name="about">The id of what it concerns, or <c>null</c> for the house.</param>
	/// <param name="title">The title, asked for in the house's language.</param>
	/// <param name="text">The text, asked for in the house's language. Home Assistant reads it as Markdown.</param>
	/// <param name="token">Ends the wait for the answer.</param>
	/// <returns>Whether Home Assistant took it.</returns>
	public Task<bool> ShowAsync(string kind, string? about, Func<string> title, Func<string> text, CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(title);
		ArgumentNullException.ThrowIfNull(text);

		string id = NoticeId.Of(_prefix, kind, about);
		(string shownTitle, string shownText) = _language.InTheHouses(() => (title(), text()));

		// Only create takes an id; notify.persistent_notification does not, and would stack a new one each time.
		return _call(
			Create,
			new Dictionary<string, object?>(StringComparer.Ordinal)
			{
				["title"] = shownTitle,
				["message"] = shownText,
				["notification_id"] = id
			},
			token);
	}

	/// <summary>Removes a notice. One that is not there counts as removed.</summary>
	/// <returns>Whether Home Assistant took it.</returns>
	public Task<bool> RemoveAsync(string kind, string? about, CancellationToken token) =>
		_call(
			Dismiss,
			new Dictionary<string, object?>(StringComparer.Ordinal) { ["notification_id"] = NoticeId.Of(_prefix, kind, about) },
			token);
}
