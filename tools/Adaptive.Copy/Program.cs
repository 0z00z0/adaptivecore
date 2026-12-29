using Adaptive.Copy;

const string Usage = """
	copy  <folder in the app> --from <tag or commit> <project> [<project> ...]
	check <folder in the app>

	Example: copy C:\source\example\example\addon\src\AdaptiveCore --from v0.1.0 Adaptive.Hosting
	""";

try
{
	switch (args)
	{
		case ["copy", string folder, "--from", string from, _, ..]:
			CopyResult copied = CoreCopy.Copy(Repository(), from, folder, args[4..]);
			Console.WriteLine($"{copied.Files} files from {copied.Commit}: {string.Join(", ", copied.Projects)}.");

			return 0;

		case ["check", string folder]:
			IReadOnlyList<string> differences = CoreCopy.Check(folder);

			foreach (string difference in differences)
				Console.Error.WriteLine(difference);

			Console.WriteLine(differences.Count == 0 ? "The copy is as it was taken." : $"{differences.Count} difference(s).");

			return differences.Count == 0 ? 0 : 1;

		default:
			Console.Error.WriteLine(Usage);

			return 2;
	}
}
catch (CopyRefusedException refused)
{
	Console.Error.WriteLine(refused.Message);

	return 1;
}

// The clone this tool was built from.
static string Repository()
{
	for (DirectoryInfo? at = new(AppContext.BaseDirectory); at is not null; at = at.Parent)
		if (File.Exists(Path.Combine(at.FullName, "AdaptiveCore.slnx")))
			return at.FullName;

	throw new CopyRefusedException("The tool runs from a clone of adaptivecore.");
}
