using System.Text.Json;

namespace Adaptive.HomeAssistant;

/// <summary>An entity as the registry holds it. <paramref name="AreaId"/> is its own room, else its device's.</summary>
public sealed record RegistryEntity(
	string EntityId,
	string? UniqueId,
	string? Platform,
	string? DeviceId,
	string? AreaId,
	IReadOnlyList<string> LabelIds,
	bool Hidden);

/// <summary>A device. <paramref name="Name"/> is the person's own name for it, else the given one, else the id.</summary>
public sealed record RegistryDevice(string Id, string Name, string? AreaId, IReadOnlyList<string> LabelIds);

/// <summary>A room, which Home Assistant calls an area.</summary>
public sealed record RegistryArea(string Id, string Name, string? FloorId, IReadOnlyList<string> LabelIds);

public sealed record RegistryFloor(string Id, string Name, int? Level);

/// <summary>Home Assistant's entities, devices, rooms, floors and labels, as one reading found them. Never changes.</summary>
/// <remarks>Disabled entities are left out, and a missing name reads as the id.</remarks>
public sealed class RegistrySnapshot
{
	private readonly Dictionary<string, RegistryEntity> _entities;
	private readonly Dictionary<string, RegistryDevice> _devices;
	private readonly Dictionary<string, RegistryArea> _areas;
	private readonly Dictionary<string, RegistryFloor> _floors;
	private readonly Dictionary<string, RegistryLabel> _labels;
	private readonly ILookup<string, string> _inArea;
	private readonly ILookup<string, string> _onDevice;

	private RegistrySnapshot(
		Dictionary<string, RegistryEntity> entities,
		Dictionary<string, RegistryDevice> devices,
		Dictionary<string, RegistryArea> areas,
		Dictionary<string, RegistryFloor> floors,
		Dictionary<string, RegistryLabel> labels)
	{
		_entities = entities;
		_devices = devices;
		_areas = areas;
		_floors = floors;
		_labels = labels;
		_inArea = entities.Values.Where(entity => entity.AreaId is not null)
			.ToLookup(entity => entity.AreaId!, entity => entity.EntityId, StringComparer.Ordinal);
		_onDevice = entities.Values.Where(entity => entity.DeviceId is not null)
			.ToLookup(entity => entity.DeviceId!, entity => entity.EntityId, StringComparer.Ordinal);
	}

	public IReadOnlyCollection<RegistryEntity> Entities => _entities.Values;

	public IReadOnlyCollection<RegistryDevice> Devices => _devices.Values;

	public IReadOnlyCollection<RegistryArea> Areas => _areas.Values;

	public IReadOnlyCollection<RegistryFloor> Floors => _floors.Values;

	/// <summary>Reads Home Assistant's five lists. A row of the wrong shape is skipped, so one odd row costs nothing.</summary>
	public static RegistrySnapshot Read(JsonElement entities, JsonElement devices, JsonElement areas, JsonElement floors, JsonElement labels)
	{
		Dictionary<string, RegistryArea> rooms = Rows(areas, "area_id", (id, row) =>
			new RegistryArea(id, Text(row, "name") ?? id, Text(row, "floor_id"), LabelIdsIn(row)));

		string? Room(string? areaId) => areaId is not null && rooms.ContainsKey(areaId) ? areaId : null;

		Dictionary<string, RegistryDevice> hardware = Rows(devices, "id", (id, row) =>
			new RegistryDevice(id, Text(row, "name_by_user") ?? Text(row, "name") ?? id, Room(Text(row, "area_id")), LabelIdsIn(row)));

		return new RegistrySnapshot(
			Rows(entities, "entity_id", (id, row) =>
			{
				if (IsSet(row, "disabled_by"))
					return null;

				string? device = Text(row, "device_id");

				return new RegistryEntity(
					id,
					Text(row, "unique_id"),
					Text(row, "platform"),
					device,
					Room(Text(row, "area_id")) ?? (device is null ? null : hardware.GetValueOrDefault(device)?.AreaId),
					LabelIdsIn(row),
					IsSet(row, "hidden_by"));
			}),
			hardware,
			rooms,
			Rows(floors, "floor_id", (id, row) => new RegistryFloor(id, Text(row, "name") ?? id, Level(row))),
			Rows(labels, "label_id", (id, row) => new RegistryLabel(id, Text(row, "name") ?? id)));
	}

	/// <summary>The entity's row, or <c>null</c> where the registry has none, as for one without a unique id.</summary>
	public RegistryEntity? Entity(string entityId) => _entities.GetValueOrDefault(entityId);

	public RegistryDevice? Device(string deviceId) => _devices.GetValueOrDefault(deviceId);

	/// <summary>Every room's id.</summary>
	public IReadOnlyList<string> AreaIds() => [.. _areas.Keys];

	public bool AreaExists(string areaId) => _areas.ContainsKey(areaId);

	/// <summary>The room's name in Home Assistant, else the id.</summary>
	public string AreaNameOf(string areaId) => _areas.GetValueOrDefault(areaId)?.Name ?? areaId;

