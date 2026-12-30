using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace Adaptive.Controls;

/// <summary>A change on its way out of the app, one at a time: whether it is waiting, and why the last one failed.</summary>
/// <remarks>Run it from an event handler of the component, which is then drawn again both when the wait starts and when it ends.</remarks>
public class Sending(IStringLocalizer<ControlsStrings> words, ILogger logger)
{
	/// <summary>Whether an answer is awaited. The control ignores presses meanwhile, and is not disabled: that loses the focus.</summary>
	public bool IsRunning { get; private set; }

	/// <summary>Why the last attempt was refused or failed. It stands until the next attempt.</summary>
	public string? Error { get; private set; }

	/// <summary>Sends, unless something is being sent already.</summary>
	/// <param name="send">Gives <c>null</c> when taken, or the text of the refusal.</param>
	/// <returns>Whether it was sent and taken.</returns>
	public async Task<bool> Run(Func<Task<string?>> send)
	{
		ArgumentNullException.ThrowIfNull(send);

		if (IsRunning)
			return false;

		IsRunning = true;
		Error = null;

		try
		{
			Error = await send();
		}
		catch (Exception e)
		{
			// The page's own code, which may fail in any way; let through, it would end the page.
			logger.LogError(e, "A change could not be sent.");
			Error = words["SendFailed"];
		}
		finally
		{
			IsRunning = false;
		}

		return Error is null;
	}
}

/// <summary>A <see cref="Sending"/> that shows the new value while it waits.</summary>
public sealed class Sending<TValue>(IStringLocalizer<ControlsStrings> words, ILogger logger) : Sending(words, logger)
{
	private TValue? _sent;

	/// <summary>The value to draw: the one being sent while it waits, otherwise the page's.</summary>
	public TValue Shown(TValue page) => IsRunning ? _sent! : page;

	/// <summary>Sends a value, unless one is being sent already.</summary>
	/// <returns>Whether it was sent and taken.</returns>
	public Task<bool> Run(TValue value, Func<TValue, Task<string?>> send)
	{
		ArgumentNullException.ThrowIfNull(send);

		if (IsRunning)
			return Task.FromResult(false);

		_sent = value;

		return Run(() => send(value));
	}
}
