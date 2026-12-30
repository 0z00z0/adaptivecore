using System.Net;
using System.Net.Sockets;
using System.Text.Json;

using Adaptive.Hosting;
using Adaptive.Pages;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class FramingTests
{
	private const string Policy = "Content-Security-Policy";
	private const string FrameOptions = "X-Frame-Options";

	[Fact]
	public async Task With_no_address_both_headers_stay_as_they_were()
	{
		await using Server server = await Server.StartAsync(() => ["ftp://example.test", "not an address"]);

		var (policy, options) = await server.HeadersAsync("/page");

		Assert.Equal("frame-ancestors 'self'", policy);
		Assert.Equal("SAMEORIGIN", options);
	}

	[Fact]
	public async Task An_address_with_a_path_gives_its_origin_and_a_changed_answer_holds_on_the_next_request()
	{
		string[] addresses = ["http://house.example.test:8123/dashboard/0", "HTTP://house.example.test:8123"];
		await using Server server = await Server.StartAsync(() => addresses);

		var (policy, options) = await server.HeadersAsync("/page");

		Assert.Equal("frame-ancestors 'self' http://house.example.test:8123", policy);
		Assert.Null(options);

		addresses = ["https://user@other.example.test:443/x"];

		Assert.Equal("frame-ancestors 'self' https://other.example.test", (await server.HeadersAsync("/page")).Policy);
	}

	[Fact]
	public async Task Other_directives_stay_and_a_response_with_neither_header_gets_none()
	{
		await using Server server = await Server.StartAsync(() => ["https://house.example.test"]);

		Assert.Equal(
			"default-src 'self', frame-ancestors 'self' https://house.example.test",
			(await server.HeadersAsync("/own")).Policy);
		Assert.Equal((null, null), await server.HeadersAsync("/bare"));
	}

	[Theory]
	[InlineData("http://[::1]:8123/a", "http://[::1]:8123")]
	[InlineData("https://bücher.example.test", "https://xn--bcher-kva.example.test")]
	[InlineData("http://a.test;sandbox", null)]
	[InlineData("//house.example.test", null)]
	[InlineData(" ", null)]
	public void An_address_reads_as_scheme_host_and_port(string value, string? origin) =>
		Assert.Equal(origin, EmbedOrigin.TryRead(value, out string read) ? read : null);

	// Through UseAdaptiveApp, so an app that adds no call of its own is what is tested.
	private sealed class Server(WebApplication app, HttpClient client) : IAsyncDisposable
	{
		public static async Task<Server> StartAsync(Func<string[]> addresses)
		{
			// MapStaticAssets wants the list a web project's build writes; this app has no assets.
			File.WriteAllText(
				Path.Combine(AppContext.BaseDirectory, "framing.staticwebassets.endpoints.json"),
				"""{"Version":1,"ManifestType":"Publish","Endpoints":[]}""");

			WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ApplicationName = "framing" });
			builder.Logging.ClearProviders();
			int port = FreePort();
			builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

			AdaptiveAppSettings settings = new() { Name = "Example", Slug = "adaptive-example", DocumentPath = "example.json", FramedBy = _ => addresses() };
			builder.Services.AddSingleton(settings);
			builder.Services.AddSingleton(new WayIn(port));
			builder.Services.AddSingleton(new AdaptiveMenu(default, []));
			builder.Services.AddSingleton(TimeProvider.System);
			builder.Services.AddSingleton(new Administrators(_ => Task.FromResult<JsonElement?>(null), TimeProvider.System, NullLogger<Administrators>.Instance));
			builder.Services.AddAuthentication(IngressIdentity.Scheme)
				.AddScheme<AuthenticationSchemeOptions, IngressAuthenticationHandler>(IngressIdentity.Scheme, configureOptions: null);
			builder.Services.AddAuthorization();
			builder.Services.AddAdaptivePages(settings);

			WebApplication app = builder.Build();
			app.UseAdaptiveApp();
			app.MapGet("/page", (HttpContext context) =>
			{
				context.Response.Headers[Policy] = "frame-ancestors 'self'";
				context.Response.Headers[FrameOptions] = "SAMEORIGIN";
			});
			app.MapGet("/own", (HttpContext context) =>
			{
				context.Response.Headers[Policy] = "default-src 'self'; frame-ancestors 'none'";
			});
			app.MapGet("/bare", () => "bare");

			await app.StartAsync(TestContext.Current.CancellationToken);

			return new Server(app, new HttpClient { BaseAddress = new Uri(app.Urls.First()) });
		}

		private static int FreePort()
		{
			using TcpListener listener = new(IPAddress.Loopback, 0);
			listener.Start();

			return ((IPEndPoint)listener.LocalEndpoint).Port;
		}

		public async Task<(string? Policy, string? Options)> HeadersAsync(string path)
		{
			using HttpResponseMessage response = await client.GetAsync(path, TestContext.Current.CancellationToken);
			response.EnsureSuccessStatusCode();

			return (Read(response, FramingTests.Policy), Read(response, FrameOptions));
		}

		private static string? Read(HttpResponseMessage response, string name) =>
			response.Headers.TryGetValues(name, out IEnumerable<string>? values) ? string.Join(", ", values) : null;

		public async ValueTask DisposeAsync()
		{
			client.Dispose();
			await app.DisposeAsync();
		}
	}
}
