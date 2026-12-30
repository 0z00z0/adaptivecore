using System.Text.Json;

using Adaptive.Languages;
using Adaptive.Steering;
using Adaptive.Storage;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class SteeringNumbersTests
{
	private static readonly DateTimeOffset At = new(2027, 1, 12, 12, 0, 0, TimeSpan.Zero);
	private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo");

	[Fact]
	public void One_safe_measurement_counts_at_once_and_four_of_the_other_kind_do_not()
	{
		LearntNumber number = LearntNumber.Starting(2, SafeDirection.Lower);

		Assert.Equal(1.5, number.Observe(1.5, At).Value);

		for (int measurement = 0; measurement < 4; measurement++)
			number = number.Observe(3, At);

		Assert.Equal(2, number.Value);
		Assert.Equal(3, number.Observe(3, At).Value);
	}

	[Fact]
	public void A_number_already_saved_reads_back_the_same()
	{
		const string saved = """
			{
			  "StartingValue": 1.5,
			  "Safe": "Higher",
			  "Ceiling": 4,
			  "Floor": 0,
			  "SystemValue": 2.25,
			  "ValueSetByAPerson": 3,
			  "MeasurementCount": 7,
			  "AgreementsSoFar": 2,
			  "LastChangedAt": "2027-01-12T12:00:00+00:00",
			  "ChangedBeforeTheClockWasSet": false,
			  "Value": 3,
			  "Measured": true,
			  "LockedByAPerson": true
			}
			""";

		Assert.Equal(
			new LearntNumber
			{
				StartingValue = 1.5,
				Safe = SafeDirection.Higher,
				Ceiling = 4,
				Floor = 0,
				SystemValue = 2.25,
				ValueSetByAPerson = 3,
				MeasurementCount = 7,
				AgreementsSoFar = 2,
				LastChangedAt = At
			},
			JsonSerializer.Deserialize<LearntNumber>(saved, JsonNoteFile.CreateSerializerOptions()));
	}

	// The clocks go forward on 2027-03-28 and back on 2027-10-31.
	[Theory]
	[InlineData("2027-03-27T20:00:00+01:00", "2027-03-28T06:00:00+02:00", "2027-03-28T00:00:00+01:00")]
	[InlineData("2027-10-30T20:00:00+02:00", "2027-10-31T06:00:00+01:00", "2027-10-31T02:00:00+02:00")]
	public void A_start_before_a_clock_change_counts_the_hours_that_pass(string now, string deadline, string start)
	{
		DateTimeOffset moment = DateTimeOffset.Parse(now, null);
		DateTimeOffset readyBy = WallClock.Next(moment, new TimeOnly(6, 0), Zone);

		Assert.Equal(DateTimeOffset.Parse(deadline, null), readyBy);
		Assert.Equal(DateTimeOffset.Parse(start, null), StartInTime.For(moment, readyBy, TimeSpan.FromHours(4)).StartAt);
	}

	[Fact]
	public void What_has_begun_stays_begun_until_its_deadline()
	{
		DateTimeOffset deadline = At.AddHours(5);

		StartInTime late = StartInTime.For(At, deadline, TimeSpan.FromHours(6));
		Assert.True(late.StartNow);
		Assert.Equal(TimeSpan.FromHours(2.5), late.LateBy);

		Assert.True(StartInTime.For(At.AddHours(1), deadline, TimeSpan.FromHours(1), late.BegunFor).StartNow);
		Assert.False(StartInTime.For(At.AddHours(1), deadline.AddDays(1), TimeSpan.FromHours(1), late.BegunFor).StartNow);
		Assert.False(StartInTime.For(deadline, deadline, TimeSpan.FromHours(1), late.BegunFor).StartNow);
	}
}
