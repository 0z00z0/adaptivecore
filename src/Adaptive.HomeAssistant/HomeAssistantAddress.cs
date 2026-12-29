namespace Adaptive.HomeAssistant;

/// <summary>Where Home Assistant's websocket is and the token for it, read from the environment.</summary>
public sealed record HomeAssistantAddress(string Host, int Port, bool Ssl, string WebsocketPath, string? Token)
{
	/// <summary>Home Assistant's address for a run outside the Supervisor, such as <c>http://localhost:8123</c>.</summary>
	public const string UrlVariable = "HOME_ASSISTANT_URL";

	/// <summary>A long-lived token for that address.</summary>
	public const string TokenVariable = "HOME_ASSISTANT_TOKEN";

	/// <summary>The Supervisor's proxy, unless there is no Supervisor and an address is given.</summary>
	/// <exception cref="InvalidOperationException">The address given is not an http or https one.</exception>
	public static HomeAssistantAddress Current()
	{
		string? url = Environment.GetEnvironmentVariable(UrlVariable);

		if (CoreApi.IsUnderTheSupervisor() || string.IsNullOrWhiteSpace(url))
			return new(CoreConnection.SupervisorHost, CoreConnection.SupervisorPort, false,
				CoreConnection.SupervisorWebsocketPath, CoreApi.SupervisorToken());

		if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? given) || (given.Scheme != Uri.UriSchemeHttp && given.Scheme != Uri.UriSchemeHttps))
			throw new InvalidOperationException($"{UrlVariable} has to be an http or https address, such as http://localhost:8123.");

		return new(given.Host, given.Port, given.Scheme == Uri.UriSchemeHttps, "api/websocket",
			Environment.GetEnvironmentVariable(TokenVariable));
	}
}
