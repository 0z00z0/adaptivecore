using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

using NetDaemon.Client.HomeAssistant.Model;
using NetDaemon.Client.Internal.HomeAssistant.Commands;

namespace Adaptive.HomeAssistant;

/// <summary>What the app says about the history it reads.</summary>
public sealed record RecordedHistoryOptions
{
	/// <summary>How far back anything can be asked for.</summary>
	public TimeSpan Longest { get; init; } = TimeSpan.FromHours(72);

	/// <summary>The attributes to keep for one entity.</summary>
	public Func<string, IReadOnlyList<string>> Attributes { get; init; } = static _ => [];
}

public static class AdaptiveHistoryExtensions
{
	/// <summary>Registers <see cref="RecordedHistory"/>.</summary>
	public static IServiceCollection AddAdaptiveHistory(this IServiceCollection services, RecordedHistoryOptions options)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(options);

		services.AddSingleton(options);
		services.AddSingleton(RecordedHistory.For);

		return services;
	}
}

/// <summary>What Home Assistant's recorder holds about the entities the pages draw.</summary>
/// <remarks>A question is answered at once with what is held, and read again behind the answer: a page never waits.</remarks>
public sealed class RecordedHistory
{
	private static readonly TimeSpan Detailed = TimeSpan.FromHours(72);
	private static readonly TimeSpan ReadAgainAfter = TimeSpan.FromMinutes(5);
	private static readonly TimeSpan AveragesAgainAfter = TimeSpan.FromHours(1);
	private static readonly TimeSpan DroppedAfter = TimeSpan.FromHours(1);
	private static readonly TimeSpan Overlap = TimeSpan.FromMinutes(1);
	private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

	private readonly Func<AskForHistory, Task<ReplyFromTheCore>> _history;
	private readonly Func<AskForStatistics, Task<ReplyFromTheCore>> _statistics;
	private readonly Func<bool> _isLive;
	private readonly TimeProvider _time;
	private readonly RecordedHistoryOptions _options;
	private readonly ILogger<RecordedHistory> _logger;
	private readonly Lock _gate = new();
	private readonly Dictionary<string, Held> _held = new(StringComparer.Ordinal);
	private bool _failureTold;

	public RecordedHistory(CoreConnection core, TimeProvider time, RecordedHistoryOptions options, ILogger<RecordedHistory> logger)
		: this(
			question => core.SendAsync(question, CancellationToken.None),
			question => core.SendAsync(question, CancellationToken.None),
			() => core.IsLive,
			time,
			options,
			logger)
	{
		ArgumentNullException.ThrowIfNull(core);
	}

	internal RecordedHistory(
		Func<AskForHistory, Task<ReplyFromTheCore>> history,
		Func<AskForStatistics, Task<ReplyFromTheCore>> statistics,
		Func<bool> isLive,
		TimeProvider time,
		RecordedHistoryOptions options,
		ILogger<RecordedHistory> logger)
	{
		_history = history ?? throw new ArgumentNullException(nameof(history));
		_statistics = statistics ?? throw new ArgumentNullException(nameof(statistics));
		_isLive = isLive ?? throw new ArgumentNullException(nameof(isLive));
		_time = time ?? throw new ArgumentNullException(nameof(time));
		_options = options ?? throw new ArgumentNullException(nameof(options));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
	}

	// A host of pages has no connection, and then nothing is ever asked.
	internal static RecordedHistory For(IServiceProvider services)
	{
		CoreConnection? core = services.GetService<CoreConnection>();
		Task<ReplyFromTheCore> none = Task.FromResult(new ReplyFromTheCore(false, ReplyFromTheCore.NoConnection, null));

		return new RecordedHistory(
			question => core?.SendAsync(question, CancellationToken.None) ?? none,
			question => core?.SendAsync(question, CancellationToken.None) ?? none,
			() => core is { IsLive: true },
			services.GetRequiredService<TimeProvider>(),
			services.GetRequiredService<RecordedHistoryOptions>(),
			services.GetRequiredService<ILogger<RecordedHistory>>());
	}

	/// <summary>Raised on a background thread when a read has landed.</summary>
	public event Action? Changed;

	/// <summary>An entity's state, or one of its attributes, as numbers from <paramref name="from"/> on.</summary>
	/// <remarks>The first sample can be older than <paramref name="from"/>: it is the value held at that moment.</remarks>
	public IReadOnlyList<HistorySample> Values(string entityId, DateTimeOffset from, string? attribute = null) =>
		Ask(entityId, from, averaged: attribute is null, (held, since) => Compose(held, since, attribute));

