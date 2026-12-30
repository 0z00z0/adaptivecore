using Adaptive.Controls;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>What a handle is dragged to is written into a person's settings.</summary>
public sealed class CurveTests
{
	private static readonly CurveAxis Linear = new(-10, 30);

	private static readonly CurveAxis Logarithmic = new(1, 100_000, isLogarithmic: true);

	[Theory]
	[InlineData(-10, 0)]
	[InlineData(0, 0.25)]
	[InlineData(30, 1)]
	[InlineData(99, 1)]
	[InlineData(double.NaN, 0)]
	public void A_value_has_its_place_on_a_linear_axis(double value, double share) =>
		Assert.Equal(share, Linear.ShareOf(value), 9);

	[Theory]
	[InlineData(0, 0)]
	[InlineData(1, 0)]
	[InlineData(10, 0.2)]
	[InlineData(1_000, 0.6)]
	[InlineData(100_000, 1)]
	public void A_logarithmic_axis_gives_every_tenfold_the_same_width(double value, double share) =>
		Assert.Equal(share, Logarithmic.ShareOf(value), 9);

	[Fact]
	public void A_place_gives_back_the_value_that_was_drawn_there()
	{
		foreach (CurveAxis axis in new[] { Linear, Logarithmic, new CurveAxis(0.5, 40, isLogarithmic: true) })
			for (double share = 0; share <= 1; share += 0.125)
				Assert.Equal(share, axis.ShareOf(axis.ValueAt(share)), 9);
	}

	[Theory]
	[InlineData(21.3, 21.5)]
	[InlineData(-99, 5)]
	[InlineData(99, 28)]
	public void A_drag_lands_on_a_step_within_the_bounds(double dragged, double held) =>
		Assert.Equal(held, Linear.Held(dragged, new CurveWay(5, 28, 0.5)));

	[Theory]
	[InlineData(7.4, 7)]
	[InlineData(123, 125)]
	[InlineData(1_234, 1_250)]
	[InlineData(12_345, 12_500)]
	public void The_step_on_a_logarithmic_axis_follows_the_value(double dragged, double held) =>
		Assert.Equal(held, Logarithmic.Held(dragged, new CurveWay(1, 100_000)));

	[Theory]
	[InlineData(19, 1, 20)]
	[InlineData(20, 1, 25)]
	[InlineData(20, -1, 19)]
	[InlineData(200, -1, 195)]
	[InlineData(1, -1, 1)]
	[InlineData(15, 10, 45)]
	public void A_key_takes_whole_steps_and_stops_at_the_bound(double from, int steps, double to) =>
		Assert.Equal(to, Logarithmic.Moved(from, new CurveWay(1, 100_000), steps));

	[Fact]
	public void Small_steps_leave_no_remainder() =>
		Assert.Equal(0.3, new CurveAxis(0, 1).Moved(0, new CurveWay(0, 1, 0.1), 3));

	// One handle is often the other's bound, and an exception out of a key press ends the page.
	[Fact]
	public void Bounds_that_have_crossed_answer_the_lowest() =>
		Assert.Equal(50, Linear.Held(20, new CurveWay(50, 10)));
}
