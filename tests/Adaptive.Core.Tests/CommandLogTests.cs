using Adaptive.Logging;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class CommandLogTests : IDisposable
{
	private readonly TemporaryFolder _folder = new();

	public void Dispose() => _folder.Dispose();

	[Fact]
	public void A_line_is_written_only_while_the_switch_is_on_and_its_shape_does_not_move()
	{
		bool on = false;
		RoomCommandLog room = new CommandLog(_folder.Path, () => on, NullLogger.Instance).For(
			"Room/1", "First\nroom", () => new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)), () => new CommandContext("Schedule", null));

		room.Write("switch.example", "turn_on");
		on = true;
		room.Write("switch.example", "set_value", [new("value", 20.5), new("left_out", null), new("list", new[] { 1, 2 })]);
		room.WriteFailure("switch.example", "turn_off", null, new InvalidOperationException());

		Assert.Equal(
			"# First room\n"
			+ "2026-01-02T03:04:05.000+01:00 reason=Schedule state=none action=set_value value=20.5 list=1,2 outcome=sent\n"
			+ "2026-01-02T03:04:05.000+01:00 reason=Schedule state=none action=turn_off outcome=failed exception=InvalidOperationException\n",
			File.ReadAllText(Path.Combine(_folder.Path, "room_1", "switch.example.log")));
	}
}
