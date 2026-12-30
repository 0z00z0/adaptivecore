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

	[Theory]
	[InlineData("NaN")]
	[InlineData("Infinity")]
	[InlineData("warm")]
	public void What_is_not_a_number_is_refused(string typed) =>
		Assert.Equal(NumberRefusal.NotANumber, NumberEntry.Read(typed, 0, null).Refusal);

	[Fact]
	public async Task A_slider_shows_the_persons_decimal_and_writes_the_browsers()
	{
		string html = await Drawn(new Dictionary<string, object?>
		{
			[nameof(PresetSlider.Value)] = 20.5,
			[nameof(PresetSlider.Decimals)] = 1,
			[nameof(PresetSlider.Inheritable)] = true,
			[nameof(PresetSlider.Options)] = (IReadOnlyList<PresetChoice>)[new(18, "low"), new(19, "mid"), new(21, "high")]
		});

		Assert.Contains(">20,5<", html, StringComparison.Ordinal);

		string[] forTheBrowser = [.. Regex.Matches(html, "(?:^|\\s)(?:value|min|max|style)=\"([^\"]*)\"").Select(found => found.Groups[1].Value)];

		Assert.Contains(forTheBrowser, attribute => attribute.Contains("--psl-fill: 0.75", StringComparison.Ordinal));
		Assert.DoesNotContain(forTheBrowser, attribute => attribute.Contains(',', StringComparison.Ordinal));
	}

	// Half of 255 steps lies on the edge between two, and a size that is not exact would tip it down.
	[Theory]
	[InlineData(50, "128 of 255")]
	[InlineData(40, "102 of 255")]
	[InlineData(100, "255 of 255")]
	public async Task A_fine_step_is_the_nearest_whole_one(double value, string text) =>
		Assert.Contains($">{text}<", await Drawn(new Dictionary<string, object?>
		{
			[nameof(PresetSlider.Value)] = value,
			[nameof(PresetSlider.Options)] = (IReadOnlyList<PresetChoice>)[new(0, "off"), new(100, "full")],
			[nameof(PresetSlider.Fine)] = new FineStep(100.0 / 255, step => $"{step} of 255")
		}), StringComparison.Ordinal);

	private static async Task<string> Drawn(Dictionary<string, object?> parameters)
	{
		await using ServiceProvider services = new ServiceCollection()
			.AddLogging()
			.AddLocalization()
			.AddSingleton<IJSRuntime, NoScripts>()
			.BuildServiceProvider();
		await using HtmlRenderer renderer = new(services, services.GetRequiredService<ILoggerFactory>());

		return await renderer.Dispatcher.InvokeAsync(async () =>
			(await renderer.RenderComponentAsync<PresetSlider>(ParameterView.FromDictionary(parameters))).ToHtmlString());
	}

	private sealed class NoScripts : IJSRuntime
	{
		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
	}
}
