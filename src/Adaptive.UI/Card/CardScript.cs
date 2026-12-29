using System.Globalization;
using System.Text.Json;

using Adaptive.Hosting;

using Microsoft.Extensions.Localization;

namespace Adaptive.UI;

/// <summary>The card's script with the app's settings in it, as an address that is the script itself.</summary>
internal static class CardScript
{
	private const string Placeholder = "/*settings*/null";

	/// <summary>How every address of this app's card starts, which is how its own entry is known.</summary>
	internal static string Prefix(string slug) => $"data:text/javascript;charset=utf-8;adaptive={slug},";

	internal static string Build(string supervisorSlug, AdaptiveAppSettings app, DashboardCardSettings card, IStringLocalizer<UiStrings> words)
	{
		string settings = JsonSerializer.Serialize(
			new
			{
				Type = card.ElementType,
				App = app.Slug,
				Slug = supervisorSlug,
				card.ItemField,
				Address = card.Address.Trim('/'),
				card.MostBack,
				card.MostAhead,
				card.HasMarks,
				Fallback = app.Languages[0],
				Texts = app.Languages.ToDictionary(language => language, language => TextsIn(language, card, words))
			},
			new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

		return Prefix(app.Slug) + Uri.EscapeDataString(Template().Replace(Placeholder, settings, StringComparison.Ordinal));
	}

	private static Dictionary<string, string> TextsIn(string language, DashboardCardSettings card, IStringLocalizer<UiStrings> words)
	{
		CultureInfo culture = CultureInfo.CurrentCulture, shown = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

			return new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["name"] = card.Name(),
				["description"] = card.Description(),
				["item"] = card.ItemLabel(),
				["hoursBack"] = words["CardHoursBack"],
				["hoursAhead"] = words["CardHoursAhead"],
				["marks"] = words["CardMarks"],
				["heading"] = words["CardHeading"],
				["oneLine"] = words["CardOneLine"],
				["twoLines"] = words["CardTwoLines"],
				["choose"] = words["CardChoose"],
				["notRunning"] = words["CardAppNotRunning"],
				["cannotOpen"] = words["CardAppCannotOpen"]
			};
		}
		finally
		{
			(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, shown);
		}
	}

	private static string Template()
	{
		using Stream script = typeof(CardScript).Assembly.GetManifestResourceStream("dashboard-card.js")
			?? throw new InvalidOperationException("The card's script is not in the assembly.");
		using StreamReader reader = new(script);

		return reader.ReadToEnd();
	}
}
