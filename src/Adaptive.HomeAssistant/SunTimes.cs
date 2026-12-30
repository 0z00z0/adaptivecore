namespace Adaptive.HomeAssistant;

/// <summary>The sun's next rising and setting, both moments given in the household's zone.</summary>
/// <remarks>After sunrise the next rising is tomorrow's, so the two are not always of the same day.</remarks>
public sealed record SunTimes(DateTimeOffset NextRising, DateTimeOffset NextSetting)
{
	private const string EntityId = "sun.sun";

	/// <summary>The wall time of <see cref="NextRising"/>.</summary>
	public TimeOnly RisesAt => TimeOnly.FromDateTime(NextRising.DateTime);

	/// <summary>The wall time of <see cref="NextSetting"/>.</summary>
	public TimeOnly SetsAt => TimeOnly.FromDateTime(NextSetting.DateTime);

	internal static SunTimes? In(TheHouseAsItIs house, TimeZoneInfo zone)
	{
		EntityState? sun = house.StateOf(EntityId);

		return sun.AttrDateTimeOffset("next_rising") is { } rising && sun.AttrDateTimeOffset("next_setting") is { } setting
			? new SunTimes(TimeZoneInfo.ConvertTime(rising, zone), TimeZoneInfo.ConvertTime(setting, zone))
			: null;
	}
}
