using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Adaptive.Card;

public static class AdaptiveCardExtensions
{
	/// <summary>Registers the dashboard card. <see cref="MapAdaptiveCard"/> maps the list its editor asks for.</summary>
	public static IServiceCollection AddAdaptiveCard(this IServiceCollection services, DashboardCardSettings card)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(card);

		services.AddSingleton(card);
		services.AddSingleton(CardInstaller.For);
		services.AddHostedService<KeepsTheCardCurrent>();

		return services;
	}

	/// <summary>Maps <c>card/items</c>, behind the ordinary sign-in.</summary>
	public static IEndpointRouteBuilder MapAdaptiveCard(this IEndpointRouteBuilder endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);

		endpoints.MapGet("card/items", (HttpContext context, DashboardCardSettings card) => Results.Json(card.Items(context.RequestServices)))
			.RequireAuthorization();

		return endpoints;
	}
}
