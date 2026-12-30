namespace Adaptive.Controls;

/// <summary>A point on the line, in the units of the two axes.</summary>
public readonly record struct CurvePoint(double X, double Y);

/// <summary>A gridline with its text.</summary>
public sealed record CurveTick(double At, string Text);

/// <summary>A stretch of the axis across, shaded behind the line and named beneath it.</summary>
public sealed record CurveBand(double From, double To, string Text);

/// <summary>Where things stand now. <c>Y</c> adds a dot, <c>null</c> leaves the line alone.</summary>
public sealed record CurveNow(double X, double? Y, string Text);

/// <summary>One axis of a graph with handles.</summary>
public sealed record CurveAxis
{
	/// <param name="lowest">Above 0 where the axis is logarithmic.</param>
	public CurveAxis(double lowest, double highest, bool isLogarithmic = false, IReadOnlyList<CurveTick>? ticks = null)
	{
		if (!double.IsFinite(lowest) || (isLogarithmic && lowest <= 0))
			throw new ArgumentOutOfRangeException(nameof(lowest), lowest, "A logarithmic axis starts above 0.");

		if (!double.IsFinite(highest) || highest <= lowest)
			throw new ArgumentOutOfRangeException(nameof(highest), highest, "An axis ends above where it starts.");

		Lowest = lowest;
		Highest = highest;
		IsLogarithmic = isLogarithmic;
		Ticks = ticks ?? [];
	}

	public double Lowest { get; }

	public double Highest { get; }

	public bool IsLogarithmic { get; }

	public IReadOnlyList<CurveTick> Ticks { get; }

	/// <summary>Where a value lies, from 0 at the lowest to 1 at the highest. A value outside is held at the end.</summary>
	public double ShareOf(double value)
	{
		// NaN fails both comparisons and would reach the markup.
		if (!(value > Lowest))
			return 0;

		if (value >= Highest)
			return 1;

		return IsLogarithmic
			? Math.Log(value / Lowest) / Math.Log(Highest / Lowest)
			: (value - Lowest) / (Highest - Lowest);
	}

	/// <summary>The value at a share of the axis: <see cref="ShareOf"/> the other way.</summary>
	public double ValueAt(double share)
	{
		double held = Math.Clamp(share, 0, 1);

		return IsLogarithmic
			? Lowest * Math.Pow(Highest / Lowest, held)
			: Lowest + (held * (Highest - Lowest));
	}

	/// <summary>The value on the nearest step, within the bounds.</summary>
	public double Held(double value, CurveWay way)
	{
		ArgumentNullException.ThrowIfNull(way);

		double step = StepAt(value, way);

		return Within(Math.Round(value / step, MidpointRounding.AwayFromZero) * step, way);
	}

	/// <summary>The value so many steps further up the axis, or down it where <paramref name="steps"/> is negative.</summary>
	public double Moved(double value, CurveWay way, int steps)
	{
		ArgumentNullException.ThrowIfNull(way);

		for (int left = Math.Abs(steps); left > 0; left--)
		{
			// On the way down from 20 the step is the one used below 20, or 19 would be skipped.
			double step = StepAt(steps < 0 ? value * (1 - 1e-9) : value, way);

			value = Held(value + (Math.Sign(steps) * step), way);
		}

		return value;
	}

	// One step across a logarithmic axis would be nothing to see at one end and half the axis at the other, so the
	// step follows the value: 0.5 from 2, 5 from 20, 50 from 200, and never finer than the handle's own.
	private double StepAt(double value, CurveWay way) =>
		IsLogarithmic && value > 0
			? Math.Max(way.Step, 0.5 * Math.Pow(10, Math.Floor(Math.Log10(value / 2))))
			: way.Step;

	// Bounds that have crossed answer the lowest: Math.Clamp would throw, and one handle often bounds another.
	// Rounded, or three steps of 0.1 are 0.30000000000000004.
	private static double Within(double value, CurveWay way) =>
		Math.Max(way.Lowest, Math.Min(way.Highest, Math.Round(value, 10)));
}