	/// <summary>An entity's states from <paramref name="from"/> on.</summary>
	public IReadOnlyList<HistoryState> States(string entityId, DateTimeOffset from) =>
		Ask(entityId, from, averaged: false, (held, since) =>
			(IReadOnlyList<HistoryState>)[.. Since(held.Rows, since).Select(row => new HistoryState(row.At, row.State))]);

	private T Ask<T>(string entityId, DateTimeOffset from, bool averaged, Func<Held, DateTimeOffset, T> answer)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(entityId);

		DateTimeOffset now = _time.GetUtcNow();
		DateTimeOffset since = from < now - _options.Longest ? now - _options.Longest : from;
		Held? held;
		T answered;
		bool read;

		lock (_gate)
		{
			foreach (string unasked in _held.Where(one => now - one.Value.AskedAt > DroppedAfter && !one.Value.Reading).Select(one => one.Key).ToList())
				_held.Remove(unasked);

			if (!_held.TryGetValue(entityId, out held))
				_held[entityId] = held = new Held();

			held.AskedAt = now;

			if (averaged)
				held.Averaged = Longer(held.Averaged, now - since);
			else
				held.Whole = Longer(held.Whole, now - since);

			answered = answer(held, since);
			read = IsDue(held, now);
			held.Reading |= read;
		}

		if (read)
			_ = ReadAsync(entityId, held, now);

