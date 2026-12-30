using System.Text.Json.Serialization;

namespace Adaptive.Steering;

/// <summary>Which way a learnt number errs: the side where being wrong costs least.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SafeDirection>))]
public enum SafeDirection
{
	Lower,
	Higher
}

/// <summary>A number worked out from measurements, moving at once towards its safe side and slowly away from it.</summary>
// The property names are those of files already saved.
public sealed record LearntNumber
{
	/// <summary>How many measurements in a row move the number away from its safe side.</summary>
	public const int DefaultAgreements = 5;

	public required double StartingValue { get; init; }

	public required SafeDirection Safe { get; init; }

	public double? Ceiling { get; init; }

	public double? Floor { get; init; }

	public double SystemValue { get; init; }

	public double? ValueSetByAPerson { get; init; }

	public int MeasurementCount { get; init; }

	public int AgreementsSoFar { get; init; }

	public DateTimeOffset? LastChangedAt { get; init; }

	public double Value => ValueSetByAPerson ?? SystemValue;

	public bool Measured => MeasurementCount > 0;

	public bool LockedByAPerson => ValueSetByAPerson.HasValue;

	public static LearntNumber Starting(double startingValue, SafeDirection safe, double? ceiling = null, double? floor = null) =>
		new()
		{
			StartingValue = startingValue,
			Safe = safe,
			Ceiling = ceiling,
			Floor = floor,
			SystemValue = startingValue
		};

	/// <summary>One step of an even average, for a number whose single measurements vary: smooth first, then observe.</summary>
	/// <param name="known">The average so far; <c>null</c> before the first measurement.</param>
	/// <param name="share">How much of the difference to the measurement is taken.</param>
	public static double Smoothed(double? known, double measurement, double share) =>
		known is { } average ? average + share * (measurement - average) : measurement;

	/// <summary>Takes a measurement. Measuring goes on beneath a value set manually.</summary>
	public LearntNumber Observe(double measurement, DateTimeOffset at, int agreements = DefaultAgreements)
	{
		double wanted = WithinBounds(measurement);
		LearntNumber counted = this with { MeasurementCount = MeasurementCount + 1 };

		if (wanted == SystemValue)
			return counted with { AgreementsSoFar = 0 };

		bool towardsSafe = Safe == SafeDirection.Lower ? wanted < SystemValue : wanted > SystemValue;

		return towardsSafe || AgreementsSoFar + 1 >= agreements
			? counted with { SystemValue = wanted, AgreementsSoFar = 0, LastChangedAt = at }
			: counted with { AgreementsSoFar = AgreementsSoFar + 1 };
	}

	/// <summary>The value counts until it is cleared.</summary>
	public LearntNumber SetManually(double value, DateTimeOffset at) =>
		this with { ValueSetByAPerson = WithinBounds(value), LastChangedAt = at };

	public LearntNumber ClearSetValue() => this with { ValueSetByAPerson = null };

	/// <summary>Drops the measurements and what was learnt from them. A value set manually stays.</summary>
	public LearntNumber Reset(DateTimeOffset at) =>
		this with { SystemValue = StartingValue, MeasurementCount = 0, AgreementsSoFar = 0, LastChangedAt = at };

	/// <summary>The same number held inside another's bounds, since a saved one carries the bounds it was saved with.</summary>
	public LearntNumber BoundedAs(LearntNumber bounds)
	{
		ArgumentNullException.ThrowIfNull(bounds);

		return this with
		{
			Ceiling = bounds.Ceiling,
			Floor = bounds.Floor,
			SystemValue = bounds.WithinBounds(SystemValue),
			ValueSetByAPerson = ValueSetByAPerson is { } set ? bounds.WithinBounds(set) : null
		};
	}

	private double WithinBounds(double value)
	{
		if (Ceiling is { } ceiling)
			value = Math.Min(value, ceiling);

		return Floor is { } floor ? Math.Max(value, floor) : value;
	}
}
