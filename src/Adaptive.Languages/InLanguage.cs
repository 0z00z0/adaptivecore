using System.Globalization;

namespace Adaptive.Languages;

/// <summary>Runs a piece of work in another language, and puts the thread's own back even when the work fails.</summary>
/// <remarks>For work that does not wait: the languages are put back when the call returns.</remarks>
public static class InLanguage
{
	/// <summary>Runs <paramref name="work"/> with numbers and dates as <paramref name="numbers"/> and words in <paramref name="words"/>.</summary>
	public static void Run(CultureInfo numbers, CultureInfo words, Action work)
	{
		ArgumentNullException.ThrowIfNull(work);

		Run(numbers, words, () =>
		{
			work();
			return true;
		});
	}

	/// <summary>Runs <paramref name="work"/> with words, numbers and dates in <paramref name="language"/>.</summary>
	public static T Run<T>(CultureInfo language, Func<T> work) => Run(language, language, work);

	/// <summary>Runs <paramref name="work"/> with numbers and dates as <paramref name="numbers"/> and words in <paramref name="words"/>.</summary>
	public static T Run<T>(CultureInfo numbers, CultureInfo words, Func<T> work)
	{
		ArgumentNullException.ThrowIfNull(numbers);
		ArgumentNullException.ThrowIfNull(words);
		ArgumentNullException.ThrowIfNull(work);

		CultureInfo culture = CultureInfo.CurrentCulture, shown = CultureInfo.CurrentUICulture;

		try
		{
			(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (numbers, words);

			return work();
		}
		finally
		{
			(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, shown);
		}
	}
}
