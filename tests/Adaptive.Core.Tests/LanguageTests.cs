using System.Globalization;

using Adaptive.Languages;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>Time in words, names in a row, the wall clock across its changes, and the choice of a language.</summary>
public sealed class LanguageTests : IDisposable
{
	private static readonly DateTimeOffset Now = new(2027, 6, 15, 12, 0, 0, TimeSpan.Zero);
	private static readonly TimeZoneInfo Oslo = TimeZoneInfo.FindSystemTimeZoneById("Europe/Oslo");

	private readonly ServiceProvider _services = new ServiceCollection().AddLogging().AddLocalization().BuildServiceProvider();
	private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
	private readonly CultureInfo _shown = CultureInfo.CurrentUICulture;

	private IStringLocalizer<LanguagesStrings> Words => _services.GetRequiredService<IStringLocalizer<LanguagesStrings>>();

	public void Dispose()
	{
		(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (_culture, _shown);
		_services.Dispose();
	}

	[Theory]
	[InlineData(-60, "just now", "nå nettopp")]
	[InlineData(9.9, "just now", "nå nettopp")]
	[InlineData(10, "10 s ago", "for 10 s siden")]
	[InlineData(59.9, "59 s ago", "for 59 s siden")]
	[InlineData(60, "1 min ago", "for 1 min siden")]
	[InlineData(3599, "59 min ago", "for 59 min siden")]
	[InlineData(3600, "1 h ago", "for 1 h siden")]
	[InlineData(3659, "1 h ago", "for 1 h siden")]
	[InlineData(11100, "3 h 5 min ago", "for 3 h 5 min siden")]
	[InlineData(86399, "23 h 59 min ago", "for 23 h 59 min siden")]
	[InlineData(86400, "1 day ago", "for 1 dag siden")]
	[InlineData(172799, "1 day ago", "for 1 dag siden")]
	[InlineData(172800, "2 days ago", "for 2 dager siden")]
	public void How_long_ago(double seconds, string english, string norwegian) =>
		Both(words => words.Ago(Now.AddSeconds(-seconds)), english, norwegian);

	[Theory]
	[InlineData(-60, "any moment now", "når som helst")]
	[InlineData(0, "any moment now", "når som helst")]
	[InlineData(90, "in 90 s", "om 90 s")]
	[InlineData(119.9, "in 119 s", "om 119 s")]
	[InlineData(120, "in 2 min", "om 2 min")]
	[InlineData(3599, "in 59 min", "om 59 min")]
	[InlineData(3600, "in 1 h", "om 1 h")]
	[InlineData(11100, "in 3 h 5 min", "om 3 h 5 min")]
	[InlineData(90000, "in 25 h", "om 25 h")]
	public void How_long_until(double seconds, string english, string norwegian) =>
		Both(words => words.In(Now.AddSeconds(seconds)), english, norwegian);

	[Fact]
	public void The_clock_is_the_households() =>
		Both(words => words.Clock(Now.AddSeconds(5)) + " " + words.ClockWithSeconds(Now.AddSeconds(5)), "14:00 14:00:05", "14:00 14:00:05");

	[Theory]
	[InlineData(new string[0], "", "")]
	[InlineData(new[] { "A" }, "A", "A")]
	[InlineData(new[] { "A", "B" }, "A and B", "A og B")]
	[InlineData(new[] { "A", "B", "C" }, "A, B and C", "A, B og C")]
	public void Names_in_a_row(string[] names, string english, string norwegian)
	{
		Speak("en-GB");
		Assert.Equal(english, Words.InARow(names));
		Speak("nb-NO");
		Assert.Equal(norwegian, Words.InARow(names));
	}

	// In 2027 Oslo goes from 02:00 to 03:00 on 28 March, and from 03:00 back to 02:00 on 31 October.
	[Theory]
	[InlineData("2027-03-28T00:00:00Z", "02:30", "2027-03-28T03:00:00+02:00")]
	[InlineData("2027-03-28T01:00:00Z", "02:30", "2027-03-29T02:30:00+02:00")]
	[InlineData("2027-10-31T00:00:00Z", "02:30", "2027-10-31T02:30:00+02:00")]
	[InlineData("2027-10-31T00:30:00Z", "02:30", "2027-11-01T02:30:00+01:00")]
	[InlineData("2027-10-31T01:00:00Z", "02:30", "2027-11-01T02:30:00+01:00")]
	[InlineData("2027-10-31T02:00:00Z", "02:30", "2027-11-01T02:30:00+01:00")]
	[InlineData("2027-06-15T12:00:00Z", "07:00", "2027-06-16T07:00:00+02:00")]
	public void The_next_time_the_clock_shows_a_time(string now, string time, string next)
	{
		DateTimeOffset found = WallClock.Next(
			DateTimeOffset.Parse(now, CultureInfo.InvariantCulture), TimeOnly.Parse(time, CultureInfo.InvariantCulture), Oslo);

		Assert.Equal(next, found.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture));
	}

	[Fact]
	public void A_moment_has_the_zones_time_and_date()
	{
		DateTimeOffset late = new(2027, 6, 15, 23, 30, 0, TimeSpan.Zero);

		Assert.Equal(new TimeOnly(1, 30), late.TimeIn(Oslo));
		Assert.Equal(new DateOnly(2027, 6, 16), late.DayIn(Oslo));
	}

	[Theory]
	[InlineData("nn-NO", "nb-NO")]
	[InlineData("no", "nb-NO")]
	[InlineData("en-US", "en-GB")]
	[InlineData("de", null)]
	[InlineData(null, null)]
	public void The_closest_language(string? asked, string? held) =>
		Assert.Equal(held, LanguageMatch.Closest(asked, [new("en-GB"), new("nb-NO")])?.Name);

	[Fact]
	public void Both_languages_are_put_back_after_a_failure()
	{
		(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (new("en-GB"), new("de-DE"));
		string seen = string.Empty;

		Assert.Throws<InvalidOperationException>(() => InLanguage.Run<int>(new CultureInfo("nb-NO"), () =>
		{
			seen = CultureInfo.CurrentCulture.Name + " " + CultureInfo.CurrentUICulture.Name;
			throw new InvalidOperationException();
		}));

		Assert.Equal("nb-NO nb-NO", seen);
		Assert.Equal("en-GB", CultureInfo.CurrentCulture.Name);
		Assert.Equal("de-DE", CultureInfo.CurrentUICulture.Name);
	}

	private void Both(Func<TimeWords, string> say, string english, string norwegian)
	{
		TimeWords words = new(Oslo, new FixedTime(Now), Words);

		Speak("en-GB");
		Assert.Equal(english, say(words));
		Speak("nb-NO");
		Assert.Equal(norwegian, say(words));
	}

	private static void Speak(string language) =>
		CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
}
