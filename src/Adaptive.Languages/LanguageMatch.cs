using System.Globalization;

namespace Adaptive.Languages;

/// <summary>Which of an app's languages answers a language name, by language and not by region.</summary>
public static class LanguageMatch
{
	/// <summary>The app's language for <paramref name="name"/>, or <c>null</c> where it has none.</summary>
	public static CultureInfo? Closest(string? name, IEnumerable<CultureInfo> languages)
	{
		ArgumentNullException.ThrowIfNull(languages);

		return string.IsNullOrWhiteSpace(name) ? null : languages.FirstOrDefault(held => Language(held.Name) == Language(name));
	}

	// Both written forms of Norwegian, and the code for either, are answered in the one the apps are written in.
	private static string Language(string name) => name.Split('-')[0].ToLowerInvariant() switch
	{
		"no" or "nn" => "nb",
		string language => language
	};
}
