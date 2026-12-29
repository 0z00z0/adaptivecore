using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Adaptive.Overview;

public static class AdaptiveOverviewExtensions
{
	/// <summary>What the overview parts need registered. <see cref="ChangeWords"/> is all there is.</summary>
	public static IServiceCollection AddAdaptiveOverviews(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddSingleton<ChangeWords>();

		return services;
	}
}
