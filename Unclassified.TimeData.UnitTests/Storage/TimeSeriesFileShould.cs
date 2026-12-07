using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Tests the paged reading and writing of <see cref="TimeSeriesFile"/>.
/// </summary>
[TestClass]
public class TimeSeriesFileShould
{
	/// <summary>
	/// Checks that an integer written to a new file is stored in four bytes and read back after
	/// reopening.
	/// </summary>
	[TestMethod]
	public void WriteAndReadInt32()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		file.Write(0x123456);
		file.Dispose();

		Assert.AreEqual(4, new FileInfo(fileName).Length);

		file = TimeSeriesFile.Open(fileName);
		Assert.AreEqual(0x123456, file.ReadInt32());
		file.Dispose();
	}

	/// <summary>
	/// Checks that writing at an offset extends the file and fills the gap before it with zeros.
	/// </summary>
	[TestMethod]
	public void WriteAtOffset()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		file.Position = 100;
		file.Write(0x123456);
		file.Dispose();

		Assert.AreEqual(104, new FileInfo(fileName).Length);

		file = TimeSeriesFile.Open(fileName);
		Assert.AreEqual(0, file.ReadInt32());
		Assert.AreEqual(0, file.ReadInt32());
		file.Position = 100;
		Assert.AreEqual(0x123456, file.ReadInt32());
		file.Dispose();
	}

	/// <summary>
	/// Checks that values written to several pages are read back after reopening, with zeros
	/// between them.
	/// </summary>
	[TestMethod]
	public void WriteMultiplePages()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		for (int i = 0; i < 10; i++)
		{
			file.Position = 4096 * i;
			file.Write(i << 8);
		}
		file.Dispose();

		Assert.AreEqual(9 * 4096 + 4, new FileInfo(fileName).Length);

		file = TimeSeriesFile.Open(fileName);
		for (int i = 0; i < 10; i++)
		{
			file.Position = 4096 * i;
			Assert.AreEqual(i << 8, file.ReadInt32());
			if (i < 9)
			{
				Assert.AreEqual(0, file.ReadInt32());
				Assert.AreEqual(0, file.ReadInt32());
			}
		}
		file.Dispose();
	}

	/// <summary>
	/// Checks that values written to several pages are read back from the open file in random page
	/// order.
	/// </summary>
	[TestMethod]
	public void ReadMultiplePagesRandomAccess()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		for (int i = 0; i < 10; i++)
		{
			file.Position = 4096 * i;
			file.Write(i << 8);
		}

		int[] pages = [3, 6, 5, 9, 1, 0, 2, 4, 8, 7];

		for (int i = 0; i < 10; i++)
		{
			file.Position = 4096 * pages[i];
			Assert.AreEqual(pages[i] << 8, file.ReadInt32());
		}
		file.Dispose();
	}

	/// <summary>
	/// Checks that unloading unused cache pages keeps only the pages used since the last reset.
	/// </summary>
	[TestMethod]
	public void ReleaseUnusedPages()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		for (int i = 0; i < 10; i++)
		{
			file.Position = 4096 * i;
			file.Write(i << 8);
		}
		Assert.AreEqual(10, file.UsedCachePages);

		file.ResetUsedCachePages();

		for (int i = 0; i < 4; i++)
		{
			file.Position = 4096 * i;
			Assert.AreEqual(i << 8, file.ReadInt32());
		}
		file.UnloadUnusedCachePages();

		Assert.AreEqual(4, file.UsedCachePages);

		file.Dispose();
	}

	/// <summary>
	/// Checks that shortening the file discards the cache pages beyond its new end.
	/// </summary>
	[TestMethod]
	public void DiscardPage()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		for (int i = 0; i < 5; i++)
		{
			file.Position = 4096 * i;
			file.Write(i << 8);
		}

		Assert.AreEqual(5, file.UsedCachePages);

		file.Length = 2 * 4096 + 100;

		Assert.AreEqual(3, file.UsedCachePages);

		file.Dispose();
	}

	/// <summary>
	/// Checks that shortening the file cuts off the data beyond the new length, so a later write
	/// there extends the file from that point.
	/// </summary>
	[TestMethod]
	public void SetLength()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		file.Position = 100;
		file.Write(0x04030201);   // Little-endian bytes: 0x01 02 03 04
		file.Length = 102;
		file.Position = 102;
		file.Write(0x08070605);   // Little-endian bytes: 0x05 06 07 08
		file.Dispose();

		Assert.AreEqual(106, new FileInfo(fileName).Length);

		file = TimeSeriesFile.Open(fileName);
		Assert.AreEqual(0, file.ReadInt32());
		Assert.AreEqual(0, file.ReadInt32());
		file.Position = 100;
		int i = file.ReadInt32();
		Assert.AreEqual(0x06050201, i);
		file.Position = 102;
		i = file.ReadInt32();
		Assert.AreEqual(0x08070605, i);
		file.Dispose();
	}

	/// <summary>
	/// Checks that lengthening the file again after shortening it reads zeros where the cut-off
	/// data was.
	/// </summary>
	[TestMethod]
	public void SetLengthClearData()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		file.Write(0x04030201);   // Little-endian bytes: 0x01 02 03 04
		file.Length = 2;
		file.Length = 4;
		file.Dispose();

		Assert.AreEqual(4, new FileInfo(fileName).Length);

		file = TimeSeriesFile.Open(fileName);
		int i = file.ReadInt32();
		Assert.AreEqual(0x0201, i);
		file.Dispose();
	}
}