		return answered;
	}

	private static TimeSpan Longer(TimeSpan one, TimeSpan other) => one > other ? one : other;

	private static bool WantsAverages(Held held) => held.Averaged > Detailed + Overlap;

	// How far back the rows themselves have to reach: hourly averages stand in beyond 72 hours, where there are any.
	private static TimeSpan Reach(Held held) =>
		Longer(held.Whole, WantsAverages(held) && !held.NoStatistics ? Detailed : held.Averaged);

	private static bool NeedsEveryRow(Held held, DateTimeOffset now) =>
		held.RowsFrom is not { } from || now - Reach(held) < from - Overlap;

	private static bool NeedsAverages(Held held, DateTimeOffset now) =>
		WantsAverages(held)
		&& (held.MeansReadAt is not { } read
			|| now - read >= AveragesAgainAfter
			|| (!held.NoStatistics && now - held.Averaged < held.MeansFrom));

	private bool IsDue(Held held, DateTimeOffset now) =>
		!held.Reading
		&& _isLive()
		&& (held.FailedAt is not { } failed || now - failed >= ReadAgainAfter)
		&& (NeedsEveryRow(held, now) || NeedsAverages(held, now) || now - held.ReadAt >= ReadAgainAfter);

	private async Task ReadAsync(string entityId, Held held, DateTimeOffset now)
	{
		bool landed = false;

		try
		{
			// Averages first: where there are none, the rows have to reach the whole way.
			landed = await ReadAveragesAsync(entityId, held, now).ConfigureAwait(false);
			landed |= await ReadRowsAsync(entityId, held, now).ConfigureAwait(false);

			lock (_gate)
			{
				held.FailedAt = null;
				Trim(held, now);
			}

			_failureTold = false;
		}
		catch (Exception failure)
		{
			lock (_gate)
				held.FailedAt = now;

			// The first failure at Warning, the rest at Debug until a read succeeds.
			_logger.Log(
				_failureTold ? LogLevel.Debug : LogLevel.Warning,
				failure, "Reading the history of {Entity} failed: {Said}", entityId, failure.Message);

			_failureTold = true;
		}
		finally
		{
			lock (_gate)
				held.Reading = false;
		}

		if (!landed)
			return;

		try
		{
			Changed?.Invoke();
		}
		catch (Exception failure)
		{
			_logger.LogWarning(failure, "A page did not take the news that history was read.");
		}
	}

	private async Task<bool> ReadAveragesAsync(string entityId, Held held, DateTimeOffset now)
	{
		DateTimeOffset from;

		lock (_gate)
		{
			if (!NeedsAverages(held, now))
				return false;

			from = FloorHour(now - held.Averaged);
		}

		// Past the point where the rows take over, so trimmed rows never leave a hole before the next hourly read.
		DateTimeOffset to = now - Detailed + (2 * Hour);

		JsonElement result = Accepted(await _statistics(new AskForStatistics
		{
			StartTime = Iso(from),
			EndTime = Iso(to),
			StatisticIds = [entityId]
		}).ConfigureAwait(false));

		List<Mean> means = ReadMeans(result, entityId);

		lock (_gate)
		{
			held.Means = means;
			held.MeansFrom = from;
			held.MeansTo = FloorHour(to);
			held.MeansReadAt = now;
			held.NoStatistics = means.Count == 0;
		}

		return true;
	}

	private async Task<bool> ReadRowsAsync(string entityId, Held held, DateTimeOffset now)
	{
		bool every;
		DateTimeOffset from;

		lock (_gate)
		{
			every = NeedsEveryRow(held, now);

			if (!every && now - held.ReadAt < ReadAgainAfter)
				return false;

			from = every ? now - Reach(held) : held.ReadAt - Overlap;
		}

		IReadOnlyList<string> attributes = _options.Attributes(entityId);

		JsonElement result = Accepted(await _history(new AskForHistory
		{
			StartTime = Iso(from),
			EndTime = Iso(now),
			EntityIds = [entityId],
			IncludeStartTimeState = every,
			NoAttributes = attributes.Count == 0
		}).ConfigureAwait(false));

		List<Row> rows = ReadRows(result, entityId, attributes);

		lock (_gate)
		{
			if (every)
			{
				held.Rows = rows;
				held.RowsFrom = from;
			}
			else
			{
				foreach (Row row in rows)
					if (held.Rows.Count == 0 || row.At > held.Rows[^1].At)
						held.Rows.Add(row);
			}

			held.ReadAt = now;
		}

		return true;
	}

	// The last row before the cut stays: it is the value the window opens with.
	private static void Trim(Held held, DateTimeOffset now)
	{
		if (held.RowsFrom is not { } from)
			return;

		DateTimeOffset cut = now - Reach(held);

		if (WantsAverages(held) && !held.NoStatistics && held.MeansTo < cut)
			cut = held.MeansTo;

		int before = held.Rows.FindLastIndex(row => row.At <= cut);

		if (before > 0)
			held.Rows.RemoveRange(0, before);

		if (from < cut)
			held.RowsFrom = cut;
	}

	private static IReadOnlyList<HistorySample> Compose(Held held, DateTimeOffset from, string? attribute)
	{
		double? Value(Row row) => attribute is null ? Number(row.State) : row.Attributes?.GetValueOrDefault(attribute);

		if (attribute is not null || held.Means.Count == 0 || from >= held.RowsFrom - Overlap)
			return [.. Since(held.Rows, from).Select(row => new HistorySample(row.At, Value(row)))];

		// Whole hours of averages up to the seam, rows from it on, so no moment is drawn twice.
		DateTimeOffset seam = held.RowsFrom is { } reach ? CeilingHour(reach) : DateTimeOffset.MaxValue;
		List<HistorySample> samples = [];
		DateTimeOffset? covered = null;

		foreach (Mean mean in held.Means.Where(mean => mean.Start < seam && mean.Start + Hour > from))
		{
			if (covered < mean.Start)
				samples.Add(new HistorySample(covered.Value, null));

			samples.Add(new HistorySample(mean.Start, mean.Value));
			covered = mean.Start + Hour;
		}

		if (held.RowsFrom is null)
			return samples;

		if (covered < seam)
			samples.Add(new HistorySample(covered.Value, null));

		if (held.Rows.LastOrDefault(row => row.At <= seam) is { } holding)
			samples.Add(new HistorySample(seam, Value(holding)));

		samples.AddRange(held.Rows.Where(row => row.At > seam).Select(row => new HistorySample(row.At, Value(row))));

		return samples;
	}

	private static IEnumerable<Row> Since(List<Row> rows, DateTimeOffset from) =>
		rows.Skip(Math.Max(0, rows.FindLastIndex(row => row.At <= from)));

	private static JsonElement Accepted(ReplyFromTheCore reply) =>
		reply is { Succeeded: true, Result: { } result }
			? result
			: throw new InvalidOperationException($"{reply.Code}: {reply.Said}");

	// The recorder's compressed rows: s the state, a the attributes, lu and lc in seconds since 1970.
	private static List<Row> ReadRows(JsonElement result, string entityId, IReadOnlyList<string> attributes)
	{
		List<Row> read = [];

		foreach (JsonElement row in Of(result, entityId))
		{
			if ((Number(row, "lu") ?? Number(row, "lc")) is not { } seconds)
				continue;

			string? state = row.TryGetProperty("s", out JsonElement s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;

			if (state is "unavailable" or "unknown")
				state = null;

			Dictionary<string, double?>? values = null;

			if (state is not null && attributes.Count > 0 && row.TryGetProperty("a", out JsonElement a))
				values = attributes.ToDictionary(name => name, name => Number(a, name), StringComparer.Ordinal);

			read.Add(new Row(DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000)), state, values));
		}

		return read;
	}

	// Statistics give each hour's start in milliseconds, where history gives seconds.
	private static List<Mean> ReadMeans(JsonElement result, string entityId) =>
		[.. Of(result, entityId)
			.Where(row => Number(row, "start") is not null)
			.Select(row => new Mean(DateTimeOffset.FromUnixTimeMilliseconds((long)Number(row, "start")!.Value), Number(row, "mean")))
			.OrderBy(mean => mean.Start)];

	private static IEnumerable<JsonElement> Of(JsonElement result, string entityId) =>
		result.ValueKind == JsonValueKind.Object
		&& result.TryGetProperty(entityId, out JsonElement rows)
		&& rows.ValueKind == JsonValueKind.Array
			? rows.EnumerateArray()
			: Enumerable.Empty<JsonElement>();

	private static double? Number(JsonElement holder, string name)
	{
		if (holder.ValueKind != JsonValueKind.Object || !holder.TryGetProperty(name, out JsonElement value))
			return null;

		return value.ValueKind switch
		{
			JsonValueKind.Number => value.GetDouble(),
			JsonValueKind.String => Number(value.GetString()),
			_ => null
		};
	}

	private static double? Number(string? text) =>
		double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)
			? number
			: null;

	private static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);

	private static DateTimeOffset FloorHour(DateTimeOffset at) => new(at.UtcTicks - (at.UtcTicks % TimeSpan.TicksPerHour), TimeSpan.Zero);

	private static DateTimeOffset CeilingHour(DateTimeOffset at) => FloorHour(at) == at ? at : FloorHour(at) + Hour;

	private sealed record Row(DateTimeOffset At, string? State, IReadOnlyDictionary<string, double?>? Attributes);

	private sealed record Mean(DateTimeOffset Start, double? Value);

	private sealed class Held
	{
		public List<Row> Rows { get; set; } = [];

		public DateTimeOffset? RowsFrom { get; set; }

		public DateTimeOffset ReadAt { get; set; }

		public DateTimeOffset? FailedAt { get; set; }

		public List<Mean> Means { get; set; } = [];

		public DateTimeOffset MeansFrom { get; set; }

		public DateTimeOffset MeansTo { get; set; }

		public DateTimeOffset? MeansReadAt { get; set; }

		public bool NoStatistics { get; set; }

		// The longest window that has to come from rows, and the longest a state's numbers were asked over.
		public TimeSpan Whole { get; set; }

		public TimeSpan Averaged { get; set; }

		public DateTimeOffset AskedAt { get; set; }

		public bool Reading { get; set; }
	}
}

