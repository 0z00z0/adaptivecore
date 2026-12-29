namespace Adaptive.Activity;

/// <summary>One report and its sequence: from one, never reused, since a report's own moment does not order the record.</summary>
public sealed record ActivityEntry<TReport>(long Sequence, TReport Report);

/// <summary>The record as one consistent read: the entries, newest first, and the sequence reached at that instant.</summary>
public sealed record ActivityTimeline<TReport>(IReadOnlyList<ActivityEntry<TReport>> Entries, long Newest);

/// <summary>What the app has recently done, kept in order and bounded.</summary>
public sealed class ActivityRecord<TReport>
{
	private readonly IActivityJournal<TReport>? _journal;
	private readonly Lock _gate = new();
	private readonly Queue<ActivityEntry<TReport>> _entries;

	private long _sequence;

	/// <summary>Seeds the record from the journal. The journal is given the same capacity.</summary>
	public ActivityRecord(IActivityJournal<TReport>? journal = null, int capacity = 500)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

		_journal = journal;
		Capacity = capacity;
		_entries = new(capacity);

		foreach (ActivityEntry<TReport> entry in journal?.Load() ?? [])
		{
			_entries.Enqueue(entry);
			_sequence = entry.Sequence;

			if (_entries.Count > capacity)
				_entries.Dequeue();
		}
	}

	public int Capacity { get; }

	/// <summary>Newest first. Where <see cref="Newest"/> is wanted too, use <see cref="Read"/>.</summary>
	public IReadOnlyList<ActivityEntry<TReport>> Entries
	{
		get
		{
			lock (_gate)
				return [.. _entries.Reverse()];
		}
	}

	/// <summary>The sequence of the newest report recorded, or zero where nothing has been.</summary>
	public long Newest
	{
		get
		{
			lock (_gate)
				return _sequence;
		}
	}

	public int Count
	{
		get
		{
			lock (_gate)
				return _entries.Count;
		}
	}

	public bool IsEmpty => Count == 0;

	/// <summary>The record and the count that goes with it, under one lock.</summary>
	public ActivityTimeline<TReport> Read()
	{
		lock (_gate)
			return new ActivityTimeline<TReport>([.. _entries.Reverse()], _sequence);
	}

	/// <summary>Records one report, evicting the oldest once the record is full.</summary>
	public ActivityEntry<TReport> Record(TReport report)
	{
		ArgumentNullException.ThrowIfNull(report);

		ActivityEntry<TReport> entry;
		ActivityEntry<TReport>[] bounded;

		lock (_gate)
		{
			entry = new ActivityEntry<TReport>(++_sequence, report);
			_entries.Enqueue(entry);

			while (_entries.Count > Capacity)
				_entries.Dequeue();

			bounded = [.. _entries];
		}

		// Outside the lock: the journal only marks itself dirty, and that still should not hold up a reader.
		_journal?.TrySave(bounded);

		return entry;
	}
}
