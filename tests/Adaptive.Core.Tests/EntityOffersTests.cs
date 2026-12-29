using System.Reflection;

using Adaptive.Pages;

using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>The registry fills after the pickers' first question, so an empty room table is never kept.</summary>
public sealed class EntityOffersTests
{
	[Fact]
	public void A_room_that_arrives_after_the_first_question_is_named_on_the_second()
	{
		Registry registry = Stand<IHaRegistry, Registry>(out IHaRegistry asRegistry);
		Stand<IHaContext, House>(out IHaContext house);
		EntityOffers offers = new(house, asRegistry);

		Assert.Null(Assert.Single(offers.InDomains("light")).AreaName);

		registry.Areas = [RoomA(house)];

		Assert.Equal("Room A", Assert.Single(offers.InDomains("light")).AreaName);
	}

	// HassModel builds an Area only itself, over an interface it does not publish.
	private static Area RoomA(IHaContext house)
	{
		ConstructorInfo built = typeof(Area).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
			.Single(constructor => constructor.GetParameters()[0].ParameterType.IsInterface);
		object navigator = DispatchProxy.Create(built.GetParameters()[0].ParameterType, typeof(Navigator));
		((Navigator)navigator).Listed = [new Entity(house, "light.example_1")];

		Area area = (Area)built.Invoke([navigator]);
		typeof(Area).GetProperty(nameof(Area.Id))!.SetValue(area, "room_a");
		typeof(Area).GetProperty(nameof(Area.Name))!.SetValue(area, "Room A");

		return area;
	}

	private static TStand Stand<T, TStand>(out T stand)
		where T : class
		where TStand : DispatchProxy
	{
		stand = DispatchProxy.Create<T, TStand>();
		return (TStand)(object)stand;
	}

	public class House : DispatchProxy
	{
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
			targetMethod!.Name == nameof(IHaContext.GetAllEntities)
				? (IReadOnlyList<Entity>)[new Entity((IHaContext)(object)this, "light.example_1")]
				: null;
	}

	public class Registry : DispatchProxy
	{
		public IReadOnlyCollection<Area> Areas { get; set; } = [];

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
			targetMethod!.Name switch
			{
				"get_Areas" => Areas,
				nameof(IHaRegistry.GetArea) => Areas.FirstOrDefault(area => area.Id == (string?)args![0]),
				_ => null
			};
	}

	public class Navigator : DispatchProxy
	{
		public Entity[] Listed { get; set; } = [];

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
			targetMethod!.ReturnType.IsAssignableFrom(typeof(Entity[])) ? Listed : null;
	}
}
