using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace Adaptive.Copy;

public sealed class CopyRefusedException(string message) : Exception(message);

public sealed record CopyResult(string Commit, IReadOnlyList<string> Projects, int Files);

/// <summary>Copies whole projects out of a commit into an app, and tells whether the copy still is what was copied.</summary>
/// <remarks>Files come from git and not from the working tree, so what is uncommitted never reaches an app.</remarks>
public static class CoreCopy
{
	public const string ManifestName = "adaptivecore.json";

	private const string Source = "https://github.com/0z00z0/adaptivecore";
	private const string AttributesName = ".gitattributes";

	// The copy is compared byte for byte, so the app's repository must not convert its line endings.
	private const string Attributes = "* -text\n";

	// Beside the projects in every copy: what they build with, and the licence they are used under.
	private static readonly (string From, string To)[] Always =
	[
		("src/Directory.Build.props", "Directory.Build.props"),
		("src/AdaptiveApp.targets", "AdaptiveApp.targets"),
		("packaging/check-the-build-context.sh", "check-the-build-context.sh"),
		("LICENSE", "LICENSE")
	];

	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };

	private sealed record Manifest(string Source, string From, string Commit, IReadOnlyList<string> Projects, SortedDictionary<string, string> Files);

	/// <summary>Replaces the copy in <paramref name="folder"/> with the chosen projects and what they reference.</summary>
	/// <exception cref="CopyRefusedException">The commit or a project is unknown, or the standing copy has been changed.</exception>
	public static CopyResult Copy(string repository, string from, string folder, IReadOnlyList<string> projects)
	{
		string commit = Encoding.UTF8.GetString(Git(repository, "rev-parse", "--verify", "--end-of-options", from + "^{commit}")).Trim();

		string[] tracked = Encoding.UTF8.GetString(Git(repository, "ls-tree", "-r", "-z", "--name-only", commit))
			.Split('\0', StringSplitOptions.RemoveEmptyEntries);

		IReadOnlyList<string> whole = WithReferences(repository, commit, tracked, projects);

		SortedDictionary<string, byte[]> wanted = new(StringComparer.Ordinal) { [AttributesName] = Encoding.UTF8.GetBytes(Attributes) };

		foreach ((string source, string target) in Always)
			wanted[target] = Git(repository, "cat-file", "blob", $"{commit}:{source}");

		foreach (string project in whole)
			foreach (string path in tracked.Where(path => path.StartsWith($"src/{project}/", StringComparison.Ordinal)))
				wanted[path["src/".Length..]] = Git(repository, "cat-file", "blob", $"{commit}:{path}");

		Clear(folder);

		foreach ((string path, byte[] bytes) in wanted)
		{
			string file = Path.Combine(folder, path);
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllBytes(file, bytes);
		}

		Manifest manifest = new(
			Source, from, commit, whole,
			new SortedDictionary<string, string>(wanted.ToDictionary(file => file.Key, file => Hash(file.Value)), StringComparer.Ordinal));

		File.WriteAllText(Path.Combine(folder, ManifestName), JsonSerializer.Serialize(manifest, Json) + "\n");

		return new CopyResult(commit, whole, wanted.Count);
	}

	/// <summary>Every file changed, missing or added since the copy was taken. None means the copy is untouched.</summary>
	/// <exception cref="CopyRefusedException">There is no readable copy in <paramref name="folder"/>.</exception>
	public static IReadOnlyList<string> Check(string folder)
	{
		Manifest manifest = Read(folder);
		List<string> differences = [];

		foreach ((string path, string hash) in manifest.Files)
		{
			string file = Path.Combine(folder, path);

			if (!File.Exists(file))
				differences.Add($"missing  {path}");
			else if (Hash(File.ReadAllBytes(file)) != hash)
				differences.Add($"changed  {path}");
		}

		foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
		{
			string path = Path.GetRelativePath(folder, file).Replace('\\', '/');

			if (path != ManifestName && !IsBuildOutput(path) && !manifest.Files.ContainsKey(path))
				differences.Add($"added    {path}");
		}

		return differences;
	}

	// A project's own bin and obj, one level down. Deeper folders of those names would be source.
	private static bool IsBuildOutput(string path) => path.Split('/') is [_, "bin" or "obj", _, ..];

	private static void Clear(string folder)
	{
		if (!Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any())
			return;

		if (!File.Exists(Path.Combine(folder, ManifestName)))
			throw new CopyRefusedException($"{folder} holds files and is not a copy, so nothing was written.");

		if (Check(folder) is { Count: > 0 } differences)
			throw new CopyRefusedException(
				"The standing copy has been changed, so nothing was written. Move the change to adaptivecore, or restore the copy:\n"
				+ string.Join('\n', differences));

		foreach (string path in Read(folder).Files.Keys)
			File.Delete(Path.Combine(folder, path));
	}

	private static Manifest Read(string folder)
	{
		try
		{
			if (JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(Path.Combine(folder, ManifestName)), Json) is { Files.Count: > 0 } manifest)
				return manifest;
		}
		catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
		{
			throw new CopyRefusedException($"No readable {ManifestName} in {folder}: {failure.Message}");
		}

		throw new CopyRefusedException($"{ManifestName} in {folder} names no files.");
	}

	private static IReadOnlyList<string> WithReferences(string repository, string commit, string[] tracked, IReadOnlyList<string> asked)
	{
		SortedSet<string> found = new(StringComparer.Ordinal);
		Queue<string> waiting = new(asked);

		while (waiting.TryDequeue(out string? project))
		{
			if (found.Contains(project))
				continue;

			string path = $"src/{project}/{project}.csproj";

			if (!tracked.Contains(path))
				throw new CopyRefusedException($"There is no project {project} in {commit}.");

			found.Add(project);

			using MemoryStream text = new(Git(repository, "cat-file", "blob", $"{commit}:{path}"));

			foreach (XElement reference in XDocument.Load(text).Descendants("ProjectReference"))
				waiting.Enqueue(Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', '/')));
		}

		return [.. found];
	}

	private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

	private static byte[] Git(string repository, params string[] arguments)
	{
		ProcessStartInfo start = new("git")
		{
			WorkingDirectory = repository, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
		};

		foreach (string argument in arguments)
			start.ArgumentList.Add(argument);

		using Process git = Process.Start(start)!;
		Task<string> said = git.StandardError.ReadToEndAsync();
		using MemoryStream output = new();
		git.StandardOutput.BaseStream.CopyTo(output);
		git.WaitForExit();

		return git.ExitCode == 0
			? output.ToArray()
			: throw new CopyRefusedException($"git {string.Join(' ', arguments)} failed: {said.Result.Trim()}");
	}
}
