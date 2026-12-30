using Adaptive.HomeAssistant;
using Adaptive.Steering;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class SteeringMemoryTests : IAsyncLifetime
{
	private const string First = MadeUpHouse.First;
	private const string Second = MadeUpHouse.Second;

	private readonly MadeUpHouse _house = new();
	private readonly DateTimeOffset _start;

	public SteeringMemoryTests() => _start = _house.Time.Now;

	public ValueTask InitializeAsync() => ValueTask.CompletedTask;

	public ValueTask DisposeAsync() => _house.DisposeAsync();

	[Fact]
	public async Task A_value_chosen_on_a_page_is_still_held_after_a_restart_with_the_time_that_was_left()
	{
		await FollowedAsync();
		Assert.True((await PressAsync(25)).Taken);
		await _house.RoundAsync();
		_house.Sent.Clear();

		await RestartAfterAsync(minutes: 30);

		Assert.Equal(25, _house.Standing.Hold?.Values[First]);
		Assert.Equal(_start.AddHours(2), _house.Standing.HoldEndsAt);
		Assert.Equal("Set manually, held until 14:00", _house.Standing.Reason.Text());
		Assert.Empty(_house.Sent);

		_house.Time.Now = _start.AddHours(2);
		await _house.RoundAsync();

		Assert.Null(_house.Standing.Hold);
		Assert.Equal([(First, 21)], _house.Sent);
	}

	[Fact]
	public async Task A_hold_that_ran_out_during_the_stop_is_not_carried_on()
	{
		await FollowedAsync();
		await PressAsync(25);
		await _house.RoundAsync();
		_house.Sent.Clear();

		await RestartAfterAsync(minutes: 121);

		Assert.Null(_house.Standing.Hold);
		Assert.Equal([(First, 21)], _house.Sent);
	}

	[Fact]
	public async Task What_is_left_out_of_the_list_is_gone_from_the_file_but_an_empty_list_takes_nothing()
	{
		_house.Items = [new("item-1", "Room A", [First]), new("item-2", "Room B", [Second])];
		await _house.StartAsync();
		await _house.StopAsync();

		List<SteeredItem> all = _house.Items;
		_house.Items = [];
		await _house.StartAsync();
		Assert.Contains(Second, File.ReadAllText(_house.MemoryPath), StringComparison.Ordinal);

		_house.Items = [all[0]];
		await _house.RoundAsync();
		string left = File.ReadAllText(_house.MemoryPath);

		Assert.Contains(First, left, StringComparison.Ordinal);
		Assert.DoesNotContain(Second, left, StringComparison.Ordinal);
		Assert.DoesNotContain("item-2", left, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task A_restart_switches_nothing_on_until_the_wish_has_been_off_or_a_person_asks(bool isHomeAssistants)
	{
		await OffAsync();

		if (isHomeAssistants)
			await _house.RestartHomeAssistantAsync(wished: 21);
		else
			await RestartAfterAsync(5, () => _house.Wished = 21);

		// Neither time nor another level switches it on.
		_house.Wished = 22;
		await _house.PassAsync(5);
		Assert.Empty(_house.Sent);
		Assert.True(_house.Standing.Devices[First].KeptOff);

		_house.Wished = 0;
		await _house.RoundAsync();
		_house.Wished = 21;
		await _house.RoundAsync();
		Assert.Equal([(First, 21)], _house.Sent);

		await OffAsync();
		await RestartAfterAsync(5, () => _house.Wished = 21);
		Assert.Empty(_house.Sent);
		await _house.Steering.AutomaticAsync(MadeUpHouse.Item);
		await _house.RoundAsync();
		Assert.Equal([(First, 21)], _house.Sent);
	}

	[Fact]
	public async Task A_planned_change_that_came_during_the_stop_is_made_at_once()
	{
		_house.Wished = 17;
		await FollowedAsync(17);

		await RestartAfterAsync(20, () => _house.Wished = 21);

		Assert.Equal([(First, 21)], _house.Sent);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task A_wait_goes_on_over_a_restart_and_one_that_has_passed_is_carried_out_at_once(bool hasPassed)
	{
		DateTimeOffset due = _start.AddHours(2);
		List<DateTimeOffset?> asked = [];

		await OffAsync();
		_house.Wish = question =>
		{
			asked.Add(question.SwitchOnAt);

			return question.At < due && (question.SwitchOnAt is null || question.SwitchOnAt == due)
				? _house.At(0) with { SwitchOnAt = due }
				: _house.At(21);
		};
		await _house.RoundAsync();
		asked.Clear();

		await RestartAfterAsync(hasPassed ? 180 : 60);
		Assert.Equal(due, asked[0]);

		if (!hasPassed)
		{
			Assert.Empty(_house.Sent);
			_house.Time.Now = due;
			await _house.RoundAsync();
		}

		Assert.Equal([(First, 21)], _house.Sent);
		await _house.RoundAsync();
		Assert.Null(asked[^1]);
	}

	[Fact]
	public async Task A_wish_that_rests_on_a_reading_switches_on_only_once_there_is_a_new_one()
	{
		DateTimeOffset readAt = _start;

		await OffAsync();
		await RestartAfterAsync(5, () => _house.Wish = _ => _house.At(21) with { ReadAt = readAt });
		await _house.PassAsync(2);
		Assert.Empty(_house.Sent);

		readAt = _house.Time.Now;
		await _house.RoundAsync();
		Assert.Equal([(First, 21)], _house.Sent);
	}

	[Fact]
	public async Task A_change_while_the_app_was_stopped_is_manual_but_one_Home_Assistant_starting_made_is_nobodys()
	{
		await OffAsync();
		await _house.StopAsync();
		_house.Time.Now = _start.AddMinutes(10);
		_house.Set(First, "25");
		_house.Time.Now = _start.AddMinutes(20);
		await _house.StartAsync();

		Assert.Equal((25, ChangeOrigin.HaUser), (_house.Standing.Hold!.Values[First], _house.Standing.Hold.Origin));
		Assert.Equal(_start.AddMinutes(130), _house.Standing.HoldEndsAt);
		Assert.Empty(_house.Sent);

		await _house.Steering.AutomaticAsync(MadeUpHouse.Item);
		await _house.RoundAsync();
		Assert.Equal([(First, 0)], _house.Sent);
		_house.Sent.Clear();

		await _house.StopAsync();
		_house.Time.Now = _start.AddMinutes(30);
		await _house.RestartHomeAssistantAsync("25");
		await _house.StartAsync();

		Assert.Null(_house.Standing.Hold);
		Assert.Equal([(First, 0)], _house.Sent);
	}

	[Fact]
	public async Task A_device_that_does_not_follow_is_told_about_once_also_over_a_restart()
	{
		await FollowedAsync();
		_house.Stuck.Add(First);
		_house.Wished = 23;
		await _house.PassAsync(6);

		Assert.False(_house.Standing.Devices[First].Following);
		Assert.Contains("Device A has not changed since 2026-03-10 12:00", Assert.Single(Told()), StringComparison.Ordinal);

		await RestartAfterAsync(minutes: 10);
		await _house.PassAsync(10);
		Assert.Single(Told());
		Assert.Equal("create", _house.Notices[^1].Action);

		_house.Stuck.Clear();
		await _house.PassAsync(20);
		await _house.RoundAsync();
		Assert.Equal("dismiss", _house.Notices[^1].Action);

		IEnumerable<string?> Told() => _house.Notices.Where(notice => notice.Action == "create").Select(notice => notice.Text);
	}

	private Task<PressAnswer> PressAsync(double value) =>
		_house.Steering.SetAsync(MadeUpHouse.Item, new Dictionary<string, double> { [First] = value }, userId: MadeUpHouse.Person);

	/// <summary>The app has run a while, and the device is on and as wished.</summary>
	private async Task FollowedAsync(double at = 21)
	{
		_house.Set(First, at.ToString(System.Globalization.CultureInfo.InvariantCulture), user: null);
		await _house.StartAsync();
		Assert.Equal(at, _house.Standing.Devices[First].Reported?.Value);
	}

	/// <summary>The app runs, and has the device off as wished.</summary>
	private async Task OffAsync()
	{
		await _house.StopAsync();
		_house.Wished = 0;
		await _house.StartAsync();
		await _house.RoundAsync();
		Assert.Equal(0, _house.Standing.Devices[First].Commanded?.Value);
		_house.Sent.Clear();
	}

	private async Task RestartAfterAsync(int minutes, Action? meanwhile = null)
	{
		await _house.StopAsync();
		_house.Time.Now = _house.Time.Now.AddMinutes(minutes);
		meanwhile?.Invoke();
		await _house.StartAsync();
	}
}
