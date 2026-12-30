using System.Globalization;

using Microsoft.AspNetCore.Localization;
using Microsoft.Net.Http.Headers;

namespace Adaptive.Languages;

/// <summary>Picks the page's language from what the browser asks for, by language and not by region.</summary>
/// <remarks>
///     Home Assistant never says which language a person chose. The framework's own provider matches whole culture
///     names, so a browser asking for American English and then Norwegian would be answered in Norwegian.
/// </remarks>
public sealed class BrowserLanguage(IReadOnlyList<CultureInfo> languages) : RequestCultureProvider
{
	/// <inheritdoc/>
	public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
	{
		ArgumentNullException.ThrowIfNull(httpContext);

		return Task.FromResult(
			Choose(httpContext.Request.Headers.AcceptLanguage.ToString()) is { } chosen ? new ProviderCultureResult(chosen.Name) : null);
	}

	/// <summary>The first language the header asks for that the app has, or <c>null</c> where it has none of them.</summary>
	public CultureInfo? Choose(string? acceptLanguage)
	{
		if (!StringWithQualityHeaderValue.TryParseList([acceptLanguage ?? string.Empty], out IList<StringWithQualityHeaderValue>? asked))
			return null;

		return asked
			.Where(one => one.Quality is not 0)
			.OrderByDescending(one => one.Quality ?? 1)
			.Select(one => LanguageMatch.Closest(one.Value.ToString(), languages))
			.FirstOrDefault(found => found is not null);
	}
}
