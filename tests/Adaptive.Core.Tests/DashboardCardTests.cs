using System.Text.Json;

using Adaptive.Card;
using Adaptive.HomeAssistant;
using Adaptive.Hosting;

using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class DashboardCardTests
{
	private const string Name = "Item's #1 æ </script>";

	private const string Ours = "data:text/javascript;charset=utf-8;adaptive=adaptive-example,";

	private readonly List<ResourceCommand> _written = [];
	private readonly List<object> _held = [new { id = "other", type = "module", url = "data:text/javascript;charset=utf-8;adaptive=adaptive-other,x" }];

	[Fact]
	public void The_address_carries_the_apps_own_texts_unharmed()
	{
		string address = Address("first");

		Assert.StartsWith(Ours, address, StringComparison.Ordinal);
		Assert.DoesNotContain('#', address);

		string script = Uri.UnescapeDataString(address[Ours.Length..]);
		string settings = script.Split('\n').Single(line => line.StartsWith("const settings = ", StringComparison.Ordinal));
		using JsonDocument read = JsonDocument.Parse(settings["const settings = ".Length..].TrimEnd().TrimEnd(';'));

		Assert.Equal(Name, read.RootElement.GetProperty("texts").GetProperty("en-GB").GetProperty("name").GetString());
		Assert.NotEqual(address, Address("second"));
	}

	[Fact]
	public async Task One_entry_is_created_then_only_updated_and_another_apps_is_left_alone()
	{
		string address = Ours + "one";
		CardInstaller installer = new(Send, _ => Task.FromResult<string?>(address), "adaptive-example");

		await installer.UpdateAsync(TestContext.Current.CancellationToken);
		Assert.Empty(_written);

		await installer.AddAsync(TestContext.Current.CancellationToken);
		Assert.Equal("lovelace/resources/create", Assert.Single(_written).Type);

		_held.Add(new { id = "own", type = "module", url = address });
		await installer.AddAsync(TestContext.Current.CancellationToken);
		Assert.Single(_written);

		address = Ours + "two";
		await installer.UpdateAsync(TestContext.Current.CancellationToken);
		Assert.Equal(("lovelace/resources/update", "own", address), (_written[1].Type, _written[1].ResourceId, _written[1].Url));

		await installer.RemoveAsync(TestContext.Current.CancellationToken);
		Assert.Equal(("lovelace/resources/delete", "own"), (_written[2].Type, _written[2].ResourceId));
		Assert.Equal(3, _written.Count);
	}

	private Task<ReplyFromTheCore> Send(ResourceCommand command, CancellationToken token)
	{
		if (command.Type != "lovelace/resources")
			_written.Add(command);

		return Task.FromResult(new ReplyFromTheCore(true, null, null) { Result = JsonSerializer.SerializeToElement(_held) });
	}

	private static string Address(string description) => CardScript.Build(
		"00000000_adaptive_example",
		new AdaptiveAppSettings { Name = "Adaptive Example", Slug = "adaptive-example", DocumentPath = "example.json" },
		new DashboardCardSettings
		{
			ElementType = "adaptive-example-card",
			Name = () => Name,
			Description = () => description,
			ItemLabel = () => "Item",
			Items = _ => []
		},
		new StringLocalizer<CardStrings>(new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance)));
}
