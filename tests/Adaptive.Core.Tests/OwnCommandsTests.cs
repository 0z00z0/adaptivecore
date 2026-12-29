using Adaptive.HomeAssistant;

using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class OwnCommandsTests
{
	private const string Shared = "shared-user";

	private readonly FixedTime _time = new(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));

	[Fact]
	public void Only_what_was_declared_inside_its_window_is_the_apps_own_work()
	{
		OwnCommands commands = new(_time, Shared);
		StateChange on = Change("on");

		// The Supervisor's user alone is shared by every app.
		Assert.Equal(ChangeOrigin.Automation, commands.Classify(on));

		commands.ExpectState("light.example", "on");

		Assert.Equal(ChangeOrigin.Self, commands.Classify(on));
		Assert.Equal(ChangeOrigin.Automation, commands.Classify(Change("off")));

		_time.Now = _time.Now.AddSeconds(9);

		Assert.Equal(ChangeOrigin.Automation, commands.Classify(on));
	}

	private static StateChange Change(string state) => new(
		null!,
		null,
		new EntityState { EntityId = "light.example", State = state, Context = new Context { UserId = Shared } });
}
