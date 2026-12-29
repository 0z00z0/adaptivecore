using Adaptive.Activity;
using Adaptive.Storage;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Adaptive.Core.Tests;

public sealed class ActivityRecordTests : IDisposable
{
	private readonly TemporaryFolder _folder = new();

	public void Dispose() => _folder.Dispose();

	[Fact]
	public void A_restart_gets_the_newest_500_back_and_carries_the_numbering_on()
	{
		using (StateStoreRegistry registry = Registry())
		{
			ActivityRecord<string> record = Record(registry);

			for (int report = 1; report <= 501; report++)
				record.Record($"report {report}");

			Assert.Equal(500, record.Count);
			registry.FlushAll();
		}

		using StateStoreRegistry reopened = Registry();
		ActivityRecord<string> again = Record(reopened);

		Assert.Equal(500, again.Count);
		Assert.Equal(501, again.Newest);
		Assert.Equal(502, again.Record("one more").Sequence);
	}

	private StateStoreRegistry Registry() => new(_folder.File("app.json"), NullLogger<StateStoreRegistry>.Instance);

	private static ActivityRecord<string> Record(StateStoreRegistry registry) =>
		new(new ActivityJournal<string>(registry, TimeProvider.System, NullLogger.Instance, 500));
}
