using System.Text.Json;
using System.Text.Json.Serialization;

namespace Adaptive.Activity;

/// <summary>Keeps the activity record's rows across a restart.</summary>
public interface IActivityJournal<TReport>
{
	/// <summary>The rows the previous run left behind, oldest first, or empty where there are none to be had.</summary>
	IReadOnlyList<ActivityEntry<TReport>> Load();

	/// <summary>Records the rows to keep, oldest first, reporting failure and never throwing.</summary>
	bool TrySave(IReadOnlyList<ActivityEntry<TReport>> rows);
}

/// <summary><see cref="IActivityJournal{TReport}"/> over one declared note in the state folder.</summary>
/// <remarks>Written coalesced: a burst of rows between two flushes costs one write.</remarks>
public sealed class ActivityJournal<TReport> : IActivityJournal<TReport>
{
	private readonly StateStore<ActivityJournalDocument<TReport>> _store;
	private readonly TimeProvider _clock;
	private readonly int _capacity;

	/// <param name="registry">The registry the app's other notes are opened from, so it is flushed and reported.</param>
	/// <param name="capacity">The most rows kept on disk: the record's own <see cref="ActivityRecord{TReport}.Capacity"/>.</param>
	public ActivityJournal(StateStoreRegistry registry, TimeProvider clock, ILogger logger, int capacity)
	{
		ArgumentNullException.ThrowIfNull(registry);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

		_clock = clock ?? throw new ArgumentNullException(nameof(clock));
		_capacity = capacity;

		JsonSerializerOptions options = JsonNoteFile.CreateSerializerOptions();

		// A kind reads as its name, so one added in the middle cannot renumber the rest.
		options.Converters.Add(new JsonStringEnumConverter());

		_store = registry.Open(
			new StateStoreDeclaration<ActivityJournalDocument<TReport>>(
				Name: "the activity journal",
				NameSuffix: "-activity-journal.json",
				Version: ActivityJournalDocument<TReport>.CurrentVersion,
				WritePolicy: StateWritePolicy.Coalesced,
				VersionOf: document => document.Version,
				SavedAtOf: document => document.SavedAt),
			options,
			logger);
	}

	/// <summary>Where the file sits.</summary>
	public string FilePath => _store.FilePath;

	/// <inheritdoc/>
	public IReadOnlyList<ActivityEntry<TReport>> Load() => _store.Restore(_clock.GetUtcNow())?.Rows ?? [];

	/// <inheritdoc/>
	public bool TrySave(IReadOnlyList<ActivityEntry<TReport>> rows)
	{
		ArgumentNullException.ThrowIfNull(rows);

		IReadOnlyList<ActivityEntry<TReport>> kept = rows.Count > _capacity
			? [.. rows.OrderBy(row => row.Sequence).TakeLast(_capacity)]
			: rows;

		return _store.Write(new ActivityJournalDocument<TReport> { SavedAt = _clock.GetUtcNow(), Rows = kept });
	}
}

/// <summary>The file's contents: the rows kept, and enough context for whoever opens it.</summary>
internal sealed class ActivityJournalDocument<TReport>
{
	private const string Explanation =
		"Machine-written note: the newest activity-record rows, kept so a restart does not lose what the app did. "
		+ "Not configuration - nothing here is edited by hand, and deleting this file is safe: the only cost is an "
		+ "empty record until new rows arrive.";

	// Bumped only when an older file could be misread.
	public const int CurrentVersion = 1;

	[JsonPropertyName(JsonNoteFile.CommentProperty)]
	[JsonPropertyOrder(JsonNoteFile.CommentOrder)]
	public string Comment { get; set; } = Explanation;

	[JsonPropertyName(JsonNoteFile.VersionProperty)]
	[JsonPropertyOrder(JsonNoteFile.VersionOrder)]
	public int Version { get; set; } = CurrentVersion;

	// Context for a person reading the file; nothing reasons from it.
	[JsonPropertyName(JsonNoteFile.SavedAtProperty)]
	public DateTimeOffset SavedAt { get; set; }

	[JsonPropertyName("rows")]
	public IReadOnlyList<ActivityEntry<TReport>>? Rows { get; set; }
}
