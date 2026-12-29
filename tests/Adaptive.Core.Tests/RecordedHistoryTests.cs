using System.Globalization;
using System.Text.Json;

using Adaptive.Controls;
using Adaptive.HomeAssistant;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class RecordedHistoryTests
{
	private const string Entity = "sensor.example";

	private readonly FixedTime _time = new(new DateTimeOffset(2026, 3, 10, 12, 30, 0, TimeSpan.Zero));
	private readonly List<AskForHistory> _asked = [];
	private readonly List<object> _rows = [];
	private readonly List<object> _means = [];
	private bool _refuses;

	[Fact]
	public void A_later_read_asks_from_the_last_one_and_a_failed_one_keeps_what_was_read()
	{
		RecordedHistory history = History();
		DateTimeOffset first = _time.Now;
		_rows.Add(Row(first.AddHours(-2), "21.5"));
		_rows.Add(Row(first.AddHours(-1), "unavailable"));
		_rows.Add(Row(first.AddMinutes(-30), "22"));

		history.Values(Entity, first.AddHours(-24));
		_time.Now = first.AddMinutes(6);
		_refuses = true;
		history.Values(Entity, _time.Now.AddHours(-24));
		IReadOnlyList<HistorySample> held = history.Values(Entity, _time.Now.AddHours(-24));

		Assert.Equal(2, _asked.Count);
		Assert.Equal(first.AddMinutes(-1), DateTimeOffset.Parse(_asked[1].StartTime, CultureInfo.InvariantCulture));
		Assert.Equal([21.5, null, 22], held.Select(sample => sample.Value));
	}

	[Fact]
	public void Averages_end_where_the_recorded_values_begin()
	{
		RecordedHistory history = History();
		DateTimeOffset now = _time.Now;

		// The seam is the first whole hour inside the last 72.
		DateTimeOffset seam = new(2026, 3, 7, 13, 0, 0, TimeSpan.Zero);
		_means.Add(Mean(seam.AddHours(-1), 10));
		_means.Add(Mean(seam, 30));
		_rows.Add(Row(seam.AddMinutes(-20), "15"));
		_rows.Add(Row(seam.AddMinutes(10), "20"));

		history.Values(Entity, now.AddHours(-96));
		IReadOnlyList<HistorySample> samples = history.Values(Entity, now.AddHours(-96));

		Assert.Equal([10, 15, 20], samples.Select(sample => sample.Value!.Value));
		Assert.Equal([seam.AddHours(-1), seam, seam.AddMinutes(10)], samples.Select(sample => sample.At));
	}

	private RecordedHistory History() => new(
		question =>
		{
			_asked.Add(question);

			return Task.FromResult(_refuses ? new ReplyFromTheCore(false, "example", null) : Answer(_rows));
		},
		_ => Task.FromResult(Answer(_means)),
		() => true,
		_time,
		new RecordedHistoryOptions { Longest = TimeSpan.FromDays(14) },
		NullLogger<RecordedHistory>.Instance);

	private static ReplyFromTheCore Answer(List<object> rows) => new(true, null, null)
	{
		Result = JsonSerializer.SerializeToElement(new Dictionary<string, object> { [Entity] = rows })
	};

	private static object Row(DateTimeOffset at, string state) => new { s = state, lu = at.ToUnixTimeSeconds() };

	private static object Mean(DateTimeOffset start, double mean) => new { start = start.ToUnixTimeMilliseconds(), mean };
}
