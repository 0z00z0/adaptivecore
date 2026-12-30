using System.Globalization;

using Adaptive.HomeAssistant;
using Adaptive.Steering;

using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class FollowerTests
{
	private const string Device = "climate.example_1";
	private const string AppUser = "app-user";
	private const string Person = "person-user";

	private static readonly DateTimeOffset Start = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
	private static readonly SteeringReason Reason = new("plan", () => "Plan");

	private readonly FixedTime _time = new(Start);
	private readonly OwnCommands _own;
	private readonly List<double> _sent = [];

	public FollowerTests() => _own = new OwnCommands(_time, AppUser);

	[Fact]
	public async Task An_own_command_answered_after_twenty_seconds_is_not_manual()
	{
		Follower<double> follower = await Asked(from: 18, wanted: 21);

		After(TimeSpan.FromSeconds(20));

		Assert.Null(follower.Heard(Change("18", "21", AppUser)));
	}

	[Fact]
	public async Task A_device_that_comes_back_is_nobodys_change_and_gets_the_wanted_value()
	{
		Follower<double> follower = await Asked(from: 18, wanted: 21);
		follower.Heard(Change("18", "21", AppUser));

		After(TimeSpan.FromMinutes(5));
		follower.Heard(Change("21", "unavailable", null));
		await Want(follower, 21);

		After(TimeSpan.FromMinutes(5));

		Assert.Null(follower.Heard(Change("unavailable", "16", null)));

		await Want(follower, 21);

		Assert.Equal([21, 21], _sent);
	}

	[Fact]
	public async Task A_persons_change_is_manual_and_so_is_setting_it_back()
	{
		Follower<double> follower = await Asked(from: 18, wanted: 21);
		follower.Heard(Change("18", "21", AppUser));

		After(TimeSpan.FromMinutes(5));
		ManualChange<double>? up = follower.Heard(Change("21", "24", Person));

		Assert.Equal((24, ChangeOrigin.HaUser), (up!.Value, up.Origin));

		After(TimeSpan.FromMinutes(5));

		Assert.Equal(21, follower.Heard(Change("24", "21", Person))?.Value);
	}

	[Fact]
	public async Task A_device_that_does_not_follow_is_asked_less_and_less_often_and_not_while_it_is_away()
	{
		Follower<double> follower = await Asked(from: 18, wanted: 21);
		List<int> minutes = [];
		int? notFollowingAt = null;

		for (int minute = 1; minute <= 50; minute++)
		{
			_time.Now = Start.AddMinutes(minute);
			int before = _sent.Count;
			await Want(follower, 21);

			if (_sent.Count > before)
				minutes.Add(minute);

			if (follower.State.IsNotFollowing)
				notFollowingAt ??= minute;
		}

		Assert.Equal([1, 3, 7, 15, 31, 47], minutes);
		Assert.Equal(3, notFollowingAt);

		follower.Heard(Change("18", "unavailable", null));
		_sent.Clear();
		After(TimeSpan.FromHours(1));
		await Want(follower, 21);

		Assert.Empty(_sent);
	}

	[Fact]
	public async Task A_value_the_device_rounds_is_not_sent_again()
	{
		Follower<double> follower = await Asked(from: 18, wanted: 21.3);

		After(TimeSpan.FromSeconds(2));

		Assert.Null(follower.Heard(Change("18", "21.5", AppUser)));

		After(TimeSpan.FromHours(1));
		await Want(follower, 21.3);

		Assert.Equal([21.3], _sent);
		Assert.False(follower.State.IsNotFollowing);
	}

	// Times are minutes before now; null is not known. What is remembered is a command to 21.
	[Theory]
	[InlineData("the same as remembered", 60, "21", 10, 600, null, true, false, false)]
	[InlineData("changed while the app was stopped", 60, "24", 10, 600, null, true, true, false)]
	[InlineData("changed before the last command", 60, "24", 90, 600, null, true, false, true)]
	[InlineData("changed before the last release", 60, "24", 10, 600, 5, true, false, true)]
	[InlineData("changed by Home Assistant starting", 60, "24", 10, 10, null, true, false, true)]
	[InlineData("the start is not read yet", 60, "24", 10, null, null, false, false, false)]
	[InlineData("nothing remembered", null, "24", 10, 600, null, true, false, false)]
	public async Task The_first_look_tells_a_change_from_what_a_restart_does(
		string because, int? commanded, string reported, int changed, int? started, int? released, bool looked, bool manual, bool sent)
	{
		Follower<double> follower = Create(commanded is { } ago ? new Commanded<double>(21, Ago(ago), "plan") : null);

		ManualChange<double>? change = follower.FirstLook(
			State(reported, Person, Ago(changed)),
			started is { } start ? Ago(start) : null,
			released is { } release ? Ago(release) : null);

		if (change is null)
			await Want(follower, 21);

		Assert.True(
			(looked, manual, sent) == (follower.HasLooked, change is not null, _sent.Count > 0),
			$"{because}: looked {follower.HasLooked}, manual {change is not null}, sent {_sent.Count}");

		if (commanded is not null)
			return;

		// Taken over as it stands until the wish changes.
		await Want(follower, 20);

		Assert.Equal([20], _sent);
	}

	private Follower<double> Create(Commanded<double>? remembered) => new(
		Device,
		new DeviceKind<double>
		{
			Read = static (EntityState state, out double value) =>
				double.TryParse(state.State, NumberStyles.Float, CultureInfo.InvariantCulture, out value),
			Same = static (one, other) => Math.Abs(one - other) < 0.05,
			SwitchesOn = static (_, _) => false,
			Rounded = static (asked, landed) => Math.Abs(asked - landed) <= 0.25,
			Send = (_, value, _, _) =>
			{
				_sent.Add(value);

				return Task.FromResult<(ActionOutcome, string?)>((ActionOutcome.Called, null));
			}
		},
		_own,
		_time,
		NullLogger.Instance,
		remembered);

	private async Task<Follower<double>> Asked(double from, double wanted)
	{
		Follower<double> follower = Create(new Commanded<double>(from, Ago(60), "plan"));
		follower.FirstLook(State(from.ToString(CultureInfo.InvariantCulture), null, Ago(59)), Ago(600), null);
		await Want(follower, wanted);

		Assert.Equal([wanted], _sent);

		return follower;
	}

	private static async Task Want(Follower<double> follower, double value)
	{
		follower.Want(value, Reason, "home", isChosen: false, CancellationToken.None);
		await follower.Sending;
	}

	private void After(TimeSpan passed) => _time.Now += passed;

	private DateTimeOffset Ago(int minutes) => _time.Now.AddMinutes(-minutes);

	private StateChange Change(string from, string to, string? user) =>
		new(null!, State(from, null, Ago(60)), State(to, user, _time.Now));

	private static EntityState State(string state, string? user, DateTimeOffset at) => new()
	{
		EntityId = Device,
		State = state,
		LastChanged = at.UtcDateTime,
		LastUpdated = at.UtcDateTime,
		Context = new Context { UserId = user }
	};
}
