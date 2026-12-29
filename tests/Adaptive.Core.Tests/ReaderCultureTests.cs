using System.Globalization;

using Adaptive.HomeAssistant;
using Adaptive.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>A redraw asked for on a background thread stays in the reader's language.</summary>
public sealed class ReaderCultureTests : IPageClock
{
	private static readonly RenderFragment Language = builder => builder.AddContent(0, CultureInfo.CurrentUICulture.Name);

	public event Action? Tick;

	public DateTimeOffset Now => DateTimeOffset.UnixEpoch;

	[Fact]
	public async Task The_connection_notice()
	{
		HomeAssistantLink link = new();
		link.CameUp();

		string redrawn = await RedrawnAsync<ConnectionNotice>([], link.HasGone, html => html.Contains("notice", StringComparison.Ordinal), link);

		Assert.Contains("Venter p", redrawn, StringComparison.Ordinal);
	}

	[Fact]
	public async Task A_region_on_a_clock()
	{
		int drawn = 0;
		RenderFragment content = builder =>
		{
			drawn++;
			Language(builder);
		};

		string redrawn = await RedrawnAsync<TickRegion>(
			new() { [nameof(TickRegion.Clock)] = this, [nameof(TickRegion.ChildContent)] = content }, () => Tick?.Invoke(), _ => drawn > 1);

		Assert.Equal("nb-NO", redrawn);
	}

	private static async Task<string> RedrawnAsync<TComponent>(
		Dictionary<string, object?> parameters, Action happens, Func<string, bool> isRedrawn, HomeAssistantLink? link = null)
		where TComponent : IComponent
	{
		ServiceCollection services = new();
		services.AddLogging();
		services.AddLocalization();
		services.AddSingleton(link ?? new HomeAssistantLink());
		services.AddSingleton<IJSRuntime>(new NoScript());

		await using ServiceProvider provider = services.BuildServiceProvider();
		await using HtmlRenderer renderer = new(provider, NullLoggerFactory.Instance);

		HtmlRootComponent root = default;
		await OnAThreadIn("nb-NO", () => root = renderer.Dispatcher
			.InvokeAsync(() => renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters))).GetAwaiter().GetResult());
		await OnAThreadIn("en-GB", happens);

		for (int wait = 0; wait < 100; wait++)
		{
			string html = await renderer.Dispatcher.InvokeAsync(root.ToHtmlString);

			if (isRedrawn(html))
				return html;

			await Task.Delay(50, TestContext.Current.CancellationToken);
		}

		throw new TimeoutException("Nothing was drawn again.");
	}

	private static Task OnAThreadIn(string language, Action work)
	{
		TaskCompletionSource done = new();
		Thread thread = new(() =>
		{
			CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

			try
			{
				work();
				done.SetResult();
			}
			catch (Exception failure)
			{
				done.SetException(failure);
			}
		});
		thread.UnsafeStart();

		return done.Task;
	}

	private sealed class NoScript : IJSRuntime
	{
		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => default;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => default;
	}
}
