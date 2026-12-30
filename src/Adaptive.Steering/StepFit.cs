namespace Adaptive.Steering;

/// <summary>Brings a value to what a device can take. An app's <see cref="DeviceKind{T}.Fit"/> uses these.</summary>
public static class StepFit
{
	/// <summary>
	/// The nearest whole step, a half upwards, kept within the lowest and the highest. What is missing is not applied.
	/// </summary>
	public static double Number(double value, double? step, double? lowest, double? highest)
	{
		// Decimal, since 0.35 divided by 0.1 falls short of a half in binary.
		if (step is > 0 && double.IsFinite(step.Value) && double.IsFinite(value))
			value = (double)(Math.Floor(((decimal)value / (decimal)step.Value) + 0.5m) * (decimal)step.Value);

		if (highest is { } most)
			value = Math.Min(value, most);

		if (lowest is { } least)
			value = Math.Max(value, least);

		return value;
	}

	/// <summary>
	/// Whether the device's own list in <paramref name="attribute"/>, such as <c>hvac_modes</c>, has
	/// <paramref name="option"/>. A device with no such list, or an empty one, counts as supporting it.
	/// </summary>
	public static bool Supports(EntityState state, string attribute, string option)
	{
		IReadOnlyList<string> offered = state.AttrStringList(attribute);

		return offered.Count == 0 || offered.Contains(option, StringComparer.OrdinalIgnoreCase);
	}
}
