using System.Globalization;

using Microsoft.Extensions.Localization;

namespace Adaptive.Activity;

/// <param name="Count">How many of the reports the item filter left, not of the whole record.</param>
public sealed record ActivityFilterChip(string Id, string Label, string Title, int Count, bool IsOn);

public sealed record ActivityDay(DateOnly Day, string Heading, IReadOnlyList<ActivityReport> Reports);

/// <summary>An item in the page's filter: the key it is chosen by, and the name it is shown under.</summary>
public sealed record ActivityItemOption(string Id, string Name);

/// <summary>What the activity page decides about a list of reports.</summary>
public static class ActivityView
{
	public const string AllItems = "";

	public static IReadOnlyList<ActivityReport> OfItem(IEnumerable<ActivityReport> reports, string? itemId)
	{
		ArgumentNullException.ThrowIfNull(reports);

		return string.IsNullOrEmpty(itemId)
			? [.. reports]
			: [.. reports.Where(report => string.Equals(report.ItemId, itemId, StringComparison.Ordinal))];
	}

	/// <summary>The items that have reported, each under the name it reported most recently, sorted by name.</summary>
	public static IReadOnlyList<ActivityItemOption> Items(IEnumerable<ActivityReport> reports)
	{
		ArgumentNullException.ThrowIfNull(reports);

		Dictionary<string, ActivityItemOption> byId = new(StringComparer.Ordinal);

		foreach (ActivityReport report in reports.OrderBy(report => report.Sequence))
			if (report.ItemId is { Length: > 0 } id)
				byId[id] = new ActivityItemOption(id, report.Item is { Length: > 0 } name ? name : id);

		return [.. byId.Values.OrderBy(option => option.Name, StringComparer.CurrentCulture)];
	}

	public static IReadOnlyList<ActivityReport> InCategories(IEnumerable<ActivityReport> reports, IReadOnlySet<string> chosen)
	{
		ArgumentNullException.ThrowIfNull(reports);
		ArgumentNullException.ThrowIfNull(chosen);

		return [.. reports.Where(report => chosen.Contains(report.Category))];
	}

	/// <summary>Every category is offered, including the ones holding nothing.</summary>
	public static IReadOnlyList<ActivityFilterChip> Chips(
		IEnumerable<ActivityReport> reports, IReadOnlyList<ActivityCategory> categories, IReadOnlySet<string> chosen)
	{
		ArgumentNullException.ThrowIfNull(reports);
		ArgumentNullException.ThrowIfNull(categories);
		ArgumentNullException.ThrowIfNull(chosen);

		Dictionary<string, int> counts = reports.CountBy(report => report.Category, StringComparer.Ordinal).ToDictionary(StringComparer.Ordinal);

		return
		[
			.. categories.Select(category => new ActivityFilterChip(
				category.Id, category.Label, category.Title, counts.GetValueOrDefault(category.Id), chosen.Contains(category.Id)))
		];
	}

	/// <summary>Cuts reports into the household's days, keeping the order they came in.</summary>
	public static IReadOnlyList<ActivityDay> GroupByDay(
		IEnumerable<ActivityReport> reports, DateTimeOffset now, TimeZoneInfo zone, IStringLocalizer<ActivityStrings> words)
	{
		ArgumentNullException.ThrowIfNull(reports);
		ArgumentNullException.ThrowIfNull(zone);
		ArgumentNullException.ThrowIfNull(words);

		DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

		DateOnly today = DayOf(now);
		List<ActivityDay> days = [];
		List<ActivityReport> current = [];
		DateOnly day = default;

		foreach (ActivityReport report in reports)
		{
			if (current.Count > 0 && DayOf(report.At) != day)
			{
				days.Add(new ActivityDay(day, DayHeading(day, today, words), current));
				current = [];
			}

			day = DayOf(report.At);
			current.Add(report);
		}

		if (current.Count > 0)
			days.Add(new ActivityDay(day, DayHeading(day, today, words), current));

		return days;
	}

	/// <summary>Only today and yesterday have a name.</summary>
	public static string DayHeading(DateOnly day, DateOnly today, IStringLocalizer<ActivityStrings> words)
	{
		ArgumentNullException.ThrowIfNull(words);

		return (today.DayNumber - day.DayNumber) switch
		{
			0 => words["Today"],
			1 => words["Yesterday"],
			_ => day.ToString("dddd d MMMM", CultureInfo.CurrentCulture)
		};
	}
}
