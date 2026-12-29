using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;

using Adaptive.Hosting;
using Adaptive.Languages;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>Who is let in, and who may change settings.</summary>
public sealed class SignInTests
{
	private const string Users = """
		[
			{ "id": "owner", "is_owner": true, "is_active": true, "group_ids": ["system-admin"] },
			{ "id": "admin", "is_owner": false, "is_active": true, "group_ids": ["system-admin"] },
			{ "id": "guest", "is_owner": false, "is_active": true, "group_ids": ["system-users"] },
			{ "id": "retired", "is_owner": false, "is_active": false, "group_ids": ["system-admin"] }
		]
		""";

	[Theory]
	[InlineData("172.30.32.2", 8099, true)]
	[InlineData("::ffff:172.30.32.2", 8099, true)]
	[InlineData("127.0.0.1", 8099, true)]
	[InlineData("172.30.33.5", 8099, false)]
	[InlineData("::ffff:172.30.33.5", 8099, false)]
	[InlineData(null, 8099, false)]
	[InlineData("172.30.32.2", 8098, false)]
	public async Task Only_Home_Assistants_ingress_is_served(string? from, int port, bool served)
	{
		bool reached = false;
		ApplicationBuilder pipeline = new(new ServiceCollection().BuildServiceProvider());
		pipeline.UseOnlyTheIngress(new WayIn(8099));
		pipeline.Run(_ =>
		{
			reached = true;
			return Task.CompletedTask;
		});

		HttpContext request = Request("owner", from, port);
		await pipeline.Build()(request);

		Assert.Equal(served, reached);
		Assert.Equal(served ? 200 : 403, request.Response.StatusCode);
	}

	[Theory]
	[InlineData(WhoMayChange.Administrators, "owner", true)]
	[InlineData(WhoMayChange.Administrators, "admin", true)]
	[InlineData(WhoMayChange.Administrators, "guest", false)]
	[InlineData(WhoMayChange.Administrators, "retired", false)]
	[InlineData(WhoMayChange.Administrators, "stranger", false)]
	[InlineData(WhoMayChange.Everyone, "guest", true)]
	public async Task The_apps_rule_decides_who_may_change_settings(WhoMayChange rule, string account, bool may)
	{
		AuthenticateResult result = await SignInAsync(rule, Request(account), JsonDocument.Parse(Users).RootElement);

		Assert.True(result.Succeeded);
		Assert.Equal(may, SettingsAccess.IsGranted(result.Principal));
	}

	[Fact]
	public async Task Nobody_may_change_settings_while_Home_Assistant_does_not_answer()
	{
		AuthenticateResult result = await SignInAsync(WhoMayChange.Administrators, Request("owner"), users: null);

		Assert.True(result.Succeeded);
		Assert.False(SettingsAccess.IsGranted(result.Principal));
	}

	[Theory]
	[InlineData(null, "172.30.32.2")]
	[InlineData("owner", "172.30.33.5")]
	public async Task A_request_with_no_name_or_from_elsewhere_is_nobody(string? account, string from)
	{
		AuthenticateResult result = await SignInAsync(WhoMayChange.Everyone, Request(account, from), JsonDocument.Parse(Users).RootElement);

		Assert.Null(result.Principal);
	}

	[Fact]
	public void A_header_sent_twice_names_nobody()
	{
		HttpContext request = Request(account: null);
		request.Request.Headers[IngressIdentity.UserIdHeader] = new(["owner", "guest"]);

		Assert.Null(IngressIdentity.Read(request.Request));
	}

	[Theory]
	[InlineData("nb-NO,nb;q=0.9,en-US;q=0.8", "nb-NO")]
	[InlineData("no", "nb-NO")]
	[InlineData("en-US,en;q=0.9,nb-NO;q=0.8", "en-GB")]
	[InlineData("de-DE", null)]
	public void The_first_language_asked_for_is_the_one_shown(string header, string? shown) =>
		Assert.Equal(shown, new BrowserLanguage([new("en-GB"), new("nb-NO")]).Choose(header)?.Name);

	private static DefaultHttpContext Request(string? account, string? from = "172.30.32.2", int port = 8099)
	{
		DefaultHttpContext context = new();
		context.Connection.LocalPort = port;
		context.Connection.RemoteIpAddress = from is null ? null : IPAddress.Parse(from);

		if (account is not null)
			context.Request.Headers[IngressIdentity.UserIdHeader] = account;

		return context;
	}

	private static async Task<AuthenticateResult> SignInAsync(WhoMayChange rule, HttpContext request, JsonElement? users)
	{
		IngressAuthenticationHandler handler = new(
			new Options(),
			NullLoggerFactory.Instance,
			UrlEncoder.Default,
			new WayIn(8099),
			new AdaptiveAppSettings { Name = "Example", Slug = "adaptive-example", DocumentPath = "example.json", WhoMayChange = rule },
			new Administrators(_ => Task.FromResult(users), TimeProvider.System, NullLogger<Administrators>.Instance));

		await handler.InitializeAsync(
			new AuthenticationScheme(IngressIdentity.Scheme, null, typeof(IngressAuthenticationHandler)), request);

		return await handler.AuthenticateAsync();
	}

	private sealed class Options : IOptionsMonitor<AuthenticationSchemeOptions>
	{
		public AuthenticationSchemeOptions CurrentValue { get; } = new();

		public AuthenticationSchemeOptions Get(string? name) => CurrentValue;

		public IDisposable? OnChange(Action<AuthenticationSchemeOptions, string?> listener) => null;
	}
}
