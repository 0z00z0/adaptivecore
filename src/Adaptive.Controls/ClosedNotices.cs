namespace Adaptive.Controls;

/// <summary>The messages closed during this visit, known by what caused them.</summary>
/// <remarks>The layout holds one and hands it down, since it lives as long as the visit does.</remarks>
public sealed class ClosedNotices
{
	private readonly HashSet<string> _causes = new(StringComparer.Ordinal);

	public bool IsClosed(string cause) => _causes.Contains(cause);

	public void Close(string cause) => _causes.Add(cause);

	/// <summary>The cause no longer stands, so the message is shown if it comes back.</summary>
	public void Forget(string cause) => _causes.Remove(cause);
}
