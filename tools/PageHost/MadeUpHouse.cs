using Adaptive.Controls;
using Adaptive.Pages;

namespace PageHost;

/// <summary>Rooms, entities and labels no house has.</summary>
public static class MadeUpHouse
{
	public static readonly IReadOnlyList<PickOption> Lights =
	[
		new("light.example_1", "Lamp 1", "room_a", "Room A"),
		new("light.example_2", "Lamp 2", "room_a", "Room A"),
		new("light.example_3", "Lamp 3", "room_b", "Room B"),
		new("light.example_4", "Lamp 4")
	];

	public static readonly IReadOnlyList<PickOption> Switches = [new("switch.example_1", "Plug 1", "room_b", "Room B")];

	/// <summary>As many entities as a large house has, in 40 rooms.</summary>
	public static readonly IReadOnlyList<PickOption> Many =
	[
		.. Enumerable.Range(0, 1000).Select(at =>
			new PickOption($"sensor.example_{at + 1}", $"Sensor {at + 1}", $"room_{at / 25 + 1}", $"Room {at / 25 + 1}"))
	];

	public static readonly IReadOnlyList<PickOption> Labels = [new("example_1", "Label 1"), new("example_2", "Label 2")];

	/// <summary>In the order <c>EntityOffers.Rooms()</c> gives them.</summary>
	public static readonly IReadOnlyList<RoomOption> Rooms =
	[
		new("room_c", "Room C", "floor_1", "Floor 1"),
		new("room_a", "Room A", "floor_2", "Floor 2"),
		new("room_b", "Room B", "floor_2", "Floor 2"),
		new("room_d", "Room D", null, null)
	];

	/// <summary>As <c>EntityOffers.RoomsToPick()</c> gives them, with a note of the app's own.</summary>
	public static readonly IReadOnlyList<PickOption> RoomsToPick =
	[
		.. Rooms.Select(room => new PickOption(room.Id, room.Name, room.FloorId, room.FloorName, room.Id == "room_b" ? "Note 1" : null))
	];

	public static readonly PickLookup Lookup = new(
		id => Lights.Concat(Switches).FirstOrDefault(option => option.Id == id)?.Name ?? id,
		id => Lights.Concat(Switches).Any(option => option.Id == id));
}
