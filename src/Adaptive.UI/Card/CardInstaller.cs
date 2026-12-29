using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

using Adaptive.HomeAssistant;
using Adaptive.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

using NetDaemon.Client.HomeAssistant.Model;
using NetDaemon.Client.Internal.HomeAssistant.Commands;

namespace Adaptive.UI;

public enum CardState
{
	Unknown,
	NotAdded,
	Added,

	/// <summary>Home Assistant keeps its dashboard resources in a file.</summary>
	Unavailable
}

/// <summary>Keeps the app's card among Home Assistant's dashboard resources. No other entry is touched.</summary>
public sealed class CardInstaller
{
	private const string Module = "module";

	private readonly Func<ResourceCommand, CancellationToken, Task<ReplyFromTheCore>> _send;
	private readonly Func<CancellationToken, Task<string?>> _address;
	private readonly string _prefix;

	// Listing and writing are one step, so two open pages cannot create two entries.
	private readonly SemaphoreSlim _one = new(1, 1);

	internal CardInstaller(
		Func<ResourceCommand, CancellationToken, Task<ReplyFromTheCore>> send,
		Func<CancellationToken, Task<string?>> address,
		string slug)
	{
		_send = send;
		_address = address;
		_prefix = CardScript.Prefix(slug);
	}

	public CardState State { get; private set; }

	// A host of pages has no connection, and the card is then never known.
	internal static CardInstaller For(IServiceProvider services)
	{
		AdaptiveAppSettings app = services.GetRequiredService<AdaptiveAppSettings>();
		CoreConnection? core = services.GetService<CoreConnection>();
		SupervisorSlug slug = new(services.GetRequiredService<ILogger<CardInstaller>>());

		return new CardInstaller(
			(command, token) => core is null
				? Task.FromResult(new ReplyFromTheCore(false, ReplyFromTheCore.NoConnection, null))
				: core.SendAsync(command, token),
			async token => core is not null && await slug.ReadAsync(token).ConfigureAwait(false) is { } own
				? CardScript.Build(
					own,
					app,
					services.GetRequiredService<DashboardCardSettings>(),
					services.GetRequiredService<IStringLocalizer<UiStrings>>())
				: null,
			app.Slug);
	}

	/// <summary>Reads what Home Assistant holds.</summary>
	public Task RefreshAsync(CancellationToken token = default) => LockedAsync(
		async () =>
		{
			Found(await OwnAsync(token).ConfigureAwait(false));

			return true;
		},
		token);

	/// <summary>Creates the app's entry, or brings the one there up to date.</summary>
	public Task<bool> AddAsync(CancellationToken token = default) => LockedAsync(
		async () =>
		{
			if (await _address(token).ConfigureAwait(false) is not { } address
				|| await OwnAsync(token).ConfigureAwait(false) is not { } own)
				return false;

			if (own.Count == 0)
				return await WriteAsync(new ResourceCommand("lovelace/resources/create") { ResType = Module, Url = address }, CardState.Added, token)
					.ConfigureAwait(false);

			return await BringUpToDateAsync(own[0], address, token).ConfigureAwait(false);
		},
		token);

	public Task<bool> RemoveAsync(CancellationToken token = default) => LockedAsync(
		async () =>
		{
			if (await OwnAsync(token).ConfigureAwait(false) is not { } own)
				return false;

			foreach ((string id, _, _) in own)
				if (!await WriteAsync(new ResourceCommand("lovelace/resources/delete") { ResourceId = id }, CardState.NotAdded, token).ConfigureAwait(false))
					return false;

			State = CardState.NotAdded;

			return true;
		},
		token);

	/// <summary>Updates the app's entry where it differs, so an app update reaches the card. Never creates one.</summary>
	internal Task<bool> UpdateAsync(CancellationToken token = default) => LockedAsync(
		async () =>
		{
			IReadOnlyList<(string Id, string Url, string? Type)>? own = await OwnAsync(token).ConfigureAwait(false);
			Found(own);

			return own is [var first, ..]
				&& await _address(token).ConfigureAwait(false) is { } address
				&& await BringUpToDateAsync(first, address, token).ConfigureAwait(false);
		},
		token);

	private async Task<T> LockedAsync<T>(Func<Task<T>> work, CancellationToken token)
	{
		await _one.WaitAsync(token).ConfigureAwait(false);

		try
		{
			return await work().ConfigureAwait(false);
		}
		finally
		{
			_one.Release();
		}
	}

