using Adaptive.Controls;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>Presses that come faster than the page answers.</summary>
public sealed class HeldNumberTests
{
	private readonly HeldNumber _held = new();
	private double _page = 20;

	[Fact]
	public async Task Five_presses_before_the_page_answers_give_five_steps_each_reported()
	{
		TaskCompletionSource answer = new();
		List<double> reported = [];
		List<Task> presses = [];

		for (int press = 0; press < 5; press++)
		{
			double next = _held.Shown(_page) + 1;

			presses.Add(_held.Ask(next, async () =>
			{
				reported.Add(next);
				await answer.Task;
				_page = next;
			}));
		}

		Assert.Equal([21, 22, 23, 24, 25], reported);
		Assert.Equal(25, _held.Shown(_page));

		answer.SetResult();
		await Task.WhenAll(presses);

		Assert.Equal(25, _page);
		Assert.False(_held.IsHeld);
	}

	[Fact]
	public async Task A_page_that_refuses_gets_its_own_number_back()
	{
		TaskCompletionSource answer = new();
		Task press = _held.Ask(21, () => answer.Task);

		Assert.Equal(21, _held.Shown(_page));

		answer.SetResult();
		await press;

		Assert.Equal(20, _held.Shown(_page));
	}

	[Fact]
	public async Task A_page_that_fails_gets_its_own_number_back()
	{
		await Assert.ThrowsAsync<InvalidOperationException>(() => _held.Ask(21, () => throw new InvalidOperationException()));

		Assert.Equal(20, _held.Shown(_page));
	}

	[Fact]
	public async Task A_new_number_from_the_page_wins_when_nothing_is_under_way()
	{
		await _held.Ask(21, () => Task.CompletedTask);

		Assert.Equal(17, _held.Shown(17));
	}
}
