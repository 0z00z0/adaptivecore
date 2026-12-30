using Microsoft.Extensions.DependencyInjection;

using NetDaemon.HassModel.Entities;

namespace Adaptive.Pages;

/// <summary>A room to choose, with the floor it is on where it has one.</summary>
public sealed record RoomOption(string Id, string Name, string? FloorId, string? FloorName);

/// <summary>What the pickers offer from the house as it stands: entities, their names and rooms, and labels.</summary>
/// <remarks>
///     An unread house gives empty lists; <c>ConnectionNotice</c> is what says why. Nothing is kept between two
///     questions, so a page that asks again gets what the house holds now.
/// </remarks>
public sealed class EntityOffers
{
	private readonly TheHouseAsItIs _house;

	public EntityOffers(TheHouseAsItIs house)
	{
		_house = house ?? throw new ArgumentNullException(nameof(house));
		Lookup = new EntityLookup(NameOf, Knows);
	}

	/// <summary>The names and the known ids, for a control showing what is already chosen.</summary>
	public EntityLookup Lookup { get; }

	/// <param name="domains">Domains without the dot: <c>light</c>, <c>input_boolean</c>.</param>
	public IReadOnlyList<EntityOption> InDomains(params string[] domains)
	{
		ArgumentNullException.ThrowIfNull(domains);

		return Offer(entityId => domains.Contains(entityId.Domain() ?? "", StringComparer.Ordinal));
	}

	/// <param name="domain">The domain without the dot.</param>
	/// <param name="deviceClasses">The device classes that qualify. None offers the whole domain.</param>
	public IReadOnlyList<EntityOption> WithDeviceClass(string domain, params string[] deviceClasses)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(domain);
		ArgumentNullException.ThrowIfNull(deviceClasses);

		return Offer(entityId =>
			string.Equals(entityId.Domain(), domain, StringComparison.Ordinal)
			&& (deviceClasses.Length == 0
				|| deviceClasses.Contains(DeviceClassOf(entityId) ?? "", StringComparer.OrdinalIgnoreCase)));
	}

	/// <summary>Every entity that gives a date or a time: the date and time helpers, and the sensors showing one.</summary>
	public IReadOnlyList<EntityOption> DatesAndTimes() =>
		Offer(entityId => entityId.Domain() switch
		{
			"input_datetime" or "time" or "datetime" => true,
			"sensor" => DeviceClassOf(entityId)?.ToLowerInvariant() is "timestamp" or "date",
			_ => false
		});

	/// <summary>Every device class in use in one domain, so a field offers what this house has.</summary>
	public IReadOnlyList<string> DeviceClassesIn(string domain) =>
		[.. EntityIds()
			.Where(entityId => string.Equals(entityId.Domain(), domain, StringComparison.Ordinal))
			.Select(DeviceClassOf)
			.OfType<string>()
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.Order(StringComparer.Ordinal)];

	/// <summary>Every room, from the lowest floor up and by name on each. Rooms on no floor come last.</summary>
	public IReadOnlyList<RoomOption> Rooms() =>
		_house.Registry is not { } registry
			? []
			: [.. registry.AreaIds()
				.Select(id => (Id: id, Name: registry.AreaNameOf(id), Floor: registry.FloorOf(id)))
				.OrderBy(room => room.Floor is null)
				.ThenBy(room => room.Floor?.Level ?? int.MaxValue)
				.ThenBy(room => room.Floor?.Name, StringComparer.CurrentCulture)
				.ThenBy(room => room.Floor?.Id, StringComparer.Ordinal)
				.ThenBy(room => room.Name, StringComparer.CurrentCulture)
				.Select(room => new RoomOption(room.Id, room.Name, room.Floor?.Id, room.Floor?.Name))];

	/// <summary>The choices of a <c>select</c> or an <c>input_select</c>, in its own order. Any other entity has none.</summary>
	public IReadOnlyList<string> ChoicesOf(string? entityId) =>
		entityId?.Domain() is "select" or "input_select" ? Read(entityId).AttrStringList("options") : [];

	/// <summary>What the entity stands on now, or <c>null</c> where that is not known.</summary>
	public string? StateOf(string? entityId) =>
		string.IsNullOrWhiteSpace(entityId) ? null : Read(entityId).AsUsableState();

	/// <summary>Every label the house has. Empty is a real answer: most houses have none.</summary>
	public IReadOnlyList<LabelOption> Labels() =>
		_house.Registry is not { } registry
			? []
			: [.. registry.KnownLabels()
				.Select(label => new LabelOption(label.Id, label.Name))
				.OrderBy(option => option.Name, StringComparer.CurrentCulture)];

	/// <summary>An entity's friendly name, or its id where Home Assistant gives none.</summary>
	public string NameOf(string entityId) =>
		string.IsNullOrWhiteSpace(entityId) ? entityId : Read(entityId).AttrString("friendly_name") ?? entityId;

	/// <summary>Whether Home Assistant knows the entity.</summary>
	public bool Knows(string? entityId) => !string.IsNullOrWhiteSpace(entityId) && Read(entityId) is not null;

	private IReadOnlyList<EntityOption> Offer(Func<string, bool> wanted)
	{
		RegistrySnapshot? registry = _house.Registry;

		// The entity model keeps the id of an entity that has been removed, without a state.
		return [.. EntityIds()
			.Where(entityId => wanted(entityId) && Knows(entityId))
			.Select(entityId => registry?.Entity(entityId)?.AreaId is { } room
				? new EntityOption(entityId, NameOf(entityId), registry.AreaNameOf(room), room)
				: new EntityOption(entityId, NameOf(entityId), null))
			.OrderBy(option => option.FriendlyName, StringComparer.CurrentCulture)];
	}

	private string? DeviceClassOf(string entityId) => Read(entityId).AttrString("device_class");

	// The connection can close between two questions, and the entity model then refuses the second.
	private IReadOnlyList<string> EntityIds()
	{
		try
		{
			return _house.Context is { } house ? [.. house.GetAllEntities().Select(entity => entity.EntityId)] : [];
		}
		catch (InvalidOperationException)
		{
			return [];
		}
	}

	private EntityState? Read(string entityId)
	{
		try
		{
			return _house.StateOf(entityId);
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}
}

public static class AdaptiveOffersExtensions
{
	/// <summary>Registers <see cref="EntityOffers"/>, beside the Home Assistant connection it reads.</summary>
	public static IServiceCollection AddAdaptiveOffers(this IServiceCollection services) =>
		services.AddScoped<EntityOffers>();
}
