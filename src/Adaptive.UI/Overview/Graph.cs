using Adaptive.HomeAssistant;

namespace Adaptive.UI;

public enum GraphLook { Measured, Planned, Estimate, Area }

public enum GraphSide { Left, Right }

/// <summary>One line of a graph. <c>Ahead</c> starts at now with the last known value.</summary>
/// <param name="Stepped">Each value holds until the next, as a set-point does.</param>
/// <param name="Marked">The changes are marked, where the span asks for marks.</param>
public sealed record GraphSeries(
	IReadOnlyList<HistorySample> Behind,
	GraphLook Look,
	GraphSide Side = GraphSide.Left,
	bool Stepped = false,
	IReadOnlyList<HistorySample>? Ahead = null,
	bool Marked = false);

/// <summary>A scale. A fixed end holds what is outside it; a free end is rounded outwards past <c>Air</c>.</summary>
public sealed record GraphAxis(string Unit, double? Lowest = null, double? Highest = null, double Air = 0.5);

/// <summary>A point in per cent of the drawing; Y runs downwards.</summary>
public readonly record struct GraphPoint(double X, double Y);

/// <summary>One unbroken line.</summary>
public sealed record GraphRun(GraphLook Look, bool IsAhead, IReadOnlyList<GraphPoint> Points);

public sealed record GraphScale(double Lowest, double Highest, string Unit);

public sealed record GraphTick(double X, string Label);

/// <summary>A point where a marked line changes, with the new value.</summary>
public sealed record GraphMark(double X, double Y, double Value, GraphSide Side);

