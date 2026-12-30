using Adaptive.Controls;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>What a picker lists, and what it says of a choice that is not in the list.</summary>
public sealed class PickListTests
{
	private static readonly IReadOnlyList<PickOption> Options =
	[
		new("light.example_1", "Lamp 1"),
		new("light.example_2", "Lamp 2", "room_b", "Room B"),
		new("light.example_3", "Ceiling", "room_a", "Room A"),
		new("light.example_4", "Lamp 4", "room_b", "Room B")
	];

	[Fact]
	public void The_current_group_comes_first_then_the_order_offered_and_those_in_no_group_last()
	{
		Assert.Equal(["Room B", "Room A", "Other"], PickList.Groups(Options, "Other").Select(group => group.Title));

		IReadOnlyList<PickGroup> groups = PickList.Groups(Options, "Other", currentGroupId: "room_a");

		Assert.Equal(["Room A", "Room B", "Other"], groups.Select(group => group.Title));
		Assert.Equal(["light.example_2", "light.example_4"], groups[1].Options.Select(option => option.Id));
	}

	[Fact]
	public void Without_groups_there_is_no_heading()
	{
		Assert.Null(Assert.Single(PickList.Groups([Options[0]], "Other")).Title);
	}

	[Theory]
	[InlineData("ceil", "light.example_3")]
	[InlineData("lamp room", "light.example_2", "light.example_4")]
	[InlineData("EXAMPLE_1", "light.example_1")]
	[InlineData("room example_4 lamp", "light.example_4")]
	[InlineData("ceiling lamp")]
	public void Every_word_is_looked_for_in_the_name_the_group_and_the_id(string search, params string[] found)
	{
		Assert.Equal(found, PickList.Groups(Options, "Other", search).SelectMany(group => group.Options).Select(option => option.Id));
	}

	[Fact]
	public void The_first_rows_keep_their_headings()
	{
		IReadOnlyList<PickGroup> first = PickList.First(PickList.Groups(Options, "Other"), 3);

		Assert.Equal(["Room B", "Room A"], first.Select(group => group.Title));
		Assert.Equal(1, PickList.First(first, 1).Sum(group => group.Options.Count));
	}

	[Fact]
	public void An_id_no_list_has_is_gone_unless_the_lookup_knows_it_or_there_is_no_list_to_go_by()
	{
		Assert.False(PickList.IsGone("light.example_1", Options, null));
		Assert.True(PickList.IsGone("light.removed", Options, null));
		Assert.True(PickList.IsGone("light.removed", Options, new PickLookup(id => id, _ => false)));
		Assert.False(PickList.IsGone("light.removed", Options, PickLookup.Ids));
		Assert.False(PickList.IsGone("light.removed", [], null));
		Assert.Equal("light.removed", PickList.NameOf("light.removed", Options, null));
	}
}
