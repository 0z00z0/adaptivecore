using Adaptive.Storage;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>Two people saving at once: neither silently undoes the other.</summary>
public sealed class ConcurrentWriteTests : IDisposable
{
	private readonly TemporaryFolder _folder = new();
	private readonly JsonDocumentStore<Example> _store;

	public ConcurrentWriteTests() =>
		_store = new JsonDocumentStore<Example>(
			_folder.File("example.json"),
			() => new Example(),
			NullLogger.Instance,
			refuse: document => document.First < 0 ? "below zero" : null);

	public void Dispose() => _folder.Dispose();

	[Fact]
	public void The_second_of_two_pages_is_refused()
	{
		string stamp = _store.StampOf(_store.Read());

		Assert.Equal(DocumentWriteStatus.Written, _store.Write(new Example { First = 1 }, stamp).Status);
		Assert.Equal(DocumentWriteStatus.Conflicted, _store.Write(new Example { First = 2 }, stamp).Status);
		Assert.Equal(1, _store.Read().First);
	}

	[Fact]
	public void Two_pages_editing_different_parts_both_get_through()
	{
		Example shown = _store.Read();
		string first = _store.StampOf(shown.First);
		string second = _store.StampOf(shown.Second);

		Assert.True(_store.Change(document => document with { First = 1 }, first, document => document.First).Written);
		Assert.True(_store.Change(document => document with { Second = 2 }, second, document => document.Second).Written);
		Assert.Equal(new Example { First = 1, Second = 2 }, _store.Read());
	}

	[Fact]
	public async Task No_change_is_lost_among_many_writers()
	{
		await Task.WhenAll(Enumerable.Range(0, 40).Select(_ =>
			Task.Run(() => Assert.True(_store.Change(document => document with { First = document.First + 1 }).Written))));

		Assert.Equal(40, _store.Read().First);
	}

	[Fact]
	public void A_file_edited_outside_the_app_is_not_overwritten()
	{
		_store.Change(document => document with { First = 1 });
		string stamp = _store.StampOf(_store.Read());
		File.WriteAllText(_store.FilePath, """{ "First": 5 }""");

		Assert.Equal(DocumentWriteStatus.Conflicted, _store.Write(new Example { First = 2 }, stamp).Status);
		Assert.Equal(5, _store.Read().First);
	}

	[Fact]
	public void A_refused_document_never_reaches_the_file()
	{
		_store.Change(document => document with { First = 1 });

		Assert.Equal(DocumentWriteStatus.Refused, _store.Change(document => document with { First = -1 }).Status);
		Assert.Equal(1, _store.Read().First);
	}

	[Fact]
	public void A_damaged_file_is_answered_from_its_backup()
	{
		_store.Change(document => document with { First = 1 });
		_store.Change(document => document with { First = 2 });
		File.WriteAllText(_store.FilePath, "{ half");

		Assert.Equal(1, _store.Read().First);
	}

	[Fact]
	public void A_removed_choice_stays_removed()
	{
		_store.Change(document => document with { Choice = null });

		Assert.Null(_store.Read().Choice);
	}

	public sealed record Example
	{
		public string? Choice { get; init; } = "default";

		public int First { get; init; }

		public int Second { get; init; }
	}
}
