using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Adaptive.Notices;

/// <summary>One fault that stands now.</summary>
/// <param name="Id">What it is known by from one report to the next, such as a room's id. Never a name.</param>
/// <param name="Text">What it says in plain text, asked for in the house's language and in the app's first.</param>
public sealed record StandingFault(string Id, Func<string> Text);

/// <summary>Tells a person once about faults that stay, in one notice per kind.</summary>
/// <remarks>What has been told is remembered over a restart, so a notice a person has closed stays closed.</remarks>
public sealed class StandingFaults : IDisposable
{
	internal const string NameSuffix = "-told-faults.json";

	private static readonly StateStoreDeclaration<ToldFaults> Declaration = new(
		Name: "faults already told",
		NameSuffix: NameSuffix,
		Version: ToldFaults.CurrentVersion,
		WritePolicy: StateWritePolicy.Immediate,
		VersionOf: document => document.Version,
		SavedAtOf: document => document.SavedAt);

	private readonly HouseNotices _notices;
	private readonly NoticeLanguage _language;
	private readonly StateStore<ToldFaults> _store;
	private readonly TimeProvider _time;
	private readonly SemaphoreSlim _oneAtATime = new(1, 1);

	private readonly Dictionary<string, Dictionary<string, string>> _told;

	// The kinds known to have no notice up. Empty at start, since an earlier run may have left one.
	private readonly HashSet<string> _removed = new(StringComparer.Ordinal);

	public StandingFaults(
		HouseNotices notices, NoticeLanguage language, StateStoreRegistry registry, TimeProvider time, ILogger<StandingFaults> logger)
	{
		ArgumentNullException.ThrowIfNull(registry);

		_notices = notices ?? throw new ArgumentNullException(nameof(notices));
		_language = language ?? throw new ArgumentNullException(nameof(language));
		_time = time ?? throw new ArgumentNullException(nameof(time));

		_store = registry.Open(Declaration, JsonNoteFile.CreateSerializerOptions(), logger);
		_told = _store.Restore(_time.GetUtcNow())?.Kinds ?? [];
	}

	/// <summary>Takes every fault of one kind standing now, an empty list included, and tells what is new.</summary>
	/// <param name="kind">What sort of fault it is, in snake case. Never changed once released.</param>
	/// <param name="title">The notice's title.</param>
	/// <param name="heading">The line above the list, in plain text.</param>
	/// <param name="standing">All of them. Of two with one id the last counts.</param>
	/// <param name="token">Ends the wait for the answer.</param>
	/// <returns>Whether nothing is left to try again.</returns>
	public async Task<bool> ReportAsync(
		string kind, Func<string> title, Func<string> heading, IEnumerable<StandingFault> standing, CancellationToken token)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(kind);
		ArgumentNullException.ThrowIfNull(heading);
		ArgumentNullException.ThrowIfNull(standing);

		Dictionary<string, StandingFault> faults = new(StringComparer.Ordinal);

		foreach (StandingFault fault in standing)
			faults[fault.Id] = fault;

		// Compared in one language: the house's is read after a start, and would make every fault look changed.
		Dictionary<string, string> now = _language.InTheFirst(() => faults.ToDictionary(fault => fault.Key, fault => fault.Value.Text()));

		await _oneAtATime.WaitAsync(token).ConfigureAwait(false);

		try
		{
			Dictionary<string, string> told = _told.GetValueOrDefault(kind) ?? [];

			// Before anything is sent, so one that comes back is new even where a call in between failed.
			Remember(kind, told.Where(fault => now.ContainsKey(fault.Key)).ToDictionary());

			if (now.Count == 0)
				return _removed.Contains(kind)
					|| (await _notices.RemoveAsync(kind, null, token).ConfigureAwait(false) && _removed.Add(kind));

			if (now.All(fault => told.GetValueOrDefault(fault.Key) == fault.Value))
				return true;

			_removed.Remove(kind);

			if (!await _notices.ShowAsync(kind, null, title, () => Listed(heading(), faults.Values), token).ConfigureAwait(false))
				return false;

			Remember(kind, now);

			return true;
		}
		finally
		{
			_oneAtATime.Release();
		}
	}

	public void Dispose() => _oneAtATime.Dispose();

	private void Remember(string kind, Dictionary<string, string> told)
	{
		Dictionary<string, string> held = _told.GetValueOrDefault(kind) ?? [];

		if (held.Count == told.Count && told.All(fault => held.GetValueOrDefault(fault.Key) == fault.Value))
			return;

		if (told.Count == 0)
			_told.Remove(kind);
		else
			_told[kind] = told;

		// A copy, because a write that failed is tried again later from another thread.
		_store.Write(new ToldFaults { SavedAt = _time.GetUtcNow(), Kinds = new(_told) });
	}

	// The list starts its own paragraph, and holds no line break, or Home Assistant reads it as Markdown.
	private static string Listed(string heading, IEnumerable<StandingFault> faults) =>
		$"{WebUtility.HtmlEncode(heading)}\n\n<ul>"
		+ string.Concat(faults.Select(fault => $"<li>{WebUtility.HtmlEncode(fault.Text()).ReplaceLineEndings("<br>")}</li>"))
		+ "</ul>";

	/// <summary>The file: per kind, each fault's id and the text it was told with.</summary>
	internal sealed class ToldFaults
	{
		public const int CurrentVersion = 1;

		[JsonPropertyName(JsonNoteFile.CommentProperty)]
		[JsonPropertyOrder(JsonNoteFile.CommentOrder)]
		public string Comment { get; set; } =
			"Machine-written: the faults a notice has been shown for, so each is told once. Deleting this file is safe; "
			+ "every fault that stands is then told once more.";

		[JsonPropertyName(JsonNoteFile.VersionProperty)]
		[JsonPropertyOrder(JsonNoteFile.VersionOrder)]
		public int Version { get; set; } = CurrentVersion;

		[JsonPropertyName(JsonNoteFile.SavedAtProperty)]
		public DateTimeOffset SavedAt { get; set; }

		[JsonPropertyName("kinds")]
		public Dictionary<string, Dictionary<string, string>> Kinds { get; set; } = [];
	}
}