/// <summary>Every row with its attributes where any are wanted: <c>minimal_response</c> would drop them.</summary>
internal sealed record AskForHistory : CommandMessage
{
	public AskForHistory() => Type = "history/history_during_period";

	[JsonPropertyName("start_time")]
	public string StartTime { get; init; } = string.Empty;

	[JsonPropertyName("end_time")]
	public string EndTime { get; init; } = string.Empty;

	[JsonPropertyName("entity_ids")]
	public IReadOnlyList<string> EntityIds { get; init; } = [];

	[JsonPropertyName("include_start_time_state")]
	public bool IncludeStartTimeState { get; init; }

	[JsonPropertyName("significant_changes_only")]
	public bool SignificantChangesOnly { get; init; }

	[JsonPropertyName("minimal_response")]
	public bool MinimalResponse { get; init; }

	[JsonPropertyName("no_attributes")]
	public bool NoAttributes { get; init; }
}

internal sealed record AskForStatistics : CommandMessage
{
	public AskForStatistics() => Type = "recorder/statistics_during_period";

	[JsonPropertyName("start_time")]
	public string StartTime { get; init; } = string.Empty;

	[JsonPropertyName("end_time")]
	public string EndTime { get; init; } = string.Empty;

	[JsonPropertyName("statistic_ids")]
	public IReadOnlyList<string> StatisticIds { get; init; } = [];

	[JsonPropertyName("period")]
	public string Period { get; init; } = "hour";

	[JsonPropertyName("types")]
	public IReadOnlyList<string> Types { get; init; } = ["mean"];
}
