namespace Adaptive.Hosting;

/// <summary>Opens a page to an account that may not change settings. Every other page is closed to it.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class OpenToEveryAccountAttribute : Attribute;
