namespace Adaptive.Hosting;

/// <summary>Lets the addresses the app names show its pages inside a frame.</summary>
/// <remarks>
///     Blazor writes <c>frame-ancestors 'self'</c> and antiforgery writes <c>X-Frame-Options</c>. Both are fixed at
///     start-up, so they are rewritten per response to follow a setting saved while the app runs.
/// </remarks>
internal static class FrameEmbedding
{
	private const string Policy = "Content-Security-Policy";
	private const string FrameOptions = "X-Frame-Options";
	private const string Ancestors = "frame-ancestors";

	/// <summary>Has to come before everything that writes either header, so its rewrite runs after theirs.</summary>
	public static IApplicationBuilder UseFrameEmbedding(this IApplicationBuilder app, Func<IServiceProvider, IEnumerable<string?>>? addresses)
	{
		if (addresses is null)
			return app;

		IServiceProvider services = app.ApplicationServices;

		return app.Use((HttpContext context, RequestDelegate next) =>
		{
			context.Response.OnStarting(() =>
			{
				Relax(context.Response.Headers, addresses, services);
				return Task.CompletedTask;
			});

			return next(context);
		});
	}

	private static void Relax(IHeaderDictionary headers, Func<IServiceProvider, IEnumerable<string?>> addresses, IServiceProvider services)
	{
		if (!headers.ContainsKey(Policy) && !headers.ContainsKey(FrameOptions))
			return;

		if (EmbedOrigin.ReadAll(addresses(services)) is not { Count: > 0 } origins)
			return;

		// Every other directive stays: only the one that says who may frame the page is replaced.
		List<string> policies = [];

		foreach (string policy in headers[Policy].SelectMany(value => (value ?? string.Empty).Split(',')))
		{
			string kept = string.Join("; ", policy
				.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Where(directive => !directive.Split(' ')[0].Equals(Ancestors, StringComparison.OrdinalIgnoreCase)));

			if (kept.Length > 0)
				policies.Add(kept);
		}

		policies.Add($"{Ancestors} 'self' {string.Join(' ', origins)}");
		headers[Policy] = policies.ToArray();

		// It cannot name another origin, so a browser that reads it would refuse the frame.
		headers.Remove(FrameOptions);
	}
}
