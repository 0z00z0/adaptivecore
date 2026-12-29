namespace Adaptive.HomeAssistant;

/// <summary>Who caused an entity to change. <c>Self</c> is the value the app had just set.</summary>
public enum ChangeOrigin
{
	Self,

	PhysicalDevice,

	HaUser,

	/// <summary>Another automation or another app.</summary>
	Automation,

	Unknown
}
