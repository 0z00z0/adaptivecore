namespace Adaptive.Controls;

/// <summary>One of the things that can be chosen.</summary>
/// <param name="Id">What the choice is known by; never shown.</param>
/// <param name="Text">What it says, in the reader's language.</param>
/// <param name="Why">Why it cannot be chosen now, or <c>null</c> where it can.</param>
public sealed record Choice(string Id, string Text, string? Why = null);
