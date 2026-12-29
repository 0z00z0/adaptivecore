namespace Adaptive.Core.Tests;

internal sealed class TemporaryFolder : IDisposable
{
	public string Path { get; } = Directory.CreateTempSubdirectory("adaptive-core-").FullName;

	public string File(string name) => System.IO.Path.Combine(Path, name);

	public void Dispose()
	{
		// Git marks its own files read-only, which Windows will not delete.
		foreach (string file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
			System.IO.File.SetAttributes(file, FileAttributes.Normal);

		Directory.Delete(Path, recursive: true);
	}
}
