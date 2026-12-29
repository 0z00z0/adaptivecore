using System.Globalization;
using System.Text.RegularExpressions;

using Adaptive.Controls;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>A number a person reads or types follows their culture; a number the browser reads never does.</summary>
public sealed class NumberTests
{
	public NumberTests() => CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("nb-NO");

	[Theory]
	[InlineData("62,5", 62.5)]
	[InlineData("62.5", 62.5)]
	[InlineData("1,5", 1.5)]
	public void A_typed_comma_is_a_decimal_and_never_a_thousands_separator(string typed, double value) =>
		Assert.Equal(value, NumberEntry.Read(typed, 0, 1000).Value);

	[Fact]
	public async Task A_slider_shows_the_persons_decimal_and_writes_the_browsers()
	{
		await using ServiceProvider services = new ServiceCollection()
			.AddLogging()
			.AddLocalization()
			.AddSingleton<IJSRuntime, NoScripts>()
			.BuildServiceProvider();
		await using HtmlRenderer renderer = new(services, services.GetRequiredService<ILoggerFactory>());

		string html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync<PresetSlider>(
			ParameterView.FromDictionary(new Dictionary<string, object?>
			{
				[nameof(PresetSlider.Value)] = 20.5,
				[nameof(PresetSlider.Decimals)] = 1,
				[nameof(PresetSlider.Inheritable)] = true,
				[nameof(PresetSlider.Options)] = (IReadOnlyList<PresetChoice>)[new(18, "low"), new(19, "mid"), new(21, "high")]
			}))).ToHtmlString());

		Assert.Contains(">20,5<", html, StringComparison.Ordinal);

		string[] forTheBrowser = [.. Regex.Matches(html, "(?:^|\\s)(?:value|min|max|style)=\"([^\"]*)\"").Select(found => found.Groups[1].Value)];

		Assert.Contains(forTheBrowser, attribute => attribute.Contains("--psl-fill: 0.75", StringComparison.Ordinal));
		Assert.DoesNotContain(forTheBrowser, attribute => attribute.Contains(',', StringComparison.Ordinal));
	}

	private sealed class NoScripts : IJSRuntime
	{
		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
	}
}
