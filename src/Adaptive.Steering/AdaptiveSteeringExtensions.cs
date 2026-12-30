namespace Adaptive.Steering;

public static class AdaptiveSteeringExtensions
{
	/// <summary>Registers <see cref="Steering{T}"/> and its rounds, on top of <c>AddAdaptiveApp</c>.</summary>
	/// <typeparam name="T">What a device is set to. It is written to the memory as JSON.</typeparam>
	/// <param name="setup">Asked once, when the steering is made.</param>
	/// <exception cref="InvalidOperationException">Called twice: an app has one memory, and so one kind of value.</exception>
	public static IServiceCollection AddAdaptiveSteering<T>(
		this IServiceCollection services, Func<IServiceProvider, SteeringSetup<T>> setup)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(setup);

		if (services.Any(service => service.ServiceType == typeof(Rounds)))
			throw new InvalidOperationException("The steering is registered already. An app has one.");

		services.AddSingleton(provider => new Steering<T>(
			setup(provider),
			provider.GetRequiredService<CoreConnection>(),
			provider.GetRequiredService<TheHouseAsItIs>(),
			provider.GetRequiredService<HomeAssistantFacts>(),
			provider.GetRequiredService<OwnCommands>(),
			provider.GetRequiredService<StandingFaults>(),
			provider.GetRequiredService<StateStoreRegistry>(),
			provider.GetRequiredService<CommandLog>(),
			provider.GetRequiredService<TimeZoneInfo>(),
			provider.GetRequiredService<TimeProvider>(),
			provider.GetRequiredService<IStringLocalizer<SteeringStrings>>(),
			provider.GetRequiredService<ILoggerFactory>()));
		services.AddSingleton(provider => provider.GetRequiredService<Steering<T>>().Rounds);
		services.AddHostedService(provider => provider.GetRequiredService<Rounds>());

		return services;
	}
}
