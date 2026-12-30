namespace Adaptive.Controls;

/// <summary>The number a person has asked for, held while the page is still handling a report of it.</summary>
/// <remarks>The next press counts from it, so fast presses against a slow page are not lost.</remarks>
public sealed class HeldNumber
{
	private int _underWay;

	/// <summary>Whether the page is still handling at least one report.</summary>
	public bool IsHeld => _underWay > 0;

	/// <summary>The number asked for last, or <c>null</c> for the default. Counts only while <see cref="IsHeld"/>.</summary>
	public double? Asked { get; private set; }

	/// <summary>The number to draw and to count from: the one asked for while it is held, otherwise the page's.</summary>
	public double Shown(double page) => IsHeld && Asked is { } asked ? asked : page;

	/// <summary>Reports a number at once, also while earlier reports are being handled.</summary>
	public async Task Ask(double? number, Func<Task> report)
	{
		ArgumentNullException.ThrowIfNull(report);

		Asked = number;
		_underWay++;

		try
		{
			await report();

			// Drawn once as asked for. Without that, a page that refuses at once leaves nothing to redraw, and the
			// browser keeps what the person dragged or typed.
			await Task.Yield();
		}
		finally
		{
			_underWay--;
		}
	}
}
