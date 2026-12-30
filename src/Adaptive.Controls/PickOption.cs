namespace Adaptive.Controls;

/// <summary>One thing to pick: an entity, a room or a label.</summary>
/// <param name="Id">What is stored, and the only thing it is known by.</param>
/// <param name="Name">What a person reads.</param>
/// <param name="GroupId">What it is listed under: an entity's room, a room's floor.</param>
/// <param name="GroupName">The group's name, shown and searched.</param>
/// <param name="Note">The app's line under the name, such as that a room lacks something.</param>
public sealed record PickOption(string Id, string Name, string? GroupId = null, string? GroupName = null, string? Note = null);

/// <summary>Options under one heading. No <paramref name="Id"/> is those in no group; no <paramref name="Title"/> is no heading.</summary>
public sealed record PickGroup(string? Id, string? Title, IReadOnlyList<PickOption> Options);
