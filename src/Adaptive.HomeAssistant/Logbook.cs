namespace Adaptive.HomeAssistant;

/// <summary>Writes a line into Home Assistant's logbook, its own record of what happened in the house.</summary>
public sealed class Logbook
{
	private readonly CoreApi _api;
	private readonly ILogger<Logbook> _logger;

	public Logbook(CoreApi api, ILogger<Logbook> logger)
	{
		_api = api ?? throw new ArgumentNullException(nameof(api));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
	}

	/// <returns>Whether the line reached the logbook. A failure costs the line and nothing else.</returns>
	public async Task<bool> WriteAsync(string author, string what, string? why, string? entityId, CancellationToken token)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(author);
		ArgumentException.ThrowIfNullOrWhiteSpace(what);

		Dictionary<string, object?> fields = new(StringComparer.Ordinal)
		{
			["name"] = author,
			["message"] = why is { Length: > 0 } ? $"{what}. {why}" : what
		};

		// A field rather than the call's target: logbook.log takes no target and refuses one.
		if (entityId is { Length: > 0 })
			fields["entity_id"] = entityId;

		ActionOutcome outcome = await _api
			.CallAsync("logbook", "log", entityId: null, fields, token)
			.ConfigureAwait(false);

		if (outcome == ActionOutcome.Called)
			return true;

		_logger.LogDebug("{What} did not reach the logbook ({Outcome}).", what, outcome);

		return false;
	}
}
