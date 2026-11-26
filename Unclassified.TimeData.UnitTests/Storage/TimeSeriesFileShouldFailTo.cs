using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Shows how <see cref="TimeSeriesFile"/> rejects reads past its end and unsupported storage types.
/// </summary>
[TestClass]
public class TimeSeriesFileShouldFailTo
{
	[TestMethod]
	public void ReadPastEndOfLastPage()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");
		var file = TimeSeriesFile.CreateNew(fileName);
		file.Position = 4096;
		file.Write(1);
		file.Dispose();
		file = TimeSeriesFile.Open(fileName);
		file.Position = 4096 + 4;

		Assert.ThrowsExactly<EndOfStreamException>(() => file.ReadInt32());
		Assert.ThrowsExactly<EndOfStreamException>(() => file.ReadByte());

		file.Dispose();
	}

	[TestMethod]
	public void ReadOrWriteUnsupportedStorageType()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");
		var file = TimeSeriesFile.CreateNew(fileName);
		file.Write(0);
		file.Position = 0;

		Assert.ThrowsExactly<NotSupportedException>(() => file.ReadValue((TimeSeriesStorageType)200, 1));
		Assert.ThrowsExactly<NotSupportedException>(() => file.WriteValue(0, (TimeSeriesStorageType)200, 1));

		file.Dispose();
	}
}
