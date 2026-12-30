namespace Adaptive.Notices;

/// <summary>What a notice is known by. The same id replaces it, so no word a person reads is part of it.</summary>
internal static class NoticeId
{
	private const string House = "house";

	public static string Of(string prefix, string kind, string? about)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(kind);

		return $"{prefix}{kind}_{(about is { Length: > 0 } ? about : House)}";
	}
}
