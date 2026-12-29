using System.Reflection;

using Microsoft.AspNetCore.Components;

namespace Adaptive.Hosting;

/// <summary>Which pages an account without settings access may open: none that is not marked or listed.</summary>
internal static class PageAccess
{
	internal static bool IsOpen(Type page, IReadOnlyCollection<string> openAddresses) =>
		page.IsDefined(typeof(OpenToEveryAccountAttribute), inherit: false)
		|| Addresses(page).Any(address => openAddresses.Any(open => string.Equals(open.Trim('/'), address, StringComparison.OrdinalIgnoreCase)));

	// A closed start page would send an account without access to itself, for ever.
	internal static void RequireOpenStart(IEnumerable<Type> pages, IReadOnlyCollection<string> openAddresses)
	{
		if (pages.FirstOrDefault(page => Addresses(page).Contains("")) is { } start && !IsOpen(start, openAddresses))
			throw new InvalidOperationException(
				$"The start page {start.Name} is closed, so an account without settings access would be sent to it for ever. "
				+ "Mark it [OpenToEveryAccount], or list \"\" in AdaptiveRouter.OpenAddresses.");
	}

	private static IEnumerable<string> Addresses(Type page) =>
		page.GetCustomAttributes<RouteAttribute>(inherit: false).Select(route => route.Template.Trim('/'));
}
