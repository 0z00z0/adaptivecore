namespace Adaptive.HomeAssistant;

/// <summary>What the registry says about one entity, and the one place a consumer reads any of it from.</summary>
/// <param name="AreaId">The entity's own room, else its device's.</param>
/// <param name="UniqueId">Unique only together with <paramref name="Platform"/> and the entity's domain.</param>
public sealed record RegistryAnswer(
	string EntityId,
	string? AreaId,
	IReadOnlyList<RegistryLabel> Labels,
	string? DeviceId,
	bool Hidden,
	string? Platform,
	string? UniqueId)
{
	public static RegistryAnswer NothingKnownAbout(string entityId) => new(entityId, null, [], null, false, null, null);
}
