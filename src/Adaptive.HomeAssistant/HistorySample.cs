namespace Adaptive.HomeAssistant;

/// <summary>A number at a moment, holding until the next one. <c>null</c> is a gap: nothing to draw.</summary>
public sealed record HistorySample(DateTimeOffset At, double? Value);

/// <summary>A state at a moment, holding until the next one. <c>null</c> is unavailable or unknown.</summary>
public sealed record HistoryState(DateTimeOffset At, string? State);