/// <summary>Recent and next hours ready to draw.</summary>
public sealed record Graph(
	IReadOnlyList<GraphRun> Runs,
	double NowX,
	GraphScale? Left,
	GraphScale? Right,
	bool HasRightAxis,
	IReadOnlyList<GraphTick> Ticks,
	IReadOnlyList<GraphMark> Marks)
{
	// A run longer than this is thinned to what a drawing this narrow can show.
	private const int MostPoints = 400;

	private const int Steps = 200;

	// Labels nearer an edge than this share of the width would run into the axis text.
	private const double EdgeMargin = 6;

	public bool IsEmpty => Runs.Count == 0;

	/// <param name="right">A second scale, or <c>null</c> for one. The two share time, never values.</param>
	/// <param name="mostLabels">The most labels on the time axis.</param>
	public static Graph Build(
		IReadOnlyList<GraphSeries> series,
		GraphAxis left,
		GraphAxis? right,
		DateTimeOffset now,
		GraphSpan span,
		TimeZoneInfo zone,
		int mostLabels = 3)
	{
		ArgumentNullException.ThrowIfNull(series);
		ArgumentNullException.ThrowIfNull(left);
		ArgumentNullException.ThrowIfNull(span);
		ArgumentNullException.ThrowIfNull(zone);

		if (right is null && series.Any(one => one.Side == GraphSide.Right))
			throw new ArgumentException("A series on the right side needs a right axis.", nameof(series));

		DateTimeOffset start = now - span.Behind;
		DateTimeOffset end = now + span.Ahead;

		List<(GraphSeries Series, bool IsAhead, List<(DateTimeOffset At, double Value)> Line)> lines = [];

		foreach (GraphSeries one in series)
		{
			List<HistorySample> behind = [.. one.Behind.Where(sample => sample.At >= start && sample.At <= now).OrderBy(sample => sample.At)];

			// A value holds until the next, so the last before the window is the value at its left edge.
			if (one.Behind.Where(sample => sample.At < start).MaxBy(sample => sample.At) is { } before && (behind.Count == 0 || behind[0].At > start))
				behind.Insert(0, before with { At = start });

			foreach (List<(DateTimeOffset At, double Value)> run in RunsOf(behind, one.Stepped, now))
				lines.Add((one, false, run));

			if (end > now && Forward(one, behind, now, end) is { } ahead)
				lines.Add((one, true, ahead));
		}

		GraphScale? Scale(GraphSide side, GraphAxis? axis)
		{
			double[] values = [.. lines.Where(line => line.Series.Side == side).SelectMany(line => line.Line).Select(point => point.Value)];

			if (axis is null || values.Length == 0)
				return null;

			double lowest = axis.Lowest ?? Math.Floor(values.Min() - axis.Air);
			double highest = axis.Highest ?? Math.Ceiling(values.Max() + axis.Air);

			if (highest <= lowest)
			{
				if (axis.Highest is not null && axis.Lowest is null)
					lowest = highest - 1;
				else
					highest = lowest + 1;
			}

			return new GraphScale(lowest, highest, axis.Unit);
		}

		GraphScale? leftScale = Scale(GraphSide.Left, left);
		GraphScale? rightScale = Scale(GraphSide.Right, right);

		double X(DateTimeOffset at) => Math.Clamp((at - start) / (end - start) * 100, 0, 100);

		GraphPoint At(GraphSide side, (DateTimeOffset At, double Value) point)
		{
			GraphScale scale = (side == GraphSide.Left ? leftScale : rightScale)!;
			double held = Math.Clamp(point.Value, scale.Lowest, scale.Highest);

			return new GraphPoint(X(point.At), (scale.Highest - held) / (scale.Highest - scale.Lowest) * 100);
		}

		List<GraphRun> runs = [.. lines
			.OrderBy(line => Order(line.Series.Look))
			.Select(line => new GraphRun(line.Series.Look, line.IsAhead, Thin([.. line.Line.Select(point => At(line.Series.Side, point))])))];

		List<GraphMark> marks = [];

		if (span.Marks)
		{
			foreach ((GraphSeries one, _, List<(DateTimeOffset At, double Value)> line) in lines.Where(line => line.Series.Marked))
				marks.AddRange(Changes(line).Select(point => new GraphMark(At(one.Side, point).X, At(one.Side, point).Y, point.Value, one.Side)));
		}

		return new Graph(
			runs,
			X(now),
			leftScale,
			rightScale,
			right is not null,
			runs.Count == 0
				? []
				: [.. TimeTicks.Between(start, end, zone, mostLabels, EdgeMargin).Select(tick => new GraphTick(X(tick.At), tick.Label))],
			[.. marks.OrderBy(mark => mark.X)]);
	}

	private static int Order(GraphLook look) => look switch
	{
		GraphLook.Area => 0,
		GraphLook.Planned => 1,
		GraphLook.Estimate => 2,
		_ => 3
	};

	// A gap ends a run and the next value starts a new one; nothing is drawn across it.
	private static List<List<(DateTimeOffset At, double Value)>> RunsOf(List<HistorySample> samples, bool stepped, DateTimeOffset now)
	{
		List<List<(DateTimeOffset At, double Value)>> runs = [];
		List<(DateTimeOffset At, double Value)>? run = null;

		foreach (HistorySample sample in samples)
		{
			if (sample.Value is not { } value)
			{
				run = null;
				continue;
			}

			if (run is null)
			{
				run = [];
				runs.Add(run);
			}
			else if (stepped)
			{
				run.Add((sample.At, run[^1].Value));
			}

			run.Add((sample.At, value));
		}

		// A stepped value holds until it is replaced, so the last one reaches the present.
		if (stepped && run is { Count: > 0 } open && open[^1].At < now)
			open.Add((now, open[^1].Value));

		return runs;
	}

	private static List<(DateTimeOffset At, double Value)>? Forward(
		GraphSeries series, List<HistorySample> behind, DateTimeOffset now, DateTimeOffset end)
	{
		if (series.Ahead is not { } ahead || behind.LastOrDefault(sample => sample.Value is not null)?.Value is not { } first)
			return null;

		List<(DateTimeOffset At, double Value)> line = [(now, first)];

		foreach (HistorySample step in ahead.Where(step => step.At > now).OrderBy(step => step.At))
		{
			(DateTimeOffset lastAt, double last) = line[^1];
			double next = step.Value ?? last;

			if (step.At > end)
			{
				// A slope towards a point past the window is cut at the edge.
				if (!series.Stepped)
					line.Add((end, last + ((next - last) * ((end - lastAt) / (step.At - lastAt)))));

				break;
			}

			if (series.Stepped)
				line.Add((step.At, last));

			line.Add((step.At, next));
		}

		if (series.Stepped)
			line.Add((end, line[^1].Value));

		return line;
	}

	// A step is two points at one moment with two values; the second is the new one.
	private static IEnumerable<(DateTimeOffset At, double Value)> Changes(List<(DateTimeOffset At, double Value)> line)
	{
		for (int index = 1; index < line.Count; index++)
		{
			if (line[index].At == line[index - 1].At && line[index].Value != line[index - 1].Value)
				yield return line[index];
		}
	}

	// First, lowest, highest and last of each step of the width, so a short peak stays and the ends never move.
	private static List<GraphPoint> Thin(List<GraphPoint> points)
	{
		if (points.Count <= MostPoints)
			return points;

		static int Step(GraphPoint point) => Math.Min(Steps - 1, (int)(point.X / 100 * Steps));

		List<GraphPoint> kept = [];

		for (int from = 0, to; from < points.Count; from = to + 1)
		{
			int low = from, high = from;

			for (to = from; to + 1 < points.Count && Step(points[to + 1]) == Step(points[from]); to++)
			{
				if (points[to + 1].Y < points[high].Y)
					high = to + 1;

				if (points[to + 1].Y > points[low].Y)
					low = to + 1;
			}

			foreach (int index in new[] { from, low, high, to }.Distinct().Order())
				kept.Add(points[index]);
		}

		return kept;
	}
}
