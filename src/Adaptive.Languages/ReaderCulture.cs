using System.Globalization;

namespace Adaptive.Languages;

/// <summary>The language a page was opened in, put back around a redraw that an event on another thread asked for.</summary>
/// <remarks>A culture follows the thread, and a background thread has the process's own. Make it as a field of the component.</remarks>
public sealed class ReaderCulture
{
	private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
	private readonly CultureInfo _shown = CultureInfo.CurrentUICulture;

	/// <summary>Runs <paramref name="draw"/>, usually <c>StateHasChanged</c>, in the reader's language.</summary>
	public void Run(Action draw)
	{
		ArgumentNullException.ThrowIfNull(draw);

		CultureInfo culture = CultureInfo.CurrentCulture, shown = CultureInfo.CurrentUICulture;

		try
		{
			(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (_culture, _shown);
			draw();
		}
		finally
		{
			(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, shown);
		}
	}
}
