using System.Globalization;
using System.Reactive.Concurrency;
using System.Text.Json;

using Adaptive.Notices;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;

namespace Adaptive.Hosting;

public static class AdaptiveAppExtensions
{
	/// <summary>Everything an app needs before its own services: port, sign-in, log, notes, languages, the connection and the notices.</summary>
	/// <returns>The household's zone, which every wall time the app shows is read in.</returns>
	public static TimeZoneInfo AddAdaptiveApp(
		this WebApplicationBuilder builder,
		AdaptiveAppSettings app,
		HomeAssistantConnectionOptions connection)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(app);
		ArgumentNullException.ThrowIfNull(connection);

		// A registration that cannot be satisfied fails the start rather than the first page that asks for it.
		builder.Host.UseDefaultServiceProvider(options =>
		{
			options.ValidateOnBuild = true;
			options.ValidateScopes = true;
		});

		int port = Listen(builder, app.IngressPort);

		// The container's zone database can be missing, and .NET then runs on UTC without saying so.
		string? named = CoreApi.SupervisorZone();
		bool known = TryZone(named, out TimeZoneInfo household);

		builder.UseIsoTimestampLogging(
			household,
			Path.Combine(Path.GetDirectoryName(Path.GetFullPath(app.DocumentPath)) ?? ".", DurableLogFile.FolderName),
			Path.GetFileNameWithoutExtension(app.DocumentPath) is { Length: > 0 } stem ? stem : app.Slug);

		if (!known)
			builder.Services.AddHostedService(services => new SaysTheZoneIsUnknown(
				named, services.GetRequiredService<ILogger<SaysTheZoneIsUnknown>>()));

		IServiceCollection services = builder.Services;

		services.AddSingleton(app);
		services.AddSingleton(household);
		services.AddSingleton(new WayIn(port));
		services.AddSingleton<ILogLevelControl, SerilogLevelControl>();
		services.AddHomeAssistantConnection(ListeningForPhones(connection));

		services.AddSingleton(provider => new StateStoreRegistry(
			app.DocumentPath,
			provider.GetRequiredService<ILogger<StateStoreRegistry>>(),
			provider.GetRequiredService<IScheduler>()));

		services.AddSingleton(provider => new CommandLog(
			CommandLog.DirectoryBeside(app.DocumentPath),
			() => app.CommandLogIsOn?.Invoke(provider) == true,
			provider.GetRequiredService<ILogger<CommandLog>>()));

		Directory.CreateDirectory(app.KeyRingPath);
		services.AddDataProtection()
			.PersistKeysToFileSystem(new DirectoryInfo(app.KeyRingPath))
			.SetApplicationName(app.KeyRingName);

		services.AddSingleton(provider => new Administrators(
			token => UsersAsync(provider.GetRequiredService<CoreConnection>(), token),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<ILogger<Administrators>>()));

		services.AddAuthentication(IngressIdentity.Scheme)
			.AddScheme<AuthenticationSchemeOptions, IngressAuthenticationHandler>(IngressIdentity.Scheme, configureOptions: null);
		services.AddAuthorization();
		services.AddCascadingAuthenticationState();

		services.AddAdaptiveNotices(app.NotificationPrefix, [.. app.Languages.Select(CultureInfo.GetCultureInfo)]);
		services.AddAdaptivePages(app);

