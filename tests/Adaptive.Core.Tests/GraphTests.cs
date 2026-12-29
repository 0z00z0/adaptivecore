using Adaptive.HomeAssistant;
using Adaptive.Overview;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class GraphTests
{
	private static readonly DateTimeOffset Now = new(2026, 4, 2, 12, 0, 0, TimeSpan.Zero);

	private static readonly GraphSpan Day = new(TimeSpan.FromHours(24), TimeSpan.Zero, false);

	[Fact]
	public void Two_scales_share_the_time_and_never_the_values()
	{
		Graph graph = Graph.Build(
			[
				new GraphSeries([At(-2, 0), At(-1, 50)], GraphLook.Measured),
				new GraphSeries([At(-2, 0), At(-1, 1000)], GraphLook.Estimate, GraphSide.Right)
			],
			new GraphAxis("%", 0, 100), new GraphAxis("W", 0, 2000), Now, Day, TimeZoneInfo.Utc);

		Assert.Equal(graph.Runs[0].Points, graph.Runs[1].Points);
		Assert.Equal([100, 50], graph.Runs[0].Points.Select(point => point.Y));
	}

	[Fact]
	public void A_gap_is_not_drawn_across_and_thinning_keeps_a_short_peak()
	{
		List<HistorySample> samples = [.. Enumerable.Range(0, 20000).Select(second => new HistorySample(Now.AddSeconds(second - 30000), 1))];
		samples[5000] = samples[5000] with { Value = 9 };
		samples[10000] = samples[10000] with { Value = null };

		Graph graph = Graph.Build([new GraphSeries(samples, GraphLook.Measured)], new GraphAxis("°C", 0, 10), null, Now, Day, TimeZoneInfo.Utc);

		Assert.Equal(2, graph.Runs.Count);
		Assert.Equal(10, graph.Runs[0].Points.Min(point => point.Y), 3);
		Assert.True(graph.Runs[0].Points.Count < 1000);
	}

	[Fact]
	public void Two_weeks_across_a_clock_change_have_room_for_their_labels()
	{
		TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo");

		Graph graph = Graph.Build(
			[new GraphSeries([At(-100, 5)], GraphLook.Measured, Stepped: true)],
			new GraphAxis("°C"), null, Now, new GraphSpan(TimeSpan.FromDays(14), TimeSpan.Zero, false), zone);

		Assert.InRange(graph.Ticks.Count, 1, 3);
	}

	[Fact]
	public void Stretches_join_only_their_own_kind_and_start_inside_the_window()
	{
		TimeWindow window = TimeWindow.Around(Now, TimeSpan.FromHours(10), TimeSpan.Zero, TimeZoneInfo.Utc);
		TimelineStretch Stretch(int from, int to, string? colour = null) => new(Now.AddHours(from), Now.AddHours(to), TimelineKind.On, colour);

		var joined = TimelineShape.Stretches([Stretch(-20, -8), Stretch(-8, -5)], window);
		var apart = TimelineShape.Stretches([Stretch(-8, -5, "red"), Stretch(-5, -2, "blue")], window);

		Assert.Equal((0, 50), (Assert.Single(joined).Left, joined[0].Width));
		Assert.Equal(2, apart.Count);
		Assert.Equal(apart[0].Left + apart[0].Width, apart[1].Left);
	}

	private static HistorySample At(int hours, double value) => new(Now.AddHours(hours), value);
}
