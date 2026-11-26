namespace Unclassified.TimeData.UnitTests.TestSupport;

/// <summary>
/// An IDisposable wrapper for a temporary directory that is automatically deleted when disposed.
/// </summary>
internal class TempDirectory : IDisposable
{
	private readonly DirectoryInfo dirInfo;

	public TempDirectory()
	{
		dirInfo = Directory.CreateTempSubdirectory();
	}

	public string FullName => dirInfo.FullName;

	public void Dispose()
	{
		dirInfo.Delete(true);
	}
}
