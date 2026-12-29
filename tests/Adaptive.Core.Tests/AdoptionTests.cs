using Adaptive.Controls;
using Adaptive.Hosting;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class AdoptionTests
{
	[Fact]
	public void A_page_is_closed_unless_marked_or_listed_and_the_start_page_must_be_open()
	{
		string[] listed = ["rooms/{Id}"];

		Assert.False(PageAccess.IsOpen(typeof(Unmarked), listed));
		Assert.True(PageAccess.IsOpen(typeof(Marked), listed));
		Assert.True(PageAccess.IsOpen(typeof(Listed), listed));

		Assert.Throws<InvalidOperationException>(() => PageAccess.RequireOpenStart([typeof(Start)], listed));
		PageAccess.RequireOpenStart([typeof(Start)], [""]);
	}

	[Fact]
	public async Task A_missing_menu_stops_the_start()
	{
		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		builder.Services.AddAdaptivePages(new AdaptiveAppSettings { Name = "A", Slug = "a", DocumentPath = "a.json" });
		using IHost host = builder.Build();

		InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(
			() => host.StartAsync(TestContext.Current.CancellationToken));

		Assert.Contains("AdaptiveMenu", refused.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void The_theme_ids_and_the_ingress_base_path_never_change()
	{
		Assert.Equal(["system", "warm-charcoal", "plum-dusk", "blackout", "0z0", "paper", "fern"], AdaptiveThemes.All.Select(theme => theme.Id));
		Assert.Equal("X-Ingress-Path", IngressBasePath.HeaderName);
		Assert.Equal("/", IngressBasePath.Resolve(null));
		Assert.Equal("/api/hassio_ingress/Ab_1-2/", IngressBasePath.Resolve("/api/hassio_ingress/Ab_1-2"));
		Assert.Equal("/", IngressBasePath.Resolve("//elsewhere"));
	}

	private sealed class Unmarked : ComponentBase;

	[OpenToEveryAccount]
	private sealed class Marked : ComponentBase;

	[Route("/rooms/{Id}")]
	private sealed class Listed : ComponentBase;

	[Route("/")]
	private sealed class Start : ComponentBase;
}
