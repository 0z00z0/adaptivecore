using Microsoft.Extensions.Localization;

namespace Adaptive.Languages;

/// <summary>Several names as one piece of a sentence.</summary>
public static class NameList
{
	/// <summary>"A", "A and B", "A, B and C" in the current language; empty where there is no name.</summary>
	public static string InARow(this IStringLocalizer<LanguagesStrings> words, IReadOnlyList<string> names)
	{
		ArgumentNullException.ThrowIfNull(words);
		ArgumentNullException.ThrowIfNull(names);

		return names.Count switch
		{
			0 => string.Empty,
			1 => names[0],
			_ => words["NamesAnd", string.Join(", ", names.Take(names.Count - 1)), names[^1]]
		};
	}
}
