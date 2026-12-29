namespace Adaptive.Core.Tests;

internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
	public DateTimeOffset Now { get; set; } = now;

	public override DateTimeOffset GetUtcNow() => Now;
}
