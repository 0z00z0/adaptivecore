using NetDaemon.HassModel;

namespace Adaptive.HomeAssistant;

/// <summary>The house as NetDaemon's entity model holds it, and the one place the app reads a state from.</summary>
public sealed class TheHouseAsItIs
{
	private readonly Func<string, bool> _watches;

	private volatile Up? _up;

	/// <param name="watches">Which entities the app reads. Asked per entity and per change, so it has to be cheap.</param>
	public TheHouseAsItIs(Func<string, bool> watches) =>
		_watches = watches ?? throw new ArgumentNullException(nameof(watches));

	/// <summary>Whether the app reads this entity, and so whether a change to it is reported.</summary>
	public bool Watches(string entityId) => _watches(entityId);

	/// <summary>Whether the model's caches are filled, so a read answers the house rather than nothing.</summary>
	public bool IsUp => _up is not null;

	/// <summary>Every entity the app watches, as the model's cache holds it this moment.</summary>
	public IReadOnlyList<EntityState> Reads()
	{
		if (_up is not { } up)
			return [];

		return [.. up.House.GetAllEntities()
			.Where(entity => _watches(entity.EntityId))
			.Select(entity => entity.EntityState)
			.OfType<EntityState>()];
	}

	/// <summary>One entity's state, or <c>null</c> where the house has none.</summary>
	public EntityState? StateOf(string entityId) => _up?.House.GetState(entityId);

	/// <summary>The model's own reading of the house, or <c>null</c> while the caches are not filled.</summary>
	public IHaContext? Context => _up?.House;

	/// <summary>The registries as last read, or <c>null</c> while the house is not read. Ask again each time.</summary>
	public RegistrySnapshot? Registry => _up?.Registry.Current;

	/// <summary>What the registry says about one entity: its Area, its labels, its device and whether it is hidden.</summary>
	public RegistryAnswer About(string entityId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(entityId);

		return Registry?.About(entityId) ?? RegistryAnswer.NothingKnownAbout(entityId);
	}

	/// <summary>The sun's next rising and setting, or <c>null</c> where the house has no sun.</summary>
	/// <param name="household">The household's zone, as <c>AddAdaptiveApp</c> registers it.</param>
	public SunTimes? Sun(TimeZoneInfo household)
	{
		ArgumentNullException.ThrowIfNull(household);

		return SunTimes.In(this, household);
	}

	/// <summary>Every entity the house holds in one domain, which is what the settings page offers from.</summary>
	public IReadOnlyList<string> EntityIdsInDomain(string domain) =>
		_up is { } up ? up.House.EntityIdsInDomain(domain) : [];

	/// <summary>The model's caches are filled and the registries are readable.</summary>
	public void CameUp(IHaContext house, HouseRegistry registry) => _up = new Up(house, registry);

	/// <summary>The connection the caches were filled over has gone, so nothing may be read until the next one.</summary>
	public void HasGone() => _up = null;

	private sealed record Up(IHaContext House, HouseRegistry Registry);
}
