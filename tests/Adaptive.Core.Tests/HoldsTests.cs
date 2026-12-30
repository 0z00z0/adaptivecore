using Adaptive.HomeAssistant;
using Adaptive.Steering;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

using NetDaemon.HassModel.Entities;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class HoldsTests : IDisposable
{
	private const string Item = "item-1";
	private const string First = "number.example_1";
	private const string Second = "number.example_2";

	private static readonly DateTimeOffset Start = new(2027, 1, 12, 12, 0, 0, TimeSpan.Zero);
	private static readonly SteeringReason Any = new("any", () => "Any");

	private readonly ServiceProvider _services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
	private readonly FixedTime _time = new(Start);
	private readonly Holds<double> _holds;

	private TimeSpan? _length = TimeSpan.FromHours(2);

	public HoldsTests()
	{
		DeviceKind<double> kind = new()
		{
			Read = (EntityState state, out double value) => double.TryParse(state.State, out value),
			Same = (one, other) => Math.Abs(one - other) < 0.05,
			SwitchesOn = (_, _) => false,
			Fit = (value, _) => Math.Round(value * 2, MidpointRounding.AwayFromZero) / 2,
			Send = (_, _, _, _) => throw new InvalidOperationException("A hold sends nothing.")
		};

		_holds = new(kind, _ => _length, new(_services.GetRequiredService<IStringLocalizer<SteeringStrings>>()), _time);
	}

	public void Dispose() => _services.Dispose();

	[Fact]
	public void A_hold_ends_at_its_time_and_not_before()
	{
		Change(First, 25, Start);

		Assert.Equal(Start.AddHours(2), _holds.EndsAt(Item));

		_time.Now = Start.AddHours(2).AddTicks(-1);
		Assert.Null(Settle());

		_time.Now = Start.AddHours(2);
		Assert.Equal(new HoldEnd(Start.AddHours(2), HoldEndings.TimeUp), Settle());
		Assert.Null(_holds.Current(Item));
	}

	[Fact]
	public void A_second_touch_starts_the_time_again_and_a_touch_after_the_end_starts_afresh()
	{
		Change(First, 25, Start);
		Change(Second, 26, Start.AddHours(1));

		Assert.Equal(Start.AddHours(3), _holds.EndsAt(Item));
		Assert.Equal(2, _holds.Current(Item)!.Values.Count);

		// As after a stop: the hold ran out, and then a device was set, before any round.
		_time.Now = Start.AddHours(5);
		Change(Second, 27, Start.AddHours(4));

		Assert.Equal([new(Second, 27)], _holds.Current(Item)!.Values);
		Assert.Equal(Start.AddHours(6), _holds.EndsAt(Item));
	}

	[Fact]
	public void The_apps_length_counts_for_a_running_hold_too()
	{
		Change(First, 25, Start);
		_time.Now = Start.AddMinutes(40);
		Assert.Null(Settle());

		_length = null;
		Assert.Null(_holds.EndsAt(Item));

		_length = TimeSpan.FromMinutes(30);
		Assert.Equal(HoldEndings.TimeUp, Settle()?.ReasonId);
	}

	[Fact]
	public void Only_setting_every_device_to_the_wish_ends_a_hold()
	{
		Change(First, 25, Start);
		Change(Second, 25, Start);
		Assert.Null(Settle());

		// The plan reaching the held value is nobody setting it.
		Assert.Null(Settle(wish: 25));

		Change(First, 21, Start.AddMinutes(1));
		Assert.Null(Settle());

		// 21.1 is the wish as this device can take it.
		Change(Second, 21, Start.AddMinutes(2));
		Assert.Equal(HoldEndings.SetToWish, Settle(wish: 21.1)?.ReasonId);

		// A device nobody touched, standing elsewhere, is not at the wish.
		Change(First, 21, Start.AddMinutes(3));
		Assert.Null(Settle(secondReports: "23"));
	}

	[Fact]
	public void A_newer_wish_ends_only_holds_begun_before_it()
	{
		Change(First, 25, Start);
		_time.Now = Start.AddMinutes(1);

		Assert.Null(Settle(endsFrom: Start));
		Assert.Equal(HoldEndings.NewerWish, Settle(endsFrom: Start.AddMinutes(1))?.ReasonId);
	}

	[Fact]
	public void A_chosen_length_is_kept_to_also_at_the_value_the_app_wishes()
	{
		Press(21, length: TimeSpan.FromHours(3));
		_time.Now = Start.AddMinutes(170);

		Assert.Null(Settle(wish: 21));
		Assert.Null(Settle(wish: 17, endsFrom: Start.AddHours(1)));
		Assert.Equal(Start.AddHours(3), _holds.EndsAt(Item));

		_time.Now = Start.AddHours(3);
		Assert.Equal(HoldEndings.TimeUp, Settle(wish: 17)?.ReasonId);
	}

	[Fact]
	public void A_device_touched_after_a_newer_wish_does_not_keep_the_older_value_of_another()
	{
		Change(First, 25, Start);
		Change(Second, 26, Start.AddMinutes(2));
		_time.Now = Start.AddMinutes(3);

		Assert.Null(Settle(endsFrom: Start.AddMinutes(1)));
		Assert.Equal([new(Second, 26)], _holds.Current(Item)!.Values);
	}

	[Fact]
	public void After_Automatic_the_old_change_begins_no_new_hold()
	{
		Change(First, 25, Start);
		_time.Now = Start.AddMinutes(1);

		Assert.True(_holds.Automatic(Item, null, true).Taken);
		Assert.Null(_holds.Current(Item));

		Assert.False(Change(First, 25, Start));
		Assert.Null(_holds.Current(Item));

		Assert.True(Change(First, 25, Start.AddMinutes(2)));
	}

	[Fact]
	public void A_press_is_refused_with_the_reason_and_the_last_one_taken_counts()
	{
		SteeringReason gate = new("window_open", () => "A window is open");

		Assert.Equal(new PressAnswer(false, gate), Press(25, gate));
		Assert.Equal("not_reporting", Press(25, reporting: false).Reason?.Id);
		Assert.Null(_holds.Current(Item));

		Press(25);
		Assert.Same(gate, _holds.Automatic(Item, gate, true).Reason);
		Press(26);

		Assert.Equal(26, _holds.Current(Item)!.Values[First]);
	}

	private bool Change(string entityId, double value, DateTimeOffset at) =>
		_holds.Changed(Item, entityId, value, at, ChangeOrigin.PhysicalDevice);

	private PressAnswer Press(double value, SteeringReason? closed = null, bool reporting = true, TimeSpan? length = null) =>
		_holds.Press(Item, new Dictionary<string, double> { [First] = value }, closed, reporting, length);

	private HoldEnd? Settle(double wish = 21, string secondReports = "21", DateTimeOffset? endsFrom = null) => _holds.Settle(
		Item,
		new(new Dictionary<string, double> { [First] = wish, [Second] = wish }, Any, "any", EndsHoldsFrom: endsFrom),
		new Dictionary<string, DeviceNow<double>>
		{
			[First] = new(new EntityState { EntityId = First, State = "21" }),
			[Second] = new(new EntityState { EntityId = Second, State = secondReports })
		});
}
