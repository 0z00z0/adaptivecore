using Adaptive.Controls;
using Adaptive.Pages;

namespace PageHost;

/// <summary>Rooms, entities and labels no house has.</summary>
public static class MadeUpHouse
{
	public static readonly IReadOnlyList<EntityOption> Lights =
	[
		new("light.example_1", "Lamp 1", "Room A", "room_a"),
		new("light.example_2", "Lamp 2", "Room A", "room_a"),
		new("light.example_3", "Lamp 3", "Room B", "room_b"),
		new("light.example_4", "Lamp 4", null)
	];

	public static readonly IReadOnlyList<EntityOption> Switches = [new("switch.example_1", "Plug 1", "Room B", "room_b")];

	public static readonly IReadOnlyList<LabelOption> Labels = [new("example_1", "Label 1"), new("example_2", "Label 2")];

	/// <summary>In the order <c>EntityOffers.Rooms()</c> gives them.</summary>
	public static readonly IReadOnlyList<RoomOption> Rooms =
	[
		new("room_c", "Room C", "floor_1", "Floor 1"),
		new("room_a", "Room A", "floor_2", "Floor 2"),
		new("room_b", "Room B", "floor_2", "Floor 2"),
		new("room_d", "Room D", null, null)
	];

	public static readonly EntityLookup Lookup = new(
		id => Lights.Concat(Switches).FirstOrDefault(option => option.EntityId == id)?.FriendlyName ?? id,
		id => Lights.Concat(Switches).Any(option => option.EntityId == id));
}
