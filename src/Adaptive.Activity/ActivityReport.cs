namespace Adaptive.Activity;

/// <summary>One report, already in words. <c>ItemId</c> is <c>null</c> for one about the whole house.</summary>
/// <param name="Sequence">From one, never reused: the order of the record.</param>
/// <param name="More">An explanation too long for the row, shown behind an (i).</param>
public sealed record ActivityReport(
	long Sequence,
	DateTimeOffset At,
	string? ItemId,
	string? Item,
	string? Address,
	string What,
	string? Why,
	string Category,
	string? More = null);

/// <summary>A kind of report, offered as a filter chip.</summary>
public sealed record ActivityCategory(string Id, string Label, string Title, bool StartsHidden = false);

/// <summary>The reports, newest first, and the sequence reached at that same instant.</summary>
public sealed record ActivityRead(IReadOnlyList<ActivityReport> Reports, long Newest);

public interface IActivitySource
{
	/// <summary>How many reports are kept.</summary>
	int Capacity { get; }

	/// <summary>The sequence of the newest report. Asked once a second, so it has to be cheap.</summary>
	long Newest { get; }

	/// <summary>Called on the page's own thread, so the reports are worded in its language.</summary>
	ActivityRead Read();
}
