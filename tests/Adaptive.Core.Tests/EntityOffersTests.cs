using System.Reflection;
using System.Text.Json;

using Adaptive.Controls;
using Adaptive.HomeAssistant;
using Adaptive.Pages;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;

using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class EntityOffersTests : IDisposable
{
	private readonly Dictionary<string, string> _registries = new(StringComparer.Ordinal)
	{
		["config/entity_registry/list"] = """
			[
				{ "entity_id": "light.example_1", "area_id": "room_a" },
				{ "entity_id": "input_datetime.example", "area_id": "room_d" },
				{ "entity_id": "datetime.example", "area_id": "room_a" }
			]
			""",
		["config/device_registry/list"] = "[]",
		["config/area_registry/list"] = """
			[
				{ "area_id": "room_e", "name": "Room E" },
				{ "area_id": "room_d", "name": "Room D", "floor_id": "floor_up" },
				{ "area_id": "room_c", "name": "Room C", "floor_id": "floor_down" },
				{ "area_id": "room_a", "name": "Room A", "floor_id": "floor_up" }
			]
			""",
		["config/floor_registry/list"] = """
			[{ "floor_id": "floor_up", "name": "A floor", "level": 1 }, { "floor_id": "floor_down", "name": "B floor", "level": 0 }]
			""",
		["config/label_registry/list"] = "[]"
	};

	private readonly ServiceProvider _services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
	private readonly TheHouseAsItIs _house = new(_ => true);
	private readonly HouseRegistry _registry;
	private readonly EntityOffers _offers;

	public EntityOffersTests()
	{
		_registry = new HouseRegistry(
			(command, _) => Task.FromResult<JsonElement?>(JsonDocument.Parse(_registries[command]).RootElement),
			() => { },
			TimeProvider.System,
			NullLogger<HouseRegistry>.Instance);
		_offers = new EntityOffers(_house, Words);
	}

	private IStringLocalizer<PagesStrings> Words => _services.GetRequiredService<IStringLocalizer<PagesStrings>>();

	public void Dispose() => _services.Dispose();

	[Fact]
	public async Task A_room_renamed_while_a_page_is_open_is_offered_by_its_new_name()
	{
		await OpenAsync();
		Assert.Equal("Room A", Assert.Single(_offers.InDomains("light")).GroupName);

		_registries["config/area_registry/list"] = """[{ "area_id": "room_a", "name": "Room B" }]""";
		await _registry.ReadNowAsync();

		Assert.Equal("Room B", Assert.Single(_offers.InDomains("light")).GroupName);
		Assert.Equal("Room B", Assert.Single(_offers.Rooms()).Name);
	}

	[Fact]
	public async Task Rooms_come_by_floor_level_and_then_name_with_those_on_no_floor_last()
	{
		Assert.Empty(_offers.Rooms());

		await OpenAsync();

		Assert.Equal(["room_c", "room_a", "room_d", "room_e"], _offers.Rooms().Select(room => room.Id));
		Assert.Equal(new RoomOption("room_c", "Room C", "floor_down", "B floor"), _offers.Rooms()[0]);
		Assert.Equal(
			[
				new PickOption("room_c", "Room C", "floor_down", "B floor"),
				new PickOption("room_a", "Room A", "floor_up", "A floor"),
				new PickOption("room_d", "Room D", "floor_up", "A floor"),
				new PickOption("room_e", "Room E")
			],
			_offers.RoomsToPick());
	}

	[Fact]
	public async Task Entities_come_by_room_name_and_then_name_with_those_in_no_room_last()
	{
		await OpenAsync();

		Assert.Equal(
			["datetime.example", "light.example_1", "input_datetime.example", "input_select.example", "time.example"],
			_offers.InDomains("time", "light", "input_select", "input_datetime", "datetime").Select(option => option.Id));
	}

	[Fact]
	public async Task An_empty_list_is_explained_by_the_app_unless_home_assistant_has_not_answered()
	{
		Assert.Equal(Words["NothingWhileWaiting"], _offers.EmptyNote("Made in Home Assistant"));
		Assert.False(Words["NothingWhileWaiting"].ResourceNotFound);
		Assert.True(_offers.Lookup.Knows("light.removed"));

		await OpenAsync();

		Assert.Equal("Made in Home Assistant", _offers.EmptyNote("Made in Home Assistant"));
		Assert.False(_offers.Lookup.Knows("light.removed"));

		_house.HasGone();

		Assert.True(_offers.Lookup.Knows("light.removed"));
	}

	[Fact]
	public async Task A_select_offers_its_choices_and_an_entity_its_present_state()
	{
		await OpenAsync();

		Assert.Equal(["Home", "Away"], _offers.ChoicesOf("input_select.example"));
		Assert.Empty(_offers.ChoicesOf("light.example_1"));
		Assert.Equal("Away", _offers.StateOf("input_select.example"));
		Assert.Null(_offers.StateOf("sensor.example_moment"));
		Assert.Null(_offers.StateOf("light.example_none"));
	}

	[Fact]
	public async Task Only_what_gives_a_date_or_a_time_is_offered_as_one()
	{
		await OpenAsync();

		Assert.Equal(
			["datetime.example", "input_datetime.example", "sensor.example_day", "sensor.example_moment", "time.example"],
			_offers.DatesAndTimes().Select(option => option.Id).Order(StringComparer.Ordinal));
	}

	private async Task OpenAsync()
	{
		Assert.True(await _registry.ReadNowAsync());
		_house.CameUp(DispatchProxy.Create<IHaContext, House>(), _registry);
	}

	public class House : DispatchProxy
	{
		private static readonly Dictionary<string, EntityState> States = new[]
		{
			State("light.example_1", "on", """{ "options": ["not", "choices"] }"""),
			State("input_select.example", "Away", """{ "options": ["Home", "Away"] }"""),
			State("input_datetime.example", "07:00:00", "{}"),
			State("time.example", "07:00:00", "{}"),
			State("datetime.example", "2026-03-10T07:00:00+00:00", "{}"),
			State("sensor.example_moment", "unknown", """{ "device_class": "timestamp" }"""),
			State("sensor.example_day", "2026-03-10", """{ "device_class": "date" }"""),
			State("sensor.example_power", "12", """{ "device_class": "power" }""")
		}.ToDictionary(state => state.EntityId, StringComparer.Ordinal);

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
			targetMethod!.Name switch
			{
				nameof(IHaContext.GetAllEntities) =>
					(IReadOnlyList<Entity>)[.. States.Keys.Select(id => new Entity((IHaContext)(object)this, id))],
				nameof(IHaContext.GetState) => States.GetValueOrDefault((string)args![0]!),
				_ => null
			};

		private static EntityState State(string id, string state, string attributes) => new()
		{
			EntityId = id,
			State = state,
			AttributesJson = JsonDocument.Parse(attributes).RootElement
		};
	}
}