		return household;
	}

	/// <summary>The part of an app its pages need, which a test host without Home Assistant registers alone.</summary>
	public static IServiceCollection AddAdaptivePages(this IServiceCollection services, AdaptiveAppSettings app)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(app);

		CultureInfo[] languages = [.. app.Languages.Select(CultureInfo.GetCultureInfo)];

		services.AddLocalization();
		services.AddSingleton<TimeWords>();
		services.Configure<RequestLocalizationOptions>(options =>
		{
			options.DefaultRequestCulture = new RequestCulture(languages[0]);
			options.SupportedCultures = languages;
			options.SupportedUICultures = languages;
			options.ApplyCurrentCultureToResponseHeaders = true;
			options.RequestCultureProviders = [new BrowserLanguage(languages)];
		});

		services.AddAntiforgery(options => options.Cookie.Name = app.CookieName);
		services.AddRazorComponents().AddInteractiveServerComponents();
		services.AddHostedService(provider => new NeedsTheMenu(provider));

		return services;
	}

	/// <summary>The request pipeline up to the pages. The app maps its own root component after it.</summary>
	public static WebApplication UseAdaptiveApp(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		// Opens its file now, so the start report that follows names it.
		app.Services.GetService<StandingFaults>();

		// Before everything that writes a frame header: the last to be registered for a response is the first to run.
		app.UseFrameEmbedding(app.Services.GetRequiredService<AdaptiveAppSettings>().FramedBy);

		// Ahead of all that answers, so a request from anywhere but Home Assistant is answered before anything reads it.
		app.UseOnlyTheIngress(app.Services.GetRequiredService<WayIn>());
		app.UseRequestLocalization();

		// No path base: Home Assistant strips its prefix before the request arrives, and a second strip would
		// take a prefix that has already gone.
		app.UseAuthentication();
		app.UseAuthorization();
		app.UseAntiforgery();
		app.MapStaticAssets();

		return app;
	}

	// Pressed buttons come as events of the connection, so each new one has to be listened to.
	private static HomeAssistantConnectionOptions ListeningForPhones(HomeAssistantConnectionOptions app) => new()
	{
		Watches = app.Watches,
		HouseRead = (services, house) =>
		{
			services.GetRequiredService<PhoneNotices>().ListenTo(house);
			app.HouseRead?.Invoke(services, house);
		},
		HouseGone = app.HouseGone
	};

	// The ingress reaches the app from another container, so only there does it listen beyond this machine.
	private static int Listen(WebApplicationBuilder builder, int ingressPort)
	{
		if (CoreApi.IsUnderTheSupervisor())
		{
			builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(ingressPort));

			return ingressPort;
		}

		// Kestrel opens these itself; a listener added in code would replace them.
		if (builder.Configuration[WebHostDefaults.ServerUrlsKey]?.Split(';', StringSplitOptions.RemoveEmptyEntries) is [string first, ..])
			return BindingAddress.Parse(first).Port;

		builder.WebHost.ConfigureKestrel(options => options.ListenLocalhost(ingressPort));

		return ingressPort;
	}

	private static async Task<JsonElement?> UsersAsync(CoreConnection core, CancellationToken token)
	{
		ReplyFromTheCore reply = await core.AskAsync(Administrators.Command, token).ConfigureAwait(false);

		return reply.Succeeded ? reply.Result : null;
	}

	private static bool TryZone(string? named, out TimeZoneInfo zone)
	{
		bool found = TimeZoneInfo.TryFindSystemTimeZoneById(named ?? string.Empty, out TimeZoneInfo? known);
		zone = known ?? TimeZoneInfo.Local;

		return found;
	}

	// Without it every page answers 500, and only once one is asked for.
	private sealed class NeedsTheMenu(IServiceProvider services) : IHostedService
	{
		public Task StartAsync(CancellationToken cancellationToken)
		{
			// By name: the frame is in a project that builds on this one, and an app without it needs no menu.
			if (Type.GetType("Adaptive.Pages.AdaptiveMenu, Adaptive.Pages") is { } menu && services.GetService(menu) is null)
				throw new InvalidOperationException(
					"No AdaptiveMenu is registered. Register one with services.AddSingleton(new AdaptiveMenu(icon, items)).");

			return Task.CompletedTask;
		}

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
	}

	private sealed class SaysTheZoneIsUnknown(string? named, ILogger logger) : IHostedService
	{
		public Task StartAsync(CancellationToken cancellationToken)
		{
			logger.LogWarning(
				"The household's time zone ({Zone}) is not known here, so every time is read in {Fallback}. "
				+ "The image needs the tzdata package.",
				named ?? "not given", TimeZoneInfo.Local.Id);

			return Task.CompletedTask;
		}

		public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
	}
}
