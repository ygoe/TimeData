using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;

namespace Unclassified.TimeData.Storage;

internal class TimeSeriesFile : IDisposable
{
	private const int PageSize = 4096;
	private const int MaxPageCount = 16;

	private static readonly ArrayPool<byte> pageArrayPool = ArrayPool<byte>.Create(PageSize, 50);

	public static TimeSeriesFile Open(string fileName) => new(fileName, createNew: false);

	public static TimeSeriesFile CreateNew(string fileName) => new(fileName, createNew: true);

	private readonly Stream file;
	private readonly List<Page> pages = [];

	private long filePosition;
	private ulong pageUsedCounter;
	private Page? lastUsedPage;

	// Reading FileStream.Length is a very expensive kernel-time operation (on Windows 11), so we cache it.
	// We'd need to do that anyway with the local file buffer.
	private long fileLength;

	private TimeSeriesFile(string fileName, bool createNew)
	{
		file = File.Open(fileName, createNew ? FileMode.CreateNew : FileMode.Open);
		fileLength = createNew ? 0 : file.Length;
	}

	public long Position
	{
		get
		{
			return filePosition;
		}
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			filePosition = value;
		}
	}

	public long Length
	{
		get
		{
			return fileLength;
		}
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			Flush();
			SetLengthInternal(value, forWrite: false);
		}
	}

	public void Write(bool value)
	{
		WriteByteInternal(value ? (byte)1 : (byte)0);
	}

	public void Write(byte value)
	{
		WriteByteInternal(value);
	}

	public void Write(sbyte value)
	{
		WriteByteInternal(unchecked((byte)value));
	}

	public void Write(short value)
	{
		Span<byte> buffer = stackalloc byte[sizeof(short)];
		BinaryPrimitives.WriteInt16LittleEndian(buffer, value);
		WriteInternal(buffer);
	}

	public void Write(int value)
	{
		Span<byte> buffer = stackalloc byte[sizeof(int)];
		BinaryPrimitives.WriteInt32LittleEndian(buffer, value);
		WriteInternal(buffer);
	}

	public void Write(uint value)
	{
		Span<byte> buffer = stackalloc byte[sizeof(uint)];
		BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
		WriteInternal(buffer);
	}

	public void Write(long value)
	{
		Span<byte> buffer = stackalloc byte[sizeof(long)];
		BinaryPrimitives.WriteInt64LittleEndian(buffer, value);
		WriteInternal(buffer);
	}

	public void Write(Half value)
	{
		Span<byte> buffer = stackalloc byte[2];
		BinaryPrimitives.WriteHalfLittleEndian(buffer, value);
		WriteInternal(buffer);
	}

	public void Write(float value)
	{
		Span<byte> buffer = stackalloc byte[sizeof(float)];
		BinaryPrimitives.WriteSingleLittleEndian(buffer, value);
		WriteInternal(buffer);
	}

	public void Write(double value)
	{
		Span<byte> buffer = stackalloc byte[sizeof(double)];
		BinaryPrimitives.WriteDoubleLittleEndian(buffer, value);
		WriteInternal(buffer);
	}

	public void Write(ReadOnlySpan<byte> value)
	{
		WriteInternal(value);
	}

	public bool ReadBoolean()
	{
		return ReadByteInternal() != 0;
	}

	public byte ReadByte()
	{
		return ReadByteInternal();
	}

	public sbyte ReadSByte()
	{
		return unchecked((sbyte)ReadByteInternal());
	}

	public short ReadInt16()
	{
		Span<byte> buffer = stackalloc byte[sizeof(short)];
		ReadInternal(buffer);
		return BinaryPrimitives.ReadInt16LittleEndian(buffer);
	}

	public int ReadInt32()
	{
		Span<byte> buffer = stackalloc byte[sizeof(int)];
		ReadInternal(buffer);
		return BinaryPrimitives.ReadInt32LittleEndian(buffer);
	}

	public uint ReadUInt32()
	{
		Span<byte> buffer = stackalloc byte[sizeof(uint)];
		ReadInternal(buffer);
		return BinaryPrimitives.ReadUInt32LittleEndian(buffer);
	}

	public long ReadInt64()
	{
		Span<byte> buffer = stackalloc byte[sizeof(long)];
		ReadInternal(buffer);
		return BinaryPrimitives.ReadInt64LittleEndian(buffer);
	}

	public Half ReadHalf()
	{
		Span<byte> buffer = stackalloc byte[2];
		ReadInternal(buffer);
		return BinaryPrimitives.ReadHalfLittleEndian(buffer);
	}

	public float ReadSingle()
	{
		Span<byte> buffer = stackalloc byte[sizeof(float)];
		ReadInternal(buffer);
		return BinaryPrimitives.ReadSingleLittleEndian(buffer);
	}

	public double ReadDouble()
	{
		//const int count = sizeof(double);
		//if ((filePosition % PageSize) <= PageSize - count &&
		//	filePosition <= fileLength - count)
		//{
		//	// Directly use the data from a single page's buffer
		//	var page = GetCurrentPage();
		//	var data = page.Data.AsSpan((int)(filePosition - page.Offset), count);
		//	SetPageUsed(page);
		//	filePosition += count;
		//	return BinaryPrimitives.ReadDoubleLittleEndian(data);
		//}

		Span<byte> buffer = stackalloc byte[sizeof(double)];
		ReadInternal(buffer);
		return BinaryPrimitives.ReadDoubleLittleEndian(buffer);
	}

	public byte[] ReadBytes(int count)
	{
		byte[] buffer = new byte[count];
		ReadInternal(buffer);
		return buffer;
	}

	//public void ReadBytes(Span<byte> buffer)
	//{
	//	ReadInternal(buffer);
	//}

	public void WriteValue(double value, TimeSeriesStorageType storageType, double storageFactor)
	{
		switch (storageType)
		{
			case TimeSeriesStorageType.Int8:
				Write((sbyte)Math.Clamp(Math.Round(value * storageFactor), sbyte.MinValue, sbyte.MaxValue));
				break;
			case TimeSeriesStorageType.Int16:
				Write((short)Math.Clamp(Math.Round(value * storageFactor), short.MinValue, short.MaxValue));
				break;
			case TimeSeriesStorageType.Int32:
				Write((int)Math.Clamp(Math.Round(value * storageFactor), int.MinValue, int.MaxValue));
				break;
			case TimeSeriesStorageType.Float16:
				Write((Half)value);
				break;
			case TimeSeriesStorageType.Float32:
				Write((float)value);
				break;
			case TimeSeriesStorageType.Float64:
				Write(value);
				break;
			default:
				throw new NotSupportedException($"Storage type {storageType} is not supported.");
		}
	}

	public double ReadValue(TimeSeriesStorageType storageType, double storageFactor)
	{
		return storageType switch
		{
			TimeSeriesStorageType.Int8 => ReadSByte() / storageFactor,
			TimeSeriesStorageType.Int16 => ReadInt16() / storageFactor,
			TimeSeriesStorageType.Int32 => ReadInt32() / storageFactor,
			TimeSeriesStorageType.Float16 => (double)ReadHalf(),
			TimeSeriesStorageType.Float32 => (double)ReadSingle(),
			TimeSeriesStorageType.Float64 => ReadDouble(),
			_ => throw new NotSupportedException($"Storage type {storageType} is not supported."),
		};
	}

	public void Flush()
	{
		bool anyPageWasDirty = false;
		for (int i = 0; i < pages.Count; i++)
		{
			var page = pages[i];
			if (FlushPage(page))
				anyPageWasDirty = true;
		}

		if (anyPageWasDirty)
		{
			file.Flush();
		}
	}

	public bool IsDisposed { get; private set; }

	public void Dispose()
	{
		if (!IsDisposed)
		{
			IsDisposed = true;
			Flush();
			file.Close();
			fileLength = 0;
			for (int i = 0; i < pages.Count; i++)
			{
				pages[i].Release();
			}
			pages.Clear();
		}
	}

	private byte ReadByteInternal()
	{
		if (filePosition >= fileLength)
			throw new EndOfStreamException();

		var page = GetCurrentPage();
		byte value = page.Data[filePosition - page.Offset];
		SetPageUsed(page);
		filePosition++;
		return value;
	}

	private void ReadInternal(Span<byte> buffer)
	{
		if (filePosition + buffer.Length > fileLength)
			throw new EndOfStreamException();

		do
		{
			var page = GetCurrentPage();
			long fileBufferEnd = page.Offset + page.Length;
			int count = (int)Math.Min(buffer.Length, fileBufferEnd - filePosition);
			page.Data.AsSpan((int)(filePosition - page.Offset), count).CopyTo(buffer);
			SetPageUsed(page);
			filePosition += count;
			buffer = buffer[count..];
		}
		while (buffer.Length > 0);
	}

	private void WriteByteInternal(byte value)
	{
		// Extend the file if writing beyond the current file length
		// (also takes care of the last incomplete page)
		if (filePosition + 1 > fileLength)
		{
			SetLengthInternal(filePosition + 1, forWrite: true);
		}

		var page = GetCurrentPage();
		int offsetInPage = (int)(filePosition - page.Offset);
		page.Data[offsetInPage] = value;
		if (offsetInPage + 1 > page.Length)
			page.Length = offsetInPage + 1;
		page.IsDirty = true;
		SetPageUsed(page);
		filePosition++;
	}

	private void WriteInternal(ReadOnlySpan<byte> buffer)
	{
		// Extend the file if writing beyond the current file length
		// (also takes care of the last incomplete page)
		if (filePosition + buffer.Length > fileLength)
		{
			SetLengthInternal(filePosition + buffer.Length, forWrite: true);
		}

		do
		{
			var page = GetCurrentPage();
			long fileBufferEnd = page.Offset + PageSize;
			int offsetInPage = (int)(filePosition - page.Offset);
			int countInPage = (int)Math.Min(buffer.Length, fileBufferEnd - filePosition);
			buffer[..countInPage].CopyTo(page.Data.AsSpan(offsetInPage));
			if (offsetInPage + countInPage > page.Length)
				page.Length = offsetInPage + countInPage;
			page.IsDirty = true;
			SetPageUsed(page);
			filePosition += countInPage;
			buffer = buffer[countInPage..];
		}
		while (buffer.Length > 0);
	}

	private void SetLengthInternal(long newLength, bool forWrite)
	{
		if (newLength > fileLength)
		{
			for (int i = 0; i < pages.Count; i++)
			{
				var page = pages[i];
				// Fill last incomplete page with NUL bytes as a regular file would do it
				if (page.Length < PageSize)
				{
					int addedPageLength = Math.Min((int)(newLength - fileLength), PageSize - page.Length);
					page.Length += addedPageLength;
					if (!forWrite)
					{
						Array.Clear(page.Data, page.Length, addedPageLength);
						page.IsDirty = true;
						SetPageUsed(page);
					}
				}
			}
		}
		else if (newLength < fileLength)
		{
			for (int i = 0; i < pages.Count; i++)
			{
				var page = pages[i];
				// Trim new last page and discard all loaded pages after that
				long pageStart = page.Offset;
				long pageEnd = page.Offset + PageSize - 1;
				if (newLength <= pageStart)
				{
					DiscardPage(page);
					i--;
				}
				else if (newLength <= pageEnd)
				{
					int newPageLength = (int)(newLength - pageStart);
					int removedPageLength = page.Length - newPageLength;
					Array.Clear(page.Data, page.Length - removedPageLength, removedPageLength);
					page.Length -= removedPageLength;
					page.IsDirty = true;
					SetPageUsed(page);
				}
			}
		}
		fileLength = newLength;

		if (!forWrite)
			file.SetLength(newLength);
	}

	private Page GetCurrentPage()
	{
		if (lastUsedPage != null &&
			filePosition >= lastUsedPage.Offset && filePosition < lastUsedPage.Offset + PageSize)
			return lastUsedPage;

		for (int i = 0; i < pages.Count; i++)
		{
			var page = pages[i];
			if (filePosition >= page.Offset && filePosition < page.Offset + PageSize)
				return page;
		}

		while (pages.Count > MaxPageCount - 1)
		{
			UnloadLeastRecentlyUsedPage();
		}

		long offset = filePosition / PageSize * PageSize;

		var newPage = new Page(offset);
		pages.Add(newPage);
		int readCount = (int)Math.Min(PageSize, fileLength - offset);
		if (readCount > 0)
		{
			file.Position = offset;
			newPage.Length = file.Read(newPage.Data, 0, readCount);
		}
		return newPage;
	}

	private bool FlushPage(Page page)
	{
		bool pageWasDirty = page.IsDirty;
		if (pageWasDirty)
		{
			file.Position = page.Offset;
			file.Write(page.Data, 0, (int)Math.Min(page.Length, fileLength - page.Offset));
			page.IsDirty = false;
		}
		return pageWasDirty;
	}

	private bool UnloadPage(Page page)
	{
		bool pageWasDirty = FlushPage(page);
		pages.Remove(page);
		page.Release();
		return pageWasDirty;
	}

	private void DiscardPage(Page page)
	{
		pages.Remove(page);
		page.Release();
	}

	private void UnloadLeastRecentlyUsedPage()
	{
		Page? leastRecentlyUsedPage = null;
		for (int i = 0; i < pages.Count; i++)
		{
			var page = pages[i];
			if (leastRecentlyUsedPage == null ||
				page.LastUsedCounter < leastRecentlyUsedPage.LastUsedCounter)
			{
				// Keep the first page if more than 1 page is allowed.
				// It contains the file header that is regularly updated when writing.
				if (MaxPageCount > 1 && page.Offset == 0)
					continue;

				leastRecentlyUsedPage = page;
			}
		}
		if (leastRecentlyUsedPage != null)
		{
			UnloadPage(leastRecentlyUsedPage);
		}
	}

	private void SetPageUsed(Page page)
	{
		if (page != lastUsedPage)
		{
			lastUsedPage = page;
			page.LastUsedCounter = unchecked(pageUsedCounter++);
			page.IsUsed = true;
		}
	}

	public void ResetUsedCachePages()
	{
		for (int i = 0; i < pages.Count; i++)
		{
			pages[i].IsUsed = false;
		}
	}

	public void UnloadUnusedCachePages()
	{
		for (int i = pages.Count - 1; i >= 0; i--)
		{
			var page = pages[i];
			if (!page.IsUsed)
			{
				UnloadPage(page);
			}
		}
	}

	public int UsedCachePages => pages.Count;

	[DebuggerDisplay("Page {Offset}+{Length}{IsDirty ? \" *\" : \"\",nq}")]
	private class Page
	{
		public Page(long pageOffset)
		{
			Offset = pageOffset;
			Data = pageArrayPool.Rent(PageSize);
		}

		public long Offset { get; }

		public bool IsDirty { get; set; }

		public byte[] Data { get; }

		public int Length { get; set; }

		public ulong LastUsedCounter { get; set; }

		public bool IsUsed { get; set; }

		public void Release()
		{
			pageArrayPool.Return(Data, clearArray: true);
		}
	}
}
