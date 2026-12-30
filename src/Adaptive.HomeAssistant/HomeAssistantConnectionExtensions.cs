using System.Reactive.Concurrency;
using System.Text.Json;

using Microsoft.Extensions.DependencyInjection.Extensions;

using NetDaemon.Client;
using NetDaemon.Client.Extensions;
using NetDaemon.Client.Settings;
using NetDaemon.HassModel;

namespace Adaptive.HomeAssistant;

/// <summary>What the app tells the connection about itself.</summary>
public sealed class HomeAssistantConnectionOptions
{
	/// <summary>Which entities the app reads. Asked for every entity and every change, so it has to be cheap.</summary>
	public required Func<IServiceProvider, string, bool> Watches { get; init; }

	/// <summary>Runs once per connection, when the house has been read and before the pages are told.</summary>
	public Action<IServiceProvider, IHaContext>? HouseRead { get; init; }

	/// <summary>Runs when the connection the house was read over has gone.</summary>
	public Action<IServiceProvider>? HouseGone { get; init; }
}

public static class HomeAssistantConnectionExtensions
{
	/// <summary>One connection for the life of the process, over the Supervisor's proxy or to the address a local run gives, with the entity model on it.</summary>
	public static IServiceCollection AddHomeAssistantConnection(this IServiceCollection services, HomeAssistantConnectionOptions options)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(options);

		// Read here as well, so an address that cannot be used stops the start.
		HomeAssistantAddress address = HomeAssistantAddress.Current();
		(string coreHost, int corePort) = CoreApi.IsUnderTheSupervisor()
			? (CoreConnection.CoreHost, CoreConnection.CorePort)
			: (address.Host, address.Port);

		services.TryAddSingleton(TimeProvider.System);
		services.TryAddSingleton<IScheduler>(Scheduler.Default);

		services.AddHomeAssistantClient();
		services.AddScopedHaContext();

		services.AddSingleton<HomeAssistantLink>();
		services.RemoveAll<IHomeAssistantRunner>();
		services.AddSingleton<IHomeAssistantRunner>(provider =>
			new TriesEveryFiveSeconds(
				provider.GetRequiredService<IHomeAssistantClient>(),
				(pause, token) => Task.Delay(pause, provider.GetRequiredService<TimeProvider>(), token),
				token => TriesEveryFiveSeconds.PortAnswersAsync(coreHost, corePort, token),
				provider.GetRequiredService<HomeAssistantLink>().Refused,
				provider.GetRequiredService<ILogger<TriesEveryFiveSeconds>>()));

		// The client's HTTP half is never called, and still builds an address and a header from these.
		services.Configure<HomeAssistantSettings>(settings =>
		{
			settings.Host = address.Host;
			settings.Port = address.Port;
			settings.Ssl = address.Ssl;
			settings.WebsocketPath = address.WebsocketPath;
			settings.Token = address.Token ?? string.Empty;
		});

		services.AddSingleton(provider => new TheHouseAsItIs(entityId => options.Watches(provider, entityId)));
		services.AddSingleton(provider => new HouseRegistry(
			(command, token) => AnswerAsync(provider.GetRequiredService<CoreConnection>(), command, token),
			provider.GetRequiredService<CoreConnection>().Changed,
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<ILogger<HouseRegistry>>()));
		services.AddSingleton(provider => new HomeAssistantFacts(
			(command, token) => AnswerAsync(provider.GetRequiredService<CoreConnection>(), command, token),
			provider.GetRequiredService<TimeProvider>()));
		services.AddSingleton<CoreApi>();
		services.AddSingleton<Logbook>();
		services.AddSingleton<OwnCommands>();
		services.AddSingleton(provider =>
			new CoreConnection(
				provider.GetRequiredService<IHomeAssistantRunner>(),
				HomeAssistantAddress.Current,
				provider.GetRequiredService<TheHouseAsItIs>(),
				provider.GetRequiredService<TimeProvider>(),
				provider.GetRequiredService<ILogger<CoreConnection>>()));

		services.AddHostedService(provider => provider.GetRequiredService<CoreConnection>());
		services.AddHostedService(provider =>
			new StartsTheEntityModel(
				provider.GetRequiredService<CoreConnection>(),
				provider.GetRequiredService<TheHouseAsItIs>(),
				provider.GetRequiredService<HouseRegistry>(),
				provider.GetRequiredService<HomeAssistantFacts>(),
				provider.GetRequiredService<IServiceScopeFactory>(),
				provider.GetRequiredService<ILogger<StartsTheEntityModel>>(),
				() =>
				{
					// Made here, so it knows the app's user before the first change is classified.
					provider.GetRequiredService<OwnCommands>();

					if (options.HouseRead is { } read && provider.GetRequiredService<TheHouseAsItIs>().Context is { } house)
						read(provider, house);

					// Last, so an open page re-reads a house that is complete.
					provider.GetRequiredService<HomeAssistantLink>().CameUp();
				},
				() =>
				{
					provider.GetRequiredService<HomeAssistantLink>().HasGone();
					options.HouseGone?.Invoke(provider);
				}));

		return services;
	}

	private static async Task<JsonElement?> AnswerAsync(CoreConnection core, string command, CancellationToken token)
	{
		try
		{
			ReplyFromTheCore reply = await core.AskAsync(command, token).ConfigureAwait(false);

			return reply.Succeeded ? reply.Result : null;
		}
		catch (OperationCanceledException) when (!token.IsCancellationRequested)
		{
			// The client cancels what it is sending when the connection closes.
			return null;
		}
	}
}
