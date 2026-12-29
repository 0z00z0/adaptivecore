using Adaptive.Activity;
using Adaptive.HomeAssistant;
using Adaptive.Overview;

namespace PageHost;

/// <summary>Readings from a formula, with one gap and one short peak.</summary>
public static class MadeUpData
{
	public static IReadOnlyList<HistorySample> Readings(DateTimeOffset now, double hours, double middle, double swing) =>
	[
		.. Enumerable.Range(0, 241).Select(step =>
		{
			double back = hours * (240 - step) / 240;
			double? value = step switch
			{
				>= 90 and < 100 => null,
				200 => middle + (3 * swing),
				_ => middle + (swing * Math.Sin(step / 17.0))
			};

			return new HistorySample(now.AddHours(-back), value);
		})
	];

	public static IReadOnlyList<HistorySample> Plan(DateTimeOffset now, double hours) =>
	[
		.. Enumerable.Range(-8, 17).Select(step => new HistorySample(now.AddHours(step * hours / 8), step % 2 == 0 ? 18 : 21))
	];

	public static TimelineStretch Stretch(DateTimeOffset now, double from, double to, TimelineKind kind, string? colour = null, string? title = null) =>
		new(now.AddHours(from), now.AddHours(to), kind, colour, title);
}

/// <summary>A record a timer keeps adding to.</summary>
public sealed class MadeUpActivity : IActivitySource, IDisposable
{
	private readonly ActivityRecord<(DateTimeOffset At, string? Item, string What, string Category)> _record = new(capacity: 50);
	private readonly Timer _timer;
	private int _added;

	public MadeUpActivity()
	{
		DateTimeOffset now = DateTimeOffset.UtcNow;

		_record.Record((now.AddDays(-1).AddHours(-2), null, "Started", "change"));
		_record.Record((now.AddDays(-1), "a", "Turned on", "change"));
		_record.Record((now.AddHours(-3), "b", "Left as it is", "kept"));
		_record.Record((now.AddHours(-2), "a", "Set to 40 %", "change"));
		_record.Record((now.AddHours(-1), "b", "Checked", "check"));

		_timer = new Timer(_ => Add(), null, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(20));
	}

	public static IReadOnlyList<ActivityCategory> Categories { get; } =
	[
		new("change", "Changes", "What was changed"),
		new("kept", "Kept", "What was left alone"),
		new("check", "Checks", "What was only looked at", StartsHidden: true)
	];

	public int Capacity => _record.Capacity;

	public long Newest => _record.Newest;

	public ActivityRead Read()
	{
		var read = _record.Read();

		return new ActivityRead(
			[
				.. read.Entries.Select(entry => new ActivityReport(
					entry.Sequence,
					entry.Report.At,
					entry.Report.Item,
					entry.Report.Item is { } id ? $"Item {id.ToUpperInvariant()}" : null,
					entry.Report.Item is null ? null : "item/example",
					entry.Report.What,
					"Schedule",
					entry.Report.Category,
					entry.Sequence % 4 == 0 ? "A longer explanation." : null))
			],
			read.Newest);
	}

	public void Dispose() => _timer.Dispose();

	private void Add() => _record.Record((DateTimeOffset.UtcNow, "a", $"Change {Interlocked.Increment(ref _added)}", "change"));
}
