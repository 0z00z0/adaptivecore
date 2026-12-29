using System.Net;

using Adaptive.HomeAssistant;
using Adaptive.Hosting;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>Which addresses an app opens, read from the server's options without opening any.</summary>
public sealed class ListeningTests
{
	[Theory]
	[InlineData("token", null, "::", 8099)]
	[InlineData("token", "http://127.0.0.1:5123", "::", 8099)]
	[InlineData(null, null, "127.0.0.1", 8099)]
	[InlineData(null, "http://127.0.0.1:5123", null, 5123)]
	public async Task Only_the_Supervisor_opens_every_address(string? token, string? configured, string? opened, int port)
	{
		using TemporaryFolder folder = new();
		string? before = CoreApi.SupervisorToken();

		try
		{
			Environment.SetEnvironmentVariable("SUPERVISOR_TOKEN", token);

			WebApplicationBuilder builder = WebApplication.CreateBuilder(configured is null ? [] : ["--urls", configured]);
			List<IPEndPoint?> listeners = [];
			builder.WebHost.ConfigureKestrel(options => options.ConfigureEndpointDefaults(one => listeners.Add(one.IPEndPoint)));
			builder.AddAdaptiveApp(
				new AdaptiveAppSettings
				{
					Name = "Example",
					Slug = "adaptive-example",
					DocumentPath = folder.File("example.json"),
					KeyRingPath = folder.File("keys")
				},
				new HomeAssistantConnectionOptions { Watches = (_, _) => false });

			await using WebApplication app = builder.Build();
			_ = app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;

			Assert.Equal(opened is null ? [] : [new IPEndPoint(IPAddress.Parse(opened), port)], listeners);
			Assert.Equal(port, app.Services.GetRequiredService<WayIn>().IngressPort);
		}
		finally
		{
			Environment.SetEnvironmentVariable("SUPERVISOR_TOKEN", before);
		}
	}
}
