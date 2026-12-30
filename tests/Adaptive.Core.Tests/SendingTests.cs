using Adaptive.Controls;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>What a control shows while a change is on its way, and after it was taken, refused or lost.</summary>
public sealed class SendingTests : IDisposable
{
	private readonly ServiceProvider _services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
	private readonly Sending<int> _sending;

	public SendingTests() => _sending = new Sending<int>(Words, NullLogger.Instance);

	private IStringLocalizer<ControlsStrings> Words => _services.GetRequiredService<IStringLocalizer<ControlsStrings>>();

	public void Dispose() => _services.Dispose();

	[Fact]
	public async Task A_refusal_gives_the_old_value_and_its_text()
	{
		TaskCompletionSource<string?> answer = new();
		Task<bool> run = _sending.Run(2, _ => answer.Task);

		Assert.True(_sending.IsRunning);
		Assert.Equal(2, _sending.Shown(1));

		answer.SetResult("Refused");

		Assert.False(await run);
		Assert.False(_sending.IsRunning);
		Assert.Equal(1, _sending.Shown(1));
		Assert.Equal("Refused", _sending.Error);
	}

	[Fact]
	public async Task A_second_press_while_one_runs_sends_nothing()
	{
		TaskCompletionSource<string?> answer = new();
		List<int> sent = [];

		Task<string?> Send(int value)
		{
			sent.Add(value);

			return answer.Task;
		}

		Task<bool> first = _sending.Run(2, Send);
		Task<bool> second = _sending.Run(3, Send);

		Assert.Equal([2], sent);
		Assert.Equal(2, _sending.Shown(1));

		answer.SetResult(null);

		Assert.True(await first);
		Assert.False(await second);
	}

	[Fact]
	public async Task A_press_without_a_value_is_ignored_too_while_one_runs()
	{
		TaskCompletionSource<string?> answer = new();
		Sending sending = new(Words, NullLogger.Instance);
		int sent = 0;

		Task<string?> Send()
		{
			sent++;

			return answer.Task;
		}

		Task<bool> first = sending.Run(Send);
		Task<bool> second = sending.Run(Send);

		Assert.Equal(1, sent);

		answer.SetResult(null);

		Assert.True(await first);
		Assert.False(await second);
	}

	[Fact]
	public async Task An_exception_gives_the_library_s_text()
	{
		Assert.False(await _sending.Run(2, _ => throw new InvalidOperationException("Internal")));

		Assert.Equal(Words["SendFailed"], _sending.Error);
		Assert.False(Words["SendFailed"].ResourceNotFound);
		Assert.Equal(1, _sending.Shown(1));
	}

	[Fact]
	public async Task The_next_attempt_clears_the_error()
	{
		await _sending.Run(2, _ => Task.FromResult<string?>("Refused"));

		TaskCompletionSource<string?> answer = new();
		Task<bool> run = _sending.Run(2, _ => answer.Task);

		Assert.Null(_sending.Error);

		answer.SetResult(null);

		Assert.True(await run);
		Assert.Null(_sending.Error);
	}
}
