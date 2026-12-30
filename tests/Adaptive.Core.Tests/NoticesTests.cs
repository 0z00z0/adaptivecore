using System.Globalization;
using System.Text.Json;

using Adaptive.Notices;
using Adaptive.Storage;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class NoticesTests : IDisposable
{
	private const string Prefix = "adaptive_example_";

	private readonly TemporaryFolder _folder = new();
	private readonly FixedTime _time = new(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));
	private readonly List<(string Action, IReadOnlyDictionary<string, object?> Fields)> _house = [];
	private readonly List<IReadOnlyDictionary<string, object?>> _phone = [];

	private string? _language = "en-GB";
	private bool _taken = true;

	public void Dispose() => _folder.Dispose();

	[Fact]
	public async Task The_id_stays_the_same_whatever_the_language_and_the_title()
	{
		HouseNotices notices = House();

		await notices.ShowAsync("low", "room-1", () => "Low", () => "", default);
		_language = "nb";
		await notices.ShowAsync("low", "room-1", () => "Lavt", () => "", default);
		await notices.RemoveAsync("low", "room-1", default);
		await notices.ShowAsync("low", null, () => "Low", () => "", default);

		Assert.Equal(
			["adaptive_example_low_room-1", "adaptive_example_low_room-1", "adaptive_example_low_room-1", "adaptive_example_low_house"],
			_house.Select(call => call.Fields["notification_id"]));
		Assert.Equal(["create", "create", "dismiss", "create"], _house.Select(call => call.Action));
	}

	[Theory]
	[InlineData("nb", "21,5 nb-NO")]
	[InlineData("en", "21.5 en-GB")]
	[InlineData("de", "21.5 en-GB")]
	[InlineData(null, "21.5 en-GB")]
	public async Task Words_and_numbers_are_in_the_houses_language(string? house, string expected)
	{
		_language = house;

		await House().ShowAsync("low", null, () => "", () => $"{21.5} {CultureInfo.CurrentUICulture.Name}", default);

		Assert.Equal(expected, _house[0].Fields["message"]);
	}

	[Fact]
	public async Task One_notice_lists_every_fault_and_encodes_the_texts()
	{
		using StandingFaults faults = Faults();

		await Report(faults, ("a", "Room <A>"), ("b", "Room B"));

		Assert.Equal("Broken &amp; standing\n\n<ul><li>Room &lt;A&gt;</li><li>Room B</li></ul>", Assert.Single(_house).Fields["message"]);
	}

	[Fact]
	public async Task A_fault_is_told_when_new_changed_or_back_and_otherwise_not()
	{
		using StandingFaults faults = Faults();

		await Report(faults, ("a", "one"));
		await Report(faults, ("a", "one"));
		Assert.Equal(["create"], Actions());

		await Report(faults, ("a", "two"));
		Assert.Equal(["create", "create"], Actions());

		await Report(faults, ("a", "two"), ("b", "one"));
		Assert.Equal(3, _house.Count);

		await Report(faults, ("a", "two"));
		Assert.Equal(3, _house.Count);

		await Report(faults, ("a", "two"), ("b", "one"));
		Assert.Equal(["create", "create", "create", "create"], Actions());
	}

	[Fact]
	public async Task The_notice_is_removed_when_none_stands_and_a_fault_that_comes_back_is_told()
	{
		using StandingFaults faults = Faults();

		await Report(faults, ("a", "one"));
		_taken = false;
		Assert.False(await Report(faults));
		_taken = true;
		await Report(faults);
		await Report(faults);
		await Report(faults, ("a", "one"));

		Assert.Equal(["create", "dismiss", "dismiss", "create"], Actions());
	}

	[Fact]
	public async Task What_has_been_told_is_remembered_over_a_start_whatever_the_houses_language()
	{
		_language = "nb";
		using (StandingFaults before = Faults())
			await Report(before, ("a", "one"));

		_language = null;
		using StandingFaults after = Faults();
		Assert.True(await Report(after, ("a", "one")));

		Assert.Single(_house);
	}

	[Fact]
	public async Task A_refused_notice_is_tried_again()
	{
		using StandingFaults faults = Faults();

		_taken = false;
		Assert.False(await Report(faults, ("a", "one")));
		_taken = true;
		Assert.True(await Report(faults, ("a", "one")));
		await Report(faults, ("a", "one"));

		Assert.Equal(["create", "create"], Actions());
	}

	[Fact]
	public async Task A_buttons_value_comes_back_whole()
	{
		using PhoneNotices phones = Phones(Prefix);
		List<PhoneAnswer> answers = [];
		phones.Answered += _ => throw new InvalidOperationException("A failing receiver.");
		phones.Answered += answer =>
		{
			answers.Add(answer);
			return Task.CompletedTask;
		};

		await phones.ShowAsync("phone-1", "which", "q|1", () => "Which", () => "", [new(() => "A", "a|b æ%7C"), new(() => "None", "")], default);
		await phones.ShowAsync("phone-1", "which", null, () => "Which", () => "", [new(() => "A", "a")], default);

		foreach (string action in _phone.SelectMany(ActionsIn))
			phones.Heard(Pressed(action));

		Assert.Equal([new("which", "q|1", "a|b æ%7C"), new("which", "q|1", ""), new("which", null, "a")], answers);
	}

	[Fact]
	public async Task Another_apps_button_and_a_malformed_answer_are_ignored()
	{
		using PhoneNotices phones = Phones(Prefix);
		using PhoneNotices others = Phones(Prefix + "two_");
		int answers = 0;
		phones.Answered += _ =>
		{
			answers++;
			return Task.CompletedTask;
		};

		await others.ShowAsync("phone-1", "which", null, () => "", () => "", [new(() => "A", "a")], default);

		phones.Heard(Pressed(ActionsIn(_phone[0]).Single()));
		phones.Heard(Pressed(Prefix));
		phones.Heard(Pressed(Prefix + "|which|a"));
		phones.Heard(JsonSerializer.SerializeToElement(new { action = 1 }));
		phones.Heard(null);
		Assert.Equal(0, answers);

		phones.Heard(Pressed(Prefix + "|which||a"));
		Assert.Equal(1, answers);
	}

	[Fact]
	public async Task A_phone_notice_is_replaced_and_removed_under_one_tag()
	{
		using PhoneNotices phones = Phones(Prefix);

		await phones.ShowAsync("phone-1", "low", "device-1", () => "Low", () => "Text", [], default);
		await phones.RemoveAsync("phone-1", "low", "device-1", default);

		Assert.Equal(["Text", "clear_notification"], _phone.Select(step => step["message"]));
		Assert.All(_phone, step => Assert.Equal("phone-1", step["device_id"]));
		Assert.All(_phone, step => Assert.Equal(
			"adaptive_example_low_device-1", ((IReadOnlyDictionary<string, object?>)step["data"]!)["tag"]));
	}

	private IEnumerable<string> Actions() => _house.Select(call => call.Action);

	private NoticeLanguage Language() =>
		new(() => _language, [CultureInfo.GetCultureInfo("en-GB"), CultureInfo.GetCultureInfo("nb-NO")]);

	private HouseNotices House() => new(Prefix, Language(), (action, fields, _) =>
	{
		_house.Add((action, fields));
		return Task.FromResult(_taken);
	});

	private PhoneNotices Phones(string prefix) => new(prefix, Language(), (step, _) =>
	{
		_phone.Add(step);
		return Task.FromResult(_taken);
	}, NullLogger<PhoneNotices>.Instance);

	private StandingFaults Faults() => new(
		House(),
		Language(),
		new StateStoreRegistry(_folder.File("example.json"), NullLogger<StateStoreRegistry>.Instance),
		_time,
		NullLogger<StandingFaults>.Instance);

	// The number makes the text differ between the languages.
	private static Task<bool> Report(StandingFaults faults, params (string Id, string Text)[] standing) =>
		faults.ReportAsync(
			"setup",
			() => "Setup",
			() => "Broken & standing",
			standing.Select(fault => new StandingFault(fault.Id, () => fault.Text == "one" ? $"one {21.5}" : fault.Text)),
			default);

	private static IEnumerable<string> ActionsIn(IReadOnlyDictionary<string, object?> step) =>
		((Dictionary<string, string>[])((IReadOnlyDictionary<string, object?>)step["data"]!)["actions"]!).Select(button => button["action"]);

	private static JsonElement Pressed(string action) => JsonSerializer.SerializeToElement(new { action });
}
