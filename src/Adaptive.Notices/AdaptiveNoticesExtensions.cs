using System.Text.Json.Serialization;

using NetDaemon.Client.HomeAssistant.Model;

namespace Adaptive.Notices;

public static class AdaptiveNoticesExtensions
{
	/// <summary>Registers the notices in Home Assistant and on phones, and the faults that stand.</summary>
	/// <param name="services">Holds the connection and the state files already.</param>
	/// <param name="prefix">What the id of every notice the app raises starts with.</param>
	/// <param name="languages">The languages the app has text for, the fallback first.</param>
	public static IServiceCollection AddAdaptiveNotices(
		this IServiceCollection services, string prefix, IReadOnlyList<CultureInfo> languages)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.AddSingleton(provider => new NoticeLanguage(
			() => provider.GetRequiredService<HomeAssistantFacts>().Language, languages));

		services.AddSingleton(provider => new HouseNotices(
			prefix,
			provider.GetRequiredService<NoticeLanguage>(),
			async (action, fields, token) =>
				await provider.GetRequiredService<CoreApi>()
					.CallAsync("persistent_notification", action, entityId: null, fields, token)
					.ConfigureAwait(false) == ActionOutcome.Called));

		services.AddSingleton(provider => new PhoneNotices(
			prefix,
			provider.GetRequiredService<NoticeLanguage>(),
			(step, token) => RunAsync(
				provider.GetRequiredService<CoreConnection>(), step, provider.GetRequiredService<ILogger<PhoneNotices>>(), token),
			provider.GetRequiredService<ILogger<PhoneNotices>>()));

		services.AddSingleton<StandingFaults>();

		return services;
	}

	private static async Task<bool> RunAsync(
		CoreConnection core, IReadOnlyDictionary<string, object?> step, ILogger logger, CancellationToken token)
	{
		try
		{
			ReplyFromTheCore reply = await core.SendAsync(new RunScript([step]), token).ConfigureAwait(false);

			if (!reply.Succeeded)
				logger.LogWarning("A notice to a phone did not go through ({Code}): {Said}", reply.Code, reply.Said);

			return reply.Succeeded;
		}
		catch (OperationCanceledException)
		{
			// The client cancels what it is sending when the connection closes.
			return false;
		}
	}

	/// <summary>A device action has no action call of its own, so it is run as a script of one step.</summary>
	private sealed record RunScript : CommandMessage
	{
		public RunScript(IReadOnlyList<IReadOnlyDictionary<string, object?>> sequence)
		{
			Type = "execute_script";
			Sequence = sequence;
		}

		[JsonPropertyName("sequence")]
		public IReadOnlyList<IReadOnlyDictionary<string, object?>> Sequence { get; }
	}
}
