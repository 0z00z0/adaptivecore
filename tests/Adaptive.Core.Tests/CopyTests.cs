using System.Diagnostics;

using Adaptive.Copy;

using Xunit;

namespace Adaptive.Core.Tests;

/// <summary>A copy is whole, comes from the commit, and any change to it is found.</summary>
public sealed class CopyTests : IDisposable
{
	private readonly TemporaryFolder _core = new();
	private readonly TemporaryFolder _app = new();

	public CopyTests()
	{
		Put("LICENSE", "licence\n");
		Put("src/Directory.Build.props", "<Project />\n");
		Put("src/AdaptiveApp.targets", "<Project />\n");
		Put("packaging/check-the-build-context.sh", "true\n");
		Put("src/One/One.csproj", """<Project><ItemGroup><ProjectReference Include="..\Two\Two.csproj" /></ItemGroup></Project>""");
		Put("src/One/One.cs", "// one\n");
		Put("src/Two/Two.csproj", "<Project />");
		Put("src/Three/Three.csproj", "<Project />");

		Git("init", "-q");
		Git("add", "LICENSE", "src", "packaging");
		Git("-c", "user.name=test", "-c", "user.email=test@example.com", "commit", "-q", "-m", "test");

		Put("src/One/One.cs", "// not committed\n");
	}

	private string Copy => _app.File("AdaptiveCore");

	public void Dispose()
	{
		_core.Dispose();
		_app.Dispose();
	}

	[Fact]
	public void A_copy_holds_the_committed_files_and_what_they_reference()
	{
		CopyResult result = CoreCopy.Copy(_core.Path, "HEAD", Copy, ["One"]);

		Assert.Equal(["One", "Two"], result.Projects);
		Assert.Equal("// one\n", File.ReadAllText(Path.Combine(Copy, "One", "One.cs")));
		Assert.True(File.Exists(Path.Combine(Copy, "LICENSE")));
		Assert.True(File.Exists(Path.Combine(Copy, "AdaptiveApp.targets")));
		Assert.False(Directory.Exists(Path.Combine(Copy, "Three")));
		Assert.Empty(CoreCopy.Check(Copy));
	}

	[Fact]
	public void Every_kind_of_local_difference_is_found_and_stops_the_next_copy()
	{
		CoreCopy.Copy(_core.Path, "HEAD", Copy, ["One"]);
		Directory.CreateDirectory(Path.Combine(Copy, "One", "bin"));
		File.WriteAllText(Path.Combine(Copy, "One", "bin", "built.dll"), "");
		Assert.Empty(CoreCopy.Check(Copy));

		File.AppendAllText(Path.Combine(Copy, "One", "One.cs"), " ");
		File.Delete(Path.Combine(Copy, "Two", "Two.csproj"));
		File.WriteAllText(Path.Combine(Copy, "One", "New.cs"), "");

		Assert.Equal(
			["added    One/New.cs", "changed  One/One.cs", "missing  Two/Two.csproj"],
			CoreCopy.Check(Copy).Order(StringComparer.Ordinal));
		Assert.Throws<CopyRefusedException>(() => CoreCopy.Copy(_core.Path, "HEAD", Copy, ["One"]));
	}

	[Fact]
	public void A_folder_that_is_not_a_copy_is_left_alone()
	{
		Directory.CreateDirectory(Copy);
		File.WriteAllText(Path.Combine(Copy, "own.cs"), "");

		Assert.Throws<CopyRefusedException>(() => CoreCopy.Copy(_core.Path, "HEAD", Copy, ["One"]));
		Assert.Throws<CopyRefusedException>(() => CoreCopy.Check(Copy));
	}

	private void Put(string path, string text)
	{
		string file = _core.File(path);
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		File.WriteAllText(file, text);
	}

	private void Git(params string[] arguments)
	{
		using Process git = Process.Start(new ProcessStartInfo("git", ["-c", "core.autocrlf=false", .. arguments]) { WorkingDirectory = _core.Path })!;
		git.WaitForExit();
		Assert.Equal(0, git.ExitCode);
	}
}
