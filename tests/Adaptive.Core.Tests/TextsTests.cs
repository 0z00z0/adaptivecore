using System.Text.RegularExpressions;
using System.Xml.Linq;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>A key that is missing shows its own name on screen, and nothing else says so.</summary>
public sealed partial class TextsTests
{
	[Fact]
	public void Every_key_a_project_looks_up_is_in_both_of_its_language_files()
	{
		List<string> missing = [];
		string[] projects = [.. Directory.EnumerateDirectories(Path.Combine(Repository(), "src"))
			.Where(folder => Directory.EnumerateFiles(folder, "*Strings.resx").Any())];

		Assert.NotEmpty(projects);

		foreach (string project in projects)
		{
			string name = Path.GetFileName(project)["Adaptive.".Length..] + "Strings";

			string[] looked = [.. Directory.EnumerateFiles(project, "*", SearchOption.AllDirectories)
				.Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".razor", StringComparison.Ordinal))
				.SelectMany(file => Looked().Matches(File.ReadAllText(file)))
				.Select(match => match.Groups["key"].Value)
				.Distinct(StringComparer.Ordinal)];

			Assert.NotEmpty(looked);

			foreach (string file in new[] { name + ".resx", name + ".nb-NO.resx" })
			{
				HashSet<string> held = [.. XDocument.Load(Path.Combine(project, file)).Root!.Elements("data")
					.Select(data => data.Attribute("name")!.Value)];

				missing.AddRange(looked.Where(key => !held.Contains(key)).Select(key => $"{file}: {key}"));
			}
		}

		Assert.Empty(missing);
	}

	// A lookup by a literal, and the theme names, which are looked up from the list of themes.
	[GeneratedRegex("""(?:[Ww]ords\["|new\("[\w-]+", "(?=Theme))(?<key>\w+)""")]
	private static partial Regex Looked();

	private static string Repository()
	{
		for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
			if (File.Exists(Path.Combine(at.FullName, "AdaptiveCore.slnx")))
				return at.FullName;

		throw new InvalidOperationException("The tests run from a clone.");
	}
}