	private void Found(IReadOnlyList<(string Id, string Url, string? Type)>? own)
	{
		if (own is { Count: > 0 })
			State = CardState.Added;
		else if (State != CardState.Unavailable)
			State = own is null ? CardState.Unknown : CardState.NotAdded;
	}

	private async Task<bool> BringUpToDateAsync((string Id, string Url, string? Type) entry, string address, CancellationToken token)
	{
		if (entry.Url == address && entry.Type is null or Module)
		{
			State = CardState.Added;

			return true;
		}

		return await WriteAsync(
			new ResourceCommand("lovelace/resources/update") { ResourceId = entry.Id, ResType = Module, Url = address }, CardState.Added, token)
			.ConfigureAwait(false);
	}

	private async Task<bool> WriteAsync(ResourceCommand command, CardState after, CancellationToken token)
	{
		ReplyFromTheCore reply = await _send(command, token).ConfigureAwait(false);

		if (reply.Succeeded)
			State = after;
		else if (reply.Code == "unknown_command")
			State = CardState.Unavailable;

		return reply.Succeeded;
	}

	// The app's own entries, or null where Home Assistant did not answer.
	private async Task<IReadOnlyList<(string Id, string Url, string? Type)>?> OwnAsync(CancellationToken token)
	{
		ReplyFromTheCore reply = await _send(new ResourceCommand("lovelace/resources"), token).ConfigureAwait(false);

		if (reply is not { Succeeded: true, Result: { ValueKind: JsonValueKind.Array } entries })
			return null;

		List<(string Id, string Url, string? Type)> own = [];

		foreach (JsonElement entry in entries.EnumerateArray())
		{
			if (entry.TryGetProperty("url", out JsonElement url) && url.GetString() is { } address
				&& address.StartsWith(_prefix, StringComparison.Ordinal)
				&& entry.TryGetProperty("id", out JsonElement id) && id.GetString() is { } key)
				own.Add((key, address, entry.TryGetProperty("type", out JsonElement type) ? type.GetString() : null));
		}

		return own;
	}

	// The Supervisor gives an app's slug a prefix of the installation's own, so it is asked, once.
	private sealed class SupervisorSlug(ILogger logger)
	{
		private static readonly HttpClient Supervisor = new() { Timeout = TimeSpan.FromSeconds(10) };

		private string? _slug;

		public async Task<string?> ReadAsync(CancellationToken token)
		{
			if (_slug is not null || CoreApi.SupervisorToken() is not { } secret)
				return _slug;

			try
			{
				using HttpRequestMessage request = new(HttpMethod.Get, "http://supervisor/addons/self/info");
				request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);

				using HttpResponseMessage response = await Supervisor.SendAsync(request, token).ConfigureAwait(false);
				response.EnsureSuccessStatusCode();

				using JsonDocument answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false));

				_slug = answer.RootElement.GetProperty("data").GetProperty("slug").GetString();
			}
			catch (Exception failure) when (failure is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
			{
				logger.LogWarning(failure, "The app's own slug could not be read, so the dashboard card cannot be added.");
			}

			return _slug;
		}
	}
}

/// <summary>Every message about dashboard resources: one type, so it is sent with all of its fields.</summary>
internal sealed record ResourceCommand : CommandMessage
{
	public ResourceCommand(string type) => Type = type;

	[JsonPropertyName("res_type")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? ResType { get; init; }

	[JsonPropertyName("url")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Url { get; init; }

	[JsonPropertyName("resource_id")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? ResourceId { get; init; }
}

/// <summary>Updates the card once per connection, when the house has been read.</summary>
internal sealed class KeepsTheCardCurrent(IServiceProvider services, CardInstaller installer, ILogger<KeepsTheCardCurrent> logger) : IHostedService
{
	private CoreConnection? _core;
	private int _done;

	public Task StartAsync(CancellationToken cancellationToken)
	{
		_core = services.GetService<CoreConnection>();

		if (_core is not null)
		{
			_core.SomethingChanged += Check;
			Check();
		}

		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken)
	{
		if (_core is not null)
			_core.SomethingChanged -= Check;

		return Task.CompletedTask;
	}

	private void Check()
	{
		if (_core is not { IsOpen: true } core)
			return;

		int connection = core.TimesOpened;

		if (Interlocked.Exchange(ref _done, connection) != connection)
			_ = UpdateAsync();
	}

	private async Task UpdateAsync()
	{
		try
		{
			await installer.UpdateAsync().ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			logger.LogWarning(failure, "The dashboard card could not be brought up to date.");
		}
	}
}
