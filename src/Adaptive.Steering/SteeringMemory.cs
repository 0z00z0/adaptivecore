using System.Text.Json;
using System.Text.Json.Serialization;

namespace Adaptive.Steering;

/// <summary>What is remembered over a restart, in one file per app.</summary>
internal sealed class SteeringMemory<T>
{
	internal const string NameSuffix = "-steering.json";

	private static readonly StateStoreDeclaration<SteeringNotes<T>> Declaration = new(
		Name: "steering",
		NameSuffix: NameSuffix,
		Version: SteeringNotes<T>.CurrentVersion,
		WritePolicy: StateWritePolicy.Immediate,
		VersionOf: notes => notes.Version,
		SavedAtOf: notes => notes.SavedAt,
		Validate: notes => notes.IsWhole ? null : "something is missing in it");

	private readonly JsonSerializerOptions _options = JsonNoteFile.CreateSerializerOptions();
	private readonly StateStore<SteeringNotes<T>> _store;
	private readonly TimeProvider _time;
	private readonly Lock _gate = new();

	private string _saved;

	public SteeringMemory(StateStoreRegistry registry, TimeProvider time, ILogger logger)
	{
		_time = time;
		_options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
		_options.Converters.Add(new JsonStringEnumConverter());

		_store = registry.Open(Declaration, _options, logger);
		Remembered = _store.Restore(time.GetUtcNow())?.Items ?? [];
		_saved = JsonSerializer.Serialize(Remembered, _options);
	}

	/// <summary>What the file held at the start, by item.</summary>
	public Dictionary<string, ItemNotes<T>> Remembered { get; }

	/// <summary>Writes the file where something in it has changed.</summary>
	/// <param name="now">Gives a copy. Asked inside the lock, so an older picture never replaces a newer one.</param>
	public void Save(Func<Dictionary<string, ItemNotes<T>>> now)
	{
		lock (_gate)
		{
			Dictionary<string, ItemNotes<T>> items = now();
			string text = JsonSerializer.Serialize(items, _options);

			if (text == _saved)
				return;

			_saved = text;

			// A write that fails stays waiting in the store, which tries again.
			_store.Write(new SteeringNotes<T> { SavedAt = _time.GetUtcNow(), Items = items });
		}
	}
}

/// <summary>One item as remembered.</summary>
/// <param name="LastEnd">When and why its last hold ended.</param>
/// <param name="Devices">By entity id.</param>
internal sealed record ItemNotes<T>(
	Hold<T>? Hold,
	HoldEnd? LastEnd,
	DateTimeOffset? BegunFor,
	DateTimeOffset? SwitchOnAt,
	Dictionary<string, DeviceNotes<T>> Devices);

/// <summary>One device as remembered.</summary>
internal sealed record DeviceNotes<T>(Commanded<T>? Commanded, NotFollowing? NotFollowing);

/// <summary>A device that does not do as asked, as it was first told about.</summary>
// Kept as it was, also over a restart: another text would be told as another fault.
internal sealed record NotFollowing(DateTimeOffset Since, string? Said);

/// <summary>The file.</summary>
internal sealed class SteeringNotes<T>
{
	public const int CurrentVersion = 1;

	[JsonPropertyName(JsonNoteFile.CommentProperty)]
	[JsonPropertyOrder(JsonNoteFile.CommentOrder)]
	public string Comment { get; set; } =
		"Machine-written: what each device was last asked for, and what is held manually. Without this file every "
		+ "device is taken over as it stands, and what is held is let go.";

	[JsonPropertyName(JsonNoteFile.VersionProperty)]
	[JsonPropertyOrder(JsonNoteFile.VersionOrder)]
	public int Version { get; set; } = CurrentVersion;

	[JsonPropertyName(JsonNoteFile.SavedAtProperty)]
	public DateTimeOffset SavedAt { get; set; }

	public Dictionary<string, ItemNotes<T>> Items { get; set; } = [];

	[JsonIgnore]
	public bool IsWhole => Items is not null && Items.Values.All(item =>
		item?.Devices is not null && item.Devices.Values.All(device => device is not null) && item.Hold is not { Values: null });
}
