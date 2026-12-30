namespace Adaptive.Notices;

/// <summary>The language a notice is written in: the house's, since no reader's browser is there to ask.</summary>
public sealed class NoticeLanguage
{
	private readonly Func<string?> _house;
	private readonly IReadOnlyList<CultureInfo> _languages;

	/// <param name="house">The house's language as Home Assistant writes it, or <c>null</c> while it is not read.</param>
	/// <param name="languages">The languages the app has text for. The first answers a house in none of them.</param>
	public NoticeLanguage(Func<string?> house, IReadOnlyList<CultureInfo> languages)
	{
		ArgumentNullException.ThrowIfNull(languages);
		ArgumentOutOfRangeException.ThrowIfZero(languages.Count, nameof(languages));

		_house = house ?? throw new ArgumentNullException(nameof(house));
		_languages = languages;
	}

	internal T InTheHouses<T>(Func<T> work) =>
		InLanguage.Run(LanguageMatch.Closest(_house(), _languages) ?? _languages[0], work);

	/// <summary>In the app's first language, so what is compared does not move with the house's.</summary>
	internal T InTheFirst<T>(Func<T> work) => InLanguage.Run(_languages[0], work);
}
