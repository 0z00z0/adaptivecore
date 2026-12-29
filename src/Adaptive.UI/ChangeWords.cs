using Adaptive.HomeAssistant;
using Adaptive.Hosting;

using Microsoft.Extensions.Localization;

namespace Adaptive.UI;

/// <summary>Who changed something, in the reader's language.</summary>
public sealed class ChangeWords(IStringLocalizer<UiStrings> words, AdaptiveAppSettings app)
{
	/// <param name="name">The person's or automation's name, where one is known.</param>
	/// <returns>The words, or <c>null</c> for an origin with none.</returns>
	public string? Of(ChangeOrigin origin, string? name) => origin switch
	{
		ChangeOrigin.Self => words["ByTheApp", app.Name].Value,
		ChangeOrigin.HaUser => name is { Length: > 0 } ? words["ByPerson", name].Value : words["ByAUser"].Value,
		ChangeOrigin.Automation => name is { Length: > 0 } ? words["ByAutomation", name].Value : words["ByAnAutomation"].Value,
		ChangeOrigin.PhysicalDevice => words["ByTheDevice"].Value,
		_ => null
	};
}
