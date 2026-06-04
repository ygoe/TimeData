using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Storage;

[TestClass]
public class TimeSeriesFileShould
{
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
			else
			{
				Assert.ThrowsException<EndOfStreamException>(() => file.ReadInt32());
				Assert.ThrowsException<EndOfStreamException>(() => file.ReadByte());
			}
		}
		file.Dispose();
	}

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

	[TestMethod]
	public void NotReadOrWriteUnsupportedStorageTypes()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "file");

		var file = TimeSeriesFile.CreateNew(fileName);
		file.Write(0);
		file.Position = 0;

		Assert.ThrowsException<NotSupportedException>(() => file.ReadValue((TimeSeriesStorageType)200, 1));
		Assert.ThrowsException<NotSupportedException>(() => file.WriteValue(0, (TimeSeriesStorageType)200, 1));

		file.Dispose();
	}
}
