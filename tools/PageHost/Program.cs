using Adaptive.Card;
using Adaptive.Hosting;
using Adaptive.Overview;
using Adaptive.Pages;
using Adaptive.Storage;
using Adaptive.TestHost;

using Microsoft.AspNetCore.Components;

using PageHost;

string document = Path.Combine(Path.GetTempPath(), $"adaptive-page-host-{Environment.ProcessId}", "example.json");

AdaptiveAppSettings app = new()
{
	Name = "Adaptive Example",
	Slug = "adaptive-example",
	DocumentPath = document,
	FeedbackAddress = new Uri("https://example.invalid/issues/new")
};

// The menu names are names of the things on the pages, so they read the same in every language.
AdaptiveMenu menu = new(
	new MarkupString("<circle cx=\"12\" cy=\"12\" r=\"8\" />"),
	[
		new MenuItem("", () => "PageHost", new MarkupString("<path d=\"M4 11 L12 4 L20 11 V20 H4 Z\" />")),
		new MenuItem("settings", () => "SaveBar", new MarkupString("<path d=\"M4 7 H20 M4 17 H20 M9 4 V10 M15 14 V20\" />"), NeedsSettingsAccess: true)
	]);

return TestPageHost.Run<Root>(args, app, builder =>
{
	builder.Services.AddSingleton(menu);
	builder.Services.AddSingleton<MadeUpActivity>();
	builder.Services.AddAdaptiveOverviews();
	builder.Services.AddAdaptiveCard(new DashboardCardSettings
	{
		ElementType = "adaptive-example-card",
		Name = () => "Adaptive Example",
		Description = () => "Item tile",
		ItemLabel = () => "Item",
		Items = _ => [new CardItem("example", "Item A")]
	});
	builder.Services.AddSingleton(services => new JsonDocumentStore<ExampleDocument>(
		document,
		() => new ExampleDocument(20.5),
		services.GetRequiredService<ILogger<ExampleDocument>>()));
});

namespace PageHost
{
	public sealed record ExampleDocument(double Value);
}
