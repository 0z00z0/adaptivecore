namespace Adaptive.Controls;

/// <summary>The smallest steps a <see cref="PresetSlider"/> can be moved by, between its stops.</summary>
/// <param name="Size">How much one step is, in the slider's own unit; above nought.</param>
/// <param name="Text">What a step is called, given how many steps it lies above nought.</param>
public sealed record FineStep(double Size, Func<int, string> Text)
{
	/// <summary>The step nearest a value, a half going away from nought.</summary>
	internal int At(double value) =>
		double.IsFinite(value) ? (int)Math.Round(Steps(value), MidpointRounding.AwayFromZero) : 0;

	internal int FirstFrom(double lowest) => (int)Math.Ceiling(Steps(lowest));

	internal int LastTo(double highest) => (int)Math.Floor(Steps(highest));

	internal double ValueAt(int step) => Math.Round(step * Size, 9);

	// A size such as 100/255 is not exact, and an unrounded half would land on either side.
	private double Steps(double value) => Math.Round(value / Size, 6);
}