	/// <summary>The entities in the room, those counted in whose device is there. Empty for an unknown room.</summary>
	public IReadOnlyList<string> EntityIdsInArea(string areaId) => [.. _inArea[areaId]];

	public IReadOnlyList<string> EntityIdsInAreaByDomain(string areaId, string domain) =>
		[.. _inArea[areaId].Where(id => id.HasDomain(domain))];

	/// <summary>The floor the room is on. Floors are optional in Home Assistant, so <c>null</c> is an ordinary answer.</summary>
	public RegistryFloor? FloorOf(string areaId) =>
		_areas.GetValueOrDefault(areaId)?.FloorId is { } floor ? _floors.GetValueOrDefault(floor) : null;

	/// <summary>Every label the house has, whether or not anything carries it.</summary>
	public IReadOnlyList<RegistryLabel> KnownLabels() => [.. _labels.Values];

	public IReadOnlyList<RegistryLabel> LabelsOf(string entityId) => Named(Entity(entityId)?.LabelIds);

	public bool HasLabel(string entityId, string labelId) => LabelMatch.Carries(LabelsOf(entityId), labelId);

	/// <summary>The labels on the room itself, not on its entities.</summary>
	public IReadOnlyList<RegistryLabel> LabelsOfArea(string areaId) => Named(_areas.GetValueOrDefault(areaId)?.LabelIds);

	public bool AreaHasLabel(string areaId, string labelId) => LabelMatch.Carries(LabelsOfArea(areaId), labelId);

	/// <summary>The device the entity belongs to, or <c>null</c>, as for a group or a template.</summary>
	public string? DeviceOf(string entityId) => Entity(entityId)?.DeviceId;

	/// <summary>The entities on the device, empty when it is unknown.</summary>
	public IReadOnlyList<string> EntityIdsOnDevice(string deviceId) => [.. _onDevice[deviceId]];

	/// <summary>What the registry says about one entity, in one answer.</summary>
	public RegistryAnswer About(string entityId) =>
		Entity(entityId) is { } entity
			? new RegistryAnswer(entityId, entity.AreaId, LabelsOf(entityId), entity.DeviceId, entity.Hidden, entity.Platform, entity.UniqueId)
			: RegistryAnswer.NothingKnownAbout(entityId);

	/// <summary>Whether two readings hold the same, whatever order the rows came in.</summary>
	internal bool SameAs(RegistrySnapshot? other) =>
		other is not null
		&& Same(_entities, other._entities, (one, two) => one with { LabelIds = two.LabelIds } == two && one.LabelIds.SequenceEqual(two.LabelIds))
		&& Same(_devices, other._devices, (one, two) => one with { LabelIds = two.LabelIds } == two && one.LabelIds.SequenceEqual(two.LabelIds))
		&& Same(_areas, other._areas, (one, two) => one with { LabelIds = two.LabelIds } == two && one.LabelIds.SequenceEqual(two.LabelIds))
		&& Same(_floors, other._floors, (one, two) => one == two)
		&& Same(_labels, other._labels, (one, two) => one == two);

	private static bool Same<T>(Dictionary<string, T> one, Dictionary<string, T> two, Func<T, T, bool> alike) =>
		one.Count == two.Count
		&& one.All(row => two.TryGetValue(row.Key, out T? other) && alike(row.Value, other));

	private IReadOnlyList<RegistryLabel> Named(IReadOnlyList<string>? ids) =>
		ids is null ? [] : [.. ids.Select(id => _labels.GetValueOrDefault(id) ?? new RegistryLabel(id, id))];

	private static Dictionary<string, T> Rows<T>(JsonElement list, string idField, Func<string, JsonElement, T?> read)
		where T : class
	{
		Dictionary<string, T> rows = new(StringComparer.Ordinal);

		foreach (JsonElement row in list.EnumerateArray())
			if (row.ValueKind == JsonValueKind.Object && Text(row, idField) is { } id && read(id, row) is { } made)
				rows[id] = made;

		return rows;
	}

	// Some integrations give a number for a unique id, against Home Assistant's own rule.
	private static string? Text(JsonElement row, string field) =>
		!row.TryGetProperty(field, out JsonElement value) ? null
		: value.ValueKind == JsonValueKind.Number ? value.GetRawText()
		: value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text
		: null;

	private static bool IsSet(JsonElement row, string field) =>
		row.TryGetProperty(field, out JsonElement value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

	private static int? Level(JsonElement row) =>
		row.TryGetProperty("level", out JsonElement level) && level.ValueKind == JsonValueKind.Number && level.TryGetInt32(out int number)
			? number
			: null;

	// Sorted: Home Assistant keeps labels as a set, whose order means nothing.
	private static IReadOnlyList<string> LabelIdsIn(JsonElement row) =>
		row.TryGetProperty("labels", out JsonElement labels) && labels.ValueKind == JsonValueKind.Array
			? [.. labels.EnumerateArray()
				.Where(label => label.ValueKind == JsonValueKind.String)
				.Select(label => label.GetString()!)
				.Where(label => label.Length > 0)
				.Order(StringComparer.Ordinal)]
			: [];
}
