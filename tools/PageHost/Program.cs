using Adaptive.Engine;
using Adaptive.Hosting;
using Adaptive.TestHost;

using PageHost;

string document = Path.Combine(Path.GetTempPath(), $"adaptive-page-host-{Environment.ProcessId}", "example.json");

AdaptiveAppSettings app = new() { Name = "Adaptive Example", Slug = "adaptive-example", DocumentPath = document };

return TestPageHost.Run<Root>(args, app, builder =>
	builder.Services.AddSingleton(services => new JsonDocumentStore<ExampleDocument>(
		document,
		() => new ExampleDocument(20),
		services.GetRequiredService<ILogger<ExampleDocument>>())));

namespace PageHost
{
	public sealed record ExampleDocument(int Value);
}
