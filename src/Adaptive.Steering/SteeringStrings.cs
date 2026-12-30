namespace Adaptive.Steering;

/// <summary>What these parts say to a person, in the languages beside this file.</summary>
public sealed class SteeringStrings;

/// <summary>Every text of the library, so that none of them is looked up anywhere else.</summary>
internal sealed class SteeringWords(IStringLocalizer<SteeringStrings> words)
{
	public SteeringReason MasterOff => new("master_off", () => words["MasterOff"]);

	public SteeringReason ItemOff => new("item_off", () => words["ItemOff"]);

	public SteeringReason NoConnection => new("no_connection", () => words["NoConnection"]);

	public SteeringReason NotReporting => new("not_reporting", () => words["NotReporting"]);

	public SteeringReason HeldUntil(Func<string> until) => new("held_until", () => words["HeldUntil", until()]);

	public SteeringReason Held => new("held", () => words["Held"]);

	public SteeringReason Released => new("released", () => words["Released"]);

	public string NotFollowingTitle => words["NotFollowingTitle"];

	public string NotFollowingHeading => words["NotFollowingHeading"];

	public string NotFollowing(string device, string since) => words["NotFollowing", device, since];

	public string NotFollowingSaid(string device, string since, string said) => words["NotFollowingSaid", device, since, said];

	public string OnButNoPower(string device) => words["OnButNoPower", device];

	public string OffButPower(string device) => words["OffButPower", device];
}
