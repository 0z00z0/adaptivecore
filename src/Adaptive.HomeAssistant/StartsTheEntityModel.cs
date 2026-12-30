using System.Reactive.Linq;

using NetDaemon.HassModel;

namespace Adaptive.HomeAssistant;

/// <summary>Brings NetDaemon's entity model up over the app's own connection, once per connection.</summary>
// The caches read the client's connection as it was when they were filled, so a new one gets a scope of its own.
public sealed class StartsTheEntityModel : BackgroundService
{
	private static readonly TimeSpan BetweenAttempts = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan BetweenLooks = TimeSpan.FromMilliseconds(100);

	private readonly CoreConnection _connection;
	private readonly TheHouseAsItIs _house;
	private readonly HouseRegistry _registry;
	private readonly HomeAssistantFacts _facts;
	private readonly IServiceScopeFactory _scopes;
	private readonly ILogger<StartsTheEntityModel> _logger;
	private readonly Action _cameUp;
	private readonly Action _hasGone;

	public StartsTheEntityModel(
		CoreConnection connection,
		TheHouseAsItIs house,
		HouseRegistry registry,
		HomeAssistantFacts facts,
		IServiceScopeFactory scopes,
		ILogger<StartsTheEntityModel> logger,
		Action? cameUp = null,
		Action? hasGone = null)
	{
		_cameUp = cameUp ?? (() => { });
		_hasGone = hasGone ?? (() => { });
		_connection = connection ?? throw new ArgumentNullException(nameof(connection));
		_house = house ?? throw new ArgumentNullException(nameof(house));
		_registry = registry ?? throw new ArgumentNullException(nameof(registry));
		_facts = facts ?? throw new ArgumentNullException(nameof(facts));
		_scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
		_logger = logger ?? throw new ArgumentNullException(nameof(logger));
	}

	/// <inheritdoc/>
	protected override async Task ExecuteAsync(CancellationToken stopping)
	{
		bool failed = false;

		while (!stopping.IsCancellationRequested)
		{
			// The connection can be open and the model still refuse, and it would then be asked without a pause.
			if (failed && !await PausedAsync(BetweenAttempts, stopping).ConfigureAwait(false))
				return;

			if (!await UntilAsync(() => _connection.IsLive, stopping).ConfigureAwait(false))
				return;

			try
			{
				await ReadTheHouseAsync(stopping).ConfigureAwait(false);
				failed = false;
			}
			catch (OperationCanceledException) when (stopping.IsCancellationRequested)
			{
				return;
			}
			catch (Exception failure)
			{
				// Once per outage, however many attempts it takes.
				_logger.Log(
					failed ? LogLevel.Debug : LogLevel.Warning,
					failure,
					"The entity model could not be brought up over this connection. Trying again every {Seconds} seconds.",
					BetweenAttempts.TotalSeconds);
				failed = true;
			}
			finally
			{
				_house.HasGone();

				// An exception out of a hosted service ends the whole process.
				try
				{
					_hasGone();
				}
				catch (Exception failure)
				{
					_logger.LogWarning(failure, "What the app does when Home Assistant goes away did not finish.");
				}
			}
		}
	}

	private async Task ReadTheHouseAsync(CancellationToken stopping)
	{
		int opened = _connection.TimesOpened;

		// A reading can outlast a connection that went and came back, so being live is not enough.
		bool Holds() => _connection.IsLive && _connection.TimesOpened == opened;

		// The scoped provider implements IAsyncDisposable only, so a plain scope throws on the way out.
		await using AsyncServiceScope scope = _scopes.CreateAsyncScope();

		IHaContext house = scope.ServiceProvider.GetRequiredService<IHaContext>();

		// Before the first reading, so no change falls between the two.
		using IDisposable listening = house.Events.Subscribe(
			happened =>
			{
				_registry.Heard(happened.EventType);
				_facts.Heard(happened.EventType);
			},
			_ => { },
			() => { });

		await scope.ServiceProvider
			.GetRequiredService<ICacheManager>()
			.InitializeAsync(stopping)
			.ConfigureAwait(false);

		while (!await _registry.ReadNowAsync(stopping).ConfigureAwait(false))
		{
			await Task.Delay(BetweenAttempts, stopping).ConfigureAwait(false);

			if (!Holds())
				return;
		}

		await _facts.ReadAfreshAsync(stopping).ConfigureAwait(false);

		_house.CameUp(house, _registry);
		_cameUp();

		using IDisposable watching = house
			.StateAllChanges()
			.Where(change => change.EntityId() is { Length: > 0 } entityId && _house.Watches(entityId))
			.Subscribe(_ => _connection.Changed(), _ => { }, () => { });

		_logger.LogInformation(
			"The entity model is up, with {Count} entities and the registries behind them.",
			house.GetAllEntities().Count());

		// The house has been read, so a pass may now run on it.
		_connection.Changed();

		while (Holds())
		{
			await _registry.ReadWhenDueAsync(stopping).ConfigureAwait(false);
			await _facts.ReadWhenDueAsync(stopping).ConfigureAwait(false);
			await Task.Delay(BetweenLooks, stopping).ConfigureAwait(false);
		}
	}

	// Polled, not awaited on an event: one event covers both directions, so a missed edge would leave the model
	// down for the life of the connection.
	private static async Task<bool> UntilAsync(Func<bool> ready, CancellationToken stopping)
	{
		while (!ready())
			if (!await PausedAsync(BetweenLooks, stopping).ConfigureAwait(false))
				return false;

		return true;
	}

	private static async Task<bool> PausedAsync(TimeSpan pause, CancellationToken stopping)
	{
		try
		{
			await Task.Delay(pause, stopping).ConfigureAwait(false);

			return true;
		}
		catch (OperationCanceledException)
		{
			return false;
		}
	}
}
