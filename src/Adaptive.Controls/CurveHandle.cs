namespace Adaptive.Controls;

/// <summary>How a handle moves along one axis.</summary>
public sealed record CurveWay
{
	/// <param name="step">The smallest change. On a logarithmic axis the step grows with the value.</param>
	public CurveWay(double lowest, double highest, double step = 1)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);

		Lowest = lowest;
		Highest = highest;
		Step = step;
	}

	public double Lowest { get; }

	public double Highest { get; }

	public double Step { get; }
}

/// <summary>A point on the graph that can be taken hold of.</summary>
/// <param name="Id">What the handle is known by; never shown.</param>
/// <param name="Name">What it sets, in the reader's language.</param>
/// <param name="Text">Its value with the unit, as it is read aloud.</param>
/// <param name="Sideways">How it moves along x, or <c>null</c> where it does not.</param>
/// <param name="Upright">How it moves along y, or <c>null</c> where it does not.</param>
public sealed record CurveHandle(
	string Id,
	double X,
	double Y,
	string Name,
	string Text,
	CurveWay? Sideways = null,
	CurveWay? Upright = null);

/// <summary>Where a handle has been moved to, on its steps and within its bounds.</summary>
public sealed record CurveMove(string Id, double X, double Y);
