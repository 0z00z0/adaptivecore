using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Text.Json;

using Adaptive.Engine;

using NetDaemon.HassModel;

namespace Adaptive.HomeAssistant;

/// <summary>Names the automation or person behind a change, as closely as Home Assistant's logbook does.</summary>
// People are read off person entities, which any token may; the auth user list needs an administrator.
public sealed class ChangeNames : IDisposable
{
	private const string AutomationTriggeredEvent = "automation_triggered";

	// The change arrives right behind its event, so this only has to outlast a burst.
	private const int RememberedRuns = 256;

	private readonly IHaContext _ha;
	private readonly ILogger _logger;
	private readonly Lock _gate = new();
	private readonly Dictionary<string, string> _automationByContext = new(StringComparer.Ordinal);
	private readonly Queue<string> _remembered = new();
	private readonly IDisposable _subscription;

	public ChangeNames(IHaContext ha, ILogger logger)
	{
		_ha = ha ?? throw new ArgumentNullException(nameof(ha));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));

		try
		{
			_subscription = ha.Events
				.Where(@event => string.Equals(@event.EventType, AutomationTriggeredEvent, StringComparison.Ordinal))
				.SubscribeSafe(Remember, logger);
		}
		catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
		{
			logger.LogWarning(exception, "Could not watch automation runs, so a change an automation makes is not named.");
			_subscription = Disposable.Empty;
		}
	}

	/// <summary>The entity id of the automation that ran under this change's context, or its parent's.</summary>
	public string? AutomationEntityId(Context? context)
	{
		if (context is null)
			return null;

		lock (_gate)
		{
			if (context.Id is { Length: > 0 } id && _automationByContext.TryGetValue(id, out string? own))
				return own;

			return context.ParentId is { Length: > 0 } parent && _automationByContext.TryGetValue(parent, out string? caller)
				? caller
				: null;
		}
	}

	/// <summary>What the automation is called now, so a rename shows.</summary>
	public string? AutomationName(string? entityId)
	{
		if (entityId is not { Length: > 0 })
			return null;

		try
		{
			return _ha.AttrString(entityId, "friendly_name");
		}
		catch (InvalidOperationException exception)
		{
			// NetDaemon's state cache throws until its first connection completes.
			_logger.LogDebug(exception, "Could not read {Entity} to name an automation.", entityId);

			return null;
		}
	}

	/// <summary>The name of the person whose Home Assistant user this is, where a person entity names one.</summary>
	public string? PersonName(string? userId)
	{
		if (userId is not { Length: > 0 })
			return null;

		try
		{
			foreach (Entity entity in _ha.GetAllEntities())
			{
				if (entity.EntityId.HasDomain("person")
					&& string.Equals(_ha.AttrString(entity.EntityId, "user_id"), userId, StringComparison.Ordinal))
					return _ha.AttrString(entity.EntityId, "friendly_name") ?? entity.EntityId;
			}
		}
		catch (InvalidOperationException exception)
		{
			_logger.LogDebug(exception, "Could not read the person entities to name a user.");
		}

		return null;
	}

	public void Dispose() => _subscription.Dispose();

	private void Remember(Event @event)
	{
		if (@event.Context?.Id is not { Length: > 0 } contextId || EntityIdOf(@event) is not { } automation)
			return;

		lock (_gate)
		{
			if (_automationByContext.TryAdd(contextId, automation))
				_remembered.Enqueue(contextId);
			else
				_automationByContext[contextId] = automation;

			while (_remembered.Count > RememberedRuns)
				_automationByContext.Remove(_remembered.Dequeue());
		}
	}

	// Kept by entity id; the name is read when shown.
	private static string? EntityIdOf(Event @event) =>
		@event.DataElement is { ValueKind: JsonValueKind.Object } data
			&& data.TryGetProperty("entity_id", out JsonElement entity) && entity.ValueKind == JsonValueKind.String
			&& entity.GetString() is { Length: > 0 } entityId
			? entityId
			: null;
}
