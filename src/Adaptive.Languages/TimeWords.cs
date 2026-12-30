using System.Globalization;

using Microsoft.Extensions.Localization;

namespace Adaptive.Languages;

/// <summary>Moments as a person reads them: how long ago, how long until, and the household's wall clock.</summary>
public sealed class TimeWords(TimeZoneInfo zone, TimeProvider time, IStringLocalizer<LanguagesStrings> words)
{
	/// <summary>How long ago <paramref name="at"/> was, in whole units rounded down.</summary>
	public string Ago(DateTimeOffset at)
	{
		TimeSpan span = time.GetUtcNow() - at;

		if (span < TimeSpan.FromSeconds(10))
			return words["JustNow"];
		if (span < TimeSpan.FromMinutes(1))
			return words["SecondsAgo", (int)span.TotalSeconds];
		if (span < TimeSpan.FromHours(1))
			return words["MinutesAgo", (int)span.TotalMinutes];
		if (span < TimeSpan.FromDays(1))
			return span.Minutes == 0 ? words["HoursAgo", (int)span.TotalHours] : words["HoursMinutesAgo", (int)span.TotalHours, span.Minutes];

		return (int)span.TotalDays == 1 ? words["DayAgo"] : words["DaysAgo", (int)span.TotalDays];
	}

	/// <summary>How long until <paramref name="due"/>, never negative.</summary>
	public string In(DateTimeOffset due)
	{
		TimeSpan span = due - time.GetUtcNow();

		if (span <= TimeSpan.Zero)
			return words["AnyMoment"];
		if (span < TimeSpan.FromMinutes(2))
			return words["InSeconds", (int)span.TotalSeconds];
		if (span < TimeSpan.FromHours(1))
			return words["InMinutes", (int)span.TotalMinutes];

		return span.Minutes == 0 ? words["InHours", (int)span.TotalHours] : words["InHoursMinutes", (int)span.TotalHours, span.Minutes];
	}

	/// <summary>The household's wall clock at <paramref name="at"/>, 24 hours, to the minute.</summary>
	public string Clock(DateTimeOffset at) => Written(at, "HH:mm");

	/// <summary>As <see cref="Clock"/>, with seconds.</summary>
	public string ClockWithSeconds(DateTimeOffset at) => Written(at, "HH:mm:ss");

	private string Written(DateTimeOffset at, string format) => at.TimeIn(zone).ToString(format, CultureInfo.CurrentCulture);
}
