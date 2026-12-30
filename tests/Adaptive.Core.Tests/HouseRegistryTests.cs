using System.Text.Json;

using Adaptive.HomeAssistant;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class HouseRegistryTests
{
	private const string Entities = "config/entity_registry/list";
	private const string Areas = "config/area_registry/list";

	private readonly FixedTime _time = new(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));
	private readonly Dictionary<string, string?> _answers = new(StringComparer.Ordinal)
	{
		[Entities] = """
			[
				{ "entity_id": "light.example_1", "unique_id": "one", "platform": "made_up", "device_id": "device_1", "labels": ["label_b", "label_a"] },
				{ "entity_id": "light.example_2", "device_id": "device_1", "area_id": "room_b", "hidden_by": "user" },
				{ "entity_id": "light.example_3", "device_id": "device_1", "disabled_by": "user" },
				{ "platform": "without an id" },
				"not a row"
			]
			""",
		["config/device_registry/list"] = """[{ "id": "device_1", "name": "Given", "name_by_user": "Chosen", "area_id": "room_a" }]""",
		[Areas] = """[{ "area_id": "room_a", "name": "Room A", "floor_id": "floor_1" }, { "area_id": "room_b", "name": null }]""",
		["config/floor_registry/list"] = """[{ "floor_id": "floor_1", "name": "Floor 1", "level": 1 }]""",
		["config/label_registry/list"] = """[{ "label_id": "label_a", "name": "Label A" }]"""
	};

	private readonly HouseRegistry _registry;
	private int _readings;
	private int _told;
	private Action? _whileAsked;

	public HouseRegistryTests() => _registry = new HouseRegistry(
		(command, _) =>
		{
			if (command == Entities)
			{
				_readings++;
				_whileAsked?.Invoke();
			}

			return Task.FromResult(_answers[command] is { } json ? JsonDocument.Parse(json).RootElement : (JsonElement?)null);
		},
		() => _told++,
		_time,
		NullLogger<HouseRegistry>.Instance);

	[Fact]
	public async Task An_entity_is_in_its_devices_room_unless_it_has_its_own()
	{
		RegistrySnapshot house = await ReadAsync();

		Assert.Equal(["light.example_1"], house.EntityIdsInArea("room_a"));
		Assert.Equal(["light.example_2"], house.EntityIdsInArea("room_b"));
		Assert.Equal(["light.example_1", "light.example_2"], house.EntityIdsOnDevice("device_1"));
		Assert.Equal("Chosen", house.Device("device_1")!.Name);
		Assert.Equal("Room A", house.AreaNameOf("room_a"));
		Assert.Equal("room_b", house.AreaNameOf("room_b"));
		Assert.Equal(1, house.FloorOf("room_a")!.Level);
		Assert.Null(house.FloorOf("room_b"));
	}

	[Fact]
	public async Task A_hidden_entity_says_so_and_a_disabled_one_is_left_out()
	{
		RegistrySnapshot house = await ReadAsync();

		Assert.True(house.About("light.example_2").Hidden);
		Assert.False(house.About("light.example_1").Hidden);
		Assert.Equal("one", house.About("light.example_1").UniqueId);
		Assert.Equal([new RegistryLabel("label_a", "Label A"), new RegistryLabel("label_b", "label_b")], house.LabelsOf("light.example_1"));
		Assert.Null(house.Entity("light.example_3"));
		Assert.Equal(2, house.Entities.Count);
	}

	[Fact]
	public async Task A_burst_of_changes_gives_one_reading()
	{
		await ReadAsync();
		await PassAsync(TimeSpan.FromMinutes(1));

		for (int change = 0; change < 10; change++)
		{
			_registry.Heard("entity_registry_updated");
			await PassAsync(TimeSpan.FromMilliseconds(100));
		}

		await PassAsync(TimeSpan.FromSeconds(1.8));
		Assert.Equal(1, _readings);

		await PassAsync(TimeSpan.FromMinutes(5));
		Assert.Equal(2, _readings);

		_registry.Heard("state_changed");
		await PassAsync(TimeSpan.FromMinutes(1));
		Assert.Equal(2, _readings);
	}

	[Fact]
	public async Task Changes_that_never_pause_give_one_reading_each_thirty_seconds()
	{
		await ReadAsync();

		List<TimeSpan> between = [];
		DateTimeOffset last = _time.Now;

		for (int tenth = 0; tenth < 1200; tenth++)
		{
			int before = _readings;
			_registry.Heard("device_registry_updated");
			await PassAsync(TimeSpan.FromMilliseconds(100));

			if (_readings == before)
				continue;

			between.Add(_time.Now - last);
			last = _time.Now;
		}

		Assert.InRange(between.Count, 3, 4);
		Assert.All(between, wait => Assert.InRange(wait.TotalSeconds, 30, 31));
	}

	[Fact]
	public async Task A_change_during_a_reading_gives_one_more()
	{
		_whileAsked = () =>
		{
			_whileAsked = null;
			_registry.Heard("area_registry_updated");
		};

		await ReadAsync();
		await PassAsync(TimeSpan.FromSeconds(29));
		Assert.Equal(1, _readings);

		await PassAsync(TimeSpan.FromMinutes(5));
		Assert.Equal(2, _readings);
	}

	[Fact]
	public async Task One_failed_list_changes_nothing_and_is_tried_again()
	{
		RegistrySnapshot before = await ReadAsync();
		string rooms = _answers[Areas]!;
		_answers[Areas] = null;
		_answers[Entities] = "[]";

		Assert.False(await _registry.ReadNowAsync());
		Assert.Same(before, _registry.Current);
		Assert.Equal(1, _told);

		_answers[Areas] = rooms;
		await PassAsync(TimeSpan.FromSeconds(29));
		Assert.Same(before, _registry.Current);

		await PassAsync(TimeSpan.FromSeconds(1));
		Assert.Empty(_registry.Current!.Entities);
		Assert.Equal(2, _told);
	}

	[Fact]
	public async Task Only_a_picture_that_differs_is_told()
	{
		await ReadAsync();
		_answers[Entities] = _answers[Entities]!.Replace("""["label_b", "label_a"]""", """["label_a", "label_b"]""", StringComparison.Ordinal);

		await ReadAsync();
		Assert.Equal(1, _told);

		_answers[Areas] = _answers[Areas]!.Replace("Room A", "Room C", StringComparison.Ordinal);

		await ReadAsync();
		Assert.Equal(2, _told);
	}

	private async Task<RegistrySnapshot> ReadAsync()
	{
		Assert.True(await _registry.ReadNowAsync());

		return _registry.Current!;
	}

	// As the entity model's own loop does it: a look each tenth of a second.
	private async Task PassAsync(TimeSpan time)
	{
		for (DateTimeOffset end = _time.Now + time; _time.Now < end;)
		{
			_time.Now += TimeSpan.FromMilliseconds(100);
			await _registry.ReadWhenDueAsync(CancellationToken.None);
		}
	}
}
