using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Unclassified.TimeData.Storage;

/// <summary>
/// A time series that stores records at arbitrary times in multiple files, each covering a specific
/// time interval.
/// </summary>
public class FileFlexibleTimeSeries : FlexibleTimeSeries
{
	#region Constants

	private const string FileSignature = "TSDBfl";
	private const string FileNameExtension = ".db";

	#endregion Constants

	#region Private data

	private readonly object locker = new();
	internal readonly Dictionary<string, OpenFileInfo> openFiles = [];
	internal SortedSet<string>? cachedFileNames;
	private readonly Timer closeUnusedFilesTimer;
	internal TimeSpan fileIdleTimeSpan = TimeSpan.FromSeconds(10);
	private readonly TimeSpan fileIdleCheckTimeSpan = TimeSpan.FromSeconds(10);
	private readonly Stopwatch stopwatch = Stopwatch.StartNew();
	private readonly TimeProvider timeProvider;

	internal class OpenFileInfo
	{
		public TimeSeriesFile? File { get; set; }
		public DateTime StartTime { get; set; }
		public TimeSpan LastAccessTime { get; set; }
		public TimeSeriesConfig? Config { get; set; }
		public int HeaderLength { get; set; }
		public int RecordLength { get; set; }
		public bool IsSorted { get; set; }
		public bool HasEmptyRecords { get; set; }
	}

	#endregion Private data

	#region Constructors

	// TODO: Add allowRecreate parameter from FixedTimeSeries, then use it in Hausgeist and allow changing storage type & factor in the UI
	/// <summary>
	/// Initializes a new instance of the <see cref="FileFlexibleTimeSeries"/> class.
	/// </summary>
	/// <param name="directory">The directory that holds the data files.</param>
	/// <param name="fileNamePrefix">The prefix of the data file names.</param>
	/// <param name="createConfig">The configuration of the series.</param>
	/// <param name="autoConfig">Takes the storage type, storage factor and min/max setting from the first data file.</param>
	/// <param name="timeProvider">The clock that the retention is counted from, by default the system clock.</param>
	/// <remarks>
	/// The closing of idle files stays on the real clock, like the timer that drives it, because
	/// it only releases file handles.
	/// </remarks>
	public FileFlexibleTimeSeries(
		string directory,
		string fileNamePrefix,
		TimeSeriesConfig createConfig,
		bool autoConfig = false,
		TimeProvider? timeProvider = null)
		: base(directory, fileNamePrefix)
	{
		this.timeProvider = timeProvider ?? TimeProvider.System;
		if (!autoConfig)
			createConfig.Validate(isFlexible: true);
		if (createConfig.Interval.Months > 1 ||
			createConfig.Interval.Months == 1 && createConfig.Interval.Ticks > 10 * TimeSpan.TicksPerDay ||
			createConfig.Interval.Ticks > 40 * TimeSpan.TicksPerDay)
			throw new ArgumentException("The interval is too long.");
		// The file name pattern depends on the configured interval
		Config = createConfig;
		if (autoConfig)
		{
			string firstFileName = System.IO.Directory.GetFiles(Directory, FileNamePrefix + "*" + FileNameExtension)
				.Where(fileName => TryParseFileNameTime(Path.GetFileName(fileName), out _))
				.FirstOrDefault() ??
				throw new FileNotFoundException("File must exist for automatic configuration.");
			var ofi = OpenFile(firstFileName);
			Config = new TimeSeriesConfig(createConfig)
			{
				StorageType = ofi.Config!.StorageType,
				StorageFactor = ofi.Config.StorageFactor,
				HasMinMaxValues = ofi.Config.HasMinMaxValues
			};
			CloseFile(ofi);
		}
		closeUnusedFilesTimer = new(CloseUnusedFiles, null, fileIdleCheckTimeSpan, fileIdleCheckTimeSpan);
	}

	#endregion Constructors

	#region Properties

	public override DateTime StartTime => timeProvider.GetUtcNow().UtcDateTime - Config.Length;

	#endregion Properties

	#region File management

	internal void CloseUnusedFiles(object? unused)
	{
		lock (locker)
		{
			var idleTime = stopwatch.Elapsed - fileIdleTimeSpan;
			foreach (string fileName in openFiles.Keys.ToList())
			{
				var openFile = openFiles[fileName];
				if (openFile.LastAccessTime < idleTime)
				{
					CloseFile(openFile);
					openFiles.Remove(fileName);
				}
			}
		}
	}

	public void CloseFiles()
	{
		lock (locker)
		{
			foreach (var openFile in openFiles.Values)
			{
				CloseFile(openFile);
			}
			openFiles.Clear();
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			lock (locker)
			{
				closeUnusedFilesTimer.Change(Timeout.Infinite, Timeout.Infinite);
				closeUnusedFilesTimer.Dispose();
				CloseFiles();
			}
		}
		base.Dispose(disposing);
	}

	private static OpenFileInfo OpenFile(string fileName)
	{
		OpenFileInfo info = new()
		{
			File = TimeSeriesFile.Open(fileName)
		};
		try
		{
			info.Config = ReadFileHeader(info);
			SetHeaderAndRecordLength(info);
			CheckFileLength(info);
		}
		catch
		{
			// The caller gets no file info to close
			CloseFile(info);
			throw;
		}
		return info;
	}

	/// <summary>
	/// Creates a new data file and returns the open file info.
	/// </summary>
	/// <param name="fileName">The full name of the file to create.</param>
	/// <param name="fileTime">The start time of the file.</param>
	/// <param name="isTemporary"><see langword="true"/> if the file is a scratch file that is not
	///   part of the series (like the rewritten file in <see cref="Optimize"/>), so it must not
	///   enter the cached file name list.</param>
	private OpenFileInfo CreateFile(string fileName, DateTime fileTime, bool isTemporary = false)
	{
		if (!isTemporary)
			cachedFileNames?.Add(Path.GetFileName(fileName));
		OpenFileInfo info = new()
		{
			File = TimeSeriesFile.CreateNew(fileName),
			IsSorted = true,
			Config = new()
			{
				StorageType = Config.StorageType,
				StorageFactor = Config.StorageFactor,
				HasMinMaxValues = Config.HasMinMaxValues
			},
			StartTime = fileTime
		};
		WriteFileHeader(info);
		SetHeaderAndRecordLength(info);
		CheckFileLength(info);
		// Don't leave the file empty until the next interval flushing
		info.File.Flush();
		return info;
	}

	private static void CheckFileLength(OpenFileInfo openFile)
	{
		long extraLength = (openFile.File!.Length - openFile.HeaderLength) % openFile.RecordLength;
		if (extraLength > 0)
		{
			// The file contains an incomplete record at the end. This will lead to read failures.
			// Delete the extra data in the file.
			openFile.File.Length -= extraLength;
		}
	}

	private static void CloseFile(OpenFileInfo openFile)
	{
		openFile.File?.Dispose();
		openFile.File = null;
	}

	private static TimeSeriesConfig ReadFileHeader(OpenFileInfo openFile)
	{
		if (openFile.File == null)
			throw new InvalidOperationException("File not opened.");

		openFile.HeaderLength = 0;
		openFile.File.Position = 0;

		string signature = Encoding.ASCII.GetString(openFile.File.ReadBytes(FileSignature.Length));
		if (signature != FileSignature)
			throw new FormatException("Invalid file signature.");

		byte version = openFile.File.ReadByte();
		if (version != 1)
			throw new NotSupportedException($"File format version {version} is not supported.");

		var storageType = (TimeSeriesStorageType)openFile.File.ReadByte();
		double storageFactor = openFile.File.ReadDouble();

		openFile.StartTime = new DateTime(openFile.File.ReadInt64(), DateTimeKind.Utc);

		bool hasMinMaxValues = openFile.File.ReadBoolean();

		openFile.IsSorted = openFile.File.ReadBoolean();
		openFile.HasEmptyRecords = openFile.File.ReadBoolean();

		return new()
		{
			StorageType = storageType,
			StorageFactor = storageFactor,
			HasMinMaxValues = hasMinMaxValues
		};
	}

	private static void WriteFileHeader(OpenFileInfo openFile)
	{
		if (openFile.File == null)
			throw new InvalidOperationException("File not opened.");

		openFile.File.Position = 0;

		openFile.File.Write(Encoding.ASCII.GetBytes(FileSignature));

		byte version = 1;
		openFile.File.Write(version);

		openFile.File.Write((byte)openFile.Config!.StorageType);
		openFile.File.Write(openFile.Config.StorageFactor);

		openFile.File.Write(openFile.StartTime.Ticks);

		openFile.File.Write(openFile.Config.HasMinMaxValues);

		openFile.File.Write(openFile.IsSorted);
		openFile.File.Write(openFile.HasEmptyRecords);
	}

	private static void SetHeaderAndRecordLength(OpenFileInfo openFile)
	{
		openFile.HeaderLength = (int)openFile.File!.Position;

		// The number of bytes for the storage type
		openFile.RecordLength = openFile.Config!.StorageType switch
		{
			TimeSeriesStorageType.Int8 => 1,
			TimeSeriesStorageType.Int16 => 2,
			TimeSeriesStorageType.Int32 => 4,
			TimeSeriesStorageType.Float16 => 2,
			TimeSeriesStorageType.Float32 => 4,
			TimeSeriesStorageType.Float64 => 8,
			_ => throw new NotSupportedException($"Storage type {openFile.Config.StorageType} is not supported.")
		};
		// Min and max values have the same type
		if (openFile.Config.HasMinMaxValues)
			openFile.RecordLength *= 3;
		// Add the slot options field (1 byte)
		openFile.RecordLength++;
		// Add the time field (4 bytes)
		openFile.RecordLength += 4;
	}

	private static void UpdateFileHeader(OpenFileInfo openFile)
	{
		if (openFile.File == null)
			throw new InvalidOperationException("File not opened.");

		openFile.File.Position = openFile.HeaderLength - 2;

		openFile.File.Write(openFile.IsSorted);
		openFile.File.Write(openFile.HasEmptyRecords);
	}

	private DateTime GetFileTime(DateTime time)
	{
		return Config.Interval.Floor(time);
	}

	private string GetFileName(DateTime fileTime)
	{
		return FileNamePrefix +
			fileTime.ToString(GetFileNameTimeFormat(), CultureInfo.InvariantCulture) +
			FileNameExtension;
	}

	/// <summary>
	/// Returns the names of all existing data files of this series, sorted ascending.
	/// </summary>
	/// <remarks>
	/// The directory listing is cached because reading it is expensive, especially on the target
	/// hardware and in a directory that holds the files of many series. Read methods hit this
	/// whenever a file is missing, so an uncached listing would be repeated for every single call.
	/// The cache is kept up to date by <see cref="CreateFile"/>, <see cref="PurgeFiles"/> and
	/// <see cref="Delete"/>, so this instance must be the only writer of these files.
	/// Only call this within the <see cref="locker"/> lock.
	/// </remarks>
	private SortedSet<string> GetFileNames()
	{
		if (cachedFileNames == null)
		{
			cachedFileNames = new SortedSet<string>(StringComparer.Ordinal);
			foreach (string fullFileName in System.IO.Directory.GetFiles(Directory, FileNamePrefix + "*" + FileNameExtension))
			{
				string fileName = Path.GetFileName(fullFileName);
				if (TryParseFileNameTime(fileName, out _))
					cachedFileNames.Add(fileName);
			}
		}
		return cachedFileNames;
	}

	/// <summary>
	/// Returns the name of the nearest existing data file after (<paramref name="forward"/>) or
	/// before the specified file name, or null if there is none.
	/// </summary>
	/// <remarks>
	/// Only call this within the <see cref="locker"/> lock.
	/// </remarks>
	private string? GetAdjacentFileName(string fileName, bool forward)
	{
		var fileNames = GetFileNames();
		IEnumerable<string> orderedFileNames = forward ? fileNames : fileNames.Reverse();
		foreach (string otherFileName in orderedFileNames)
		{
			int compare = string.CompareOrdinal(otherFileName, fileName);
			if (forward ? compare > 0 : compare < 0)
				return otherFileName;
		}
		return null;
	}

	private DateTime ParseFileNameTime(string fileName)
	{
		return DateTime.ParseExact(
			fileName[FileNamePrefix.Length..^FileNameExtension.Length],
			GetFileNameTimeFormat(),
			CultureInfo.InvariantCulture);
	}

	private bool TryParseFileNameTime(string fileName, out DateTime dateTime)
	{
		return DateTime.TryParseExact(
			fileName[FileNamePrefix.Length..^FileNameExtension.Length],
			GetFileNameTimeFormat(),
			CultureInfo.InvariantCulture,
			DateTimeStyles.None,
			out dateTime);
	}

	private string GetFileNameTimeFormat() => Config.Interval.SmallestUnit switch
	{
		// Intervals longer than 40 days are not allowed, so the longer units can be ignored here
		DurationUnit.Centuries or
		DurationUnit.Decades or
		DurationUnit.Years or
		DurationUnit.Months => "yyyy-MM",
		DurationUnit.Days => "yyyy-MM-dd",
		DurationUnit.Hours => "yyyy-MM-dd'T'HH",
		DurationUnit.Minutes => "yyyy-MM-dd'T'HH-mm",
		DurationUnit.Seconds => "yyyy-MM-dd'T'HH-mm-ss",
		DurationUnit.Milliseconds => "yyyy-MM-dd'T'HH-mm-ss-fff",
		DurationUnit.Microseconds => "yyyy-MM-dd'T'HH-mm-ss-ffffff",
		_ => "yyyy-MM-dd'T'HH-mm-ss-fffffff",
	};

	#endregion File management

	#region Data access

	public override void AddOrUpdate(TimeValue record, ProcessingFlags processingFlags = ProcessingFlags.None)
	{
		ThrowIfDisposed();
		record.Validate();
		if (record.Time == default)
			throw new ArgumentException("Cannot add or update a record without a time.");

		if (record.Time.Kind != DateTimeKind.Utc)
			record = record.ToUniversalTime(Config.TimeZone);

		if (!processingFlags.HasFlag(ProcessingFlags.DoNotPersist))
		{
			var fileTime = GetFileTime(record.Time);
			string fileName = GetFileName(fileTime);
			string fullFileName = Path.Combine(Directory, fileName);
			lock (locker)
			{
				ThrowIfDisposed();

				if (!openFiles.TryGetValue(fileName, out var openFile) ||
					openFile.File == null)
				{
					openFile = File.Exists(fullFileName) ?
						OpenFile(fullFileName) :
						CreateFile(fullFileName, fileTime);
					openFiles.Add(fileName, openFile);
					if (openFile.StartTime != fileTime)
						throw new InvalidOperationException("The expected file has the wrong start time.");
				}
				openFile.LastAccessTime = stopwatch.Elapsed;

				if (openFile.File!.Length > openFile.HeaderLength)
				{
					// At least one record exists in the file, inspect the last record
					openFile.File.Position = openFile.File.Length - openFile.RecordLength;
					var lastRecord = ReadRecord(openFile);
					// Position is now at the end of the file
					if (record == lastRecord)
					{
						// Identical to last record, do nothing
						return;
					}
					else if (record.Time == lastRecord.Time)
					{
						// Overwrite last record with same time
						openFile.File.Position = openFile.File.Length - openFile.RecordLength;
					}
					else if (openFile.IsSorted && record.Time < lastRecord.Time)
					{
						// Mark file as unsorted, then append record (Position is already there)
						openFile.IsSorted = false;
						UpdateFileHeader(openFile);
						openFile.File.Position = openFile.File.Length;
					}
				}
				else
				{
					openFile.File.Position = openFile.File.Length;
				}

				WriteRecord(record, openFile);

				if (record.IsEmpty && !openFile.HasEmptyRecords)
				{
					openFile.HasEmptyRecords = true;
					UpdateFileHeader(openFile);
				}
			}
		}

		RaiseRecordAdded(record);
	}

	public override TimeValue Get(DateTime time)
	{
		ThrowIfDisposed();

		AdaptTimeZone(ref time, useUniversalTime: true);

		var fileTime = GetFileTime(time);
		string fileName = GetFileName(fileTime);
		string fullFileName = Path.Combine(Directory, fileName);
		lock (locker)
		{
			ThrowIfDisposed();

			if (!openFiles.TryGetValue(fileName, out var openFile) ||
				openFile.File == null)
			{
				if (!File.Exists(fullFileName))
					return TimeValue.Empty;
				openFile = OpenFile(fullFileName);
				openFiles.Add(fileName, openFile);
				if (openFile.StartTime != fileTime)
					throw new InvalidOperationException("The expected file has the wrong start time.");
			}
			openFile.LastAccessTime = stopwatch.Elapsed;

			var record = TimeValue.Empty;
			if (openFile.IsSorted)
			{
				record = BinarySearch(openFile, time);
			}
			else
			{
				openFile.File!.Position = openFile.HeaderLength;
				while (openFile.File.Position < openFile.File.Length)
				{
					var currentRecord = ReadRecord(openFile);
					if (currentRecord.Time == time)
						record = currentRecord;
				}
			}
			return record;
		}
	}

	public override IEnumerable<TimeValue> GetRange(DateTime startTime, DateTime endTime)
	{
		ThrowIfDisposed();

		AdaptTimeZone(ref startTime, useUniversalTime: true);
		AdaptTimeZone(ref endTime, useUniversalTime: true);

		var fileTime = GetFileTime(startTime);
		do
		{
			IEnumerable<TimeValue> records = [];
			bool isSorted = false;
			string fileName = GetFileName(fileTime);
			string fullFileName = Path.Combine(Directory, fileName);
			lock (locker)
			{
				ThrowIfDisposed();

				if (!openFiles.TryGetValue(fileName, out var openFile) ||
					openFile.File == null)
				{
					if (File.Exists(fullFileName))
					{
						openFile = OpenFile(fullFileName);
						openFiles.Add(fileName, openFile);
						if (openFile.StartTime != fileTime)
							throw new InvalidOperationException("The expected file has the wrong start time.");
					}
					else
					{
						// This file wasn't found. Are there any other files or can we stop here?
						string? nextFileName = GetAdjacentFileName(fileName, forward: true);
						if (nextFileName == null)
							yield break;

						// Directly skip to the next existing interval
						fileTime = ParseFileNameTime(nextFileName);
						fileTime = Config.Interval.Floor(fileTime);

						fileName = GetFileName(fileTime);
						fullFileName = Path.Combine(Directory, fileName);
						if (!openFiles.TryGetValue(fileName, out openFile) &&
							File.Exists(fullFileName))
						{
							openFile = OpenFile(fullFileName);
							openFiles.Add(fileName, openFile);
							if (openFile.StartTime != fileTime)
								throw new InvalidOperationException("The expected file has the wrong start time.");
						}
					}
				}
				if (openFile != null)
				{
					openFile.LastAccessTime = stopwatch.Elapsed;

					isSorted = openFile.IsSorted;
					if (isSorted)
					{
						var recordsList = new List<TimeValue>();
						var record = BinarySearch(openFile, startTime);
						if (!record.IsEmpty)
							recordsList.Add(record);

						while (openFile.File!.Position < openFile.File.Length)
						{
							record = ReadRecord(openFile);
							if (record.Time > endTime)
								break;
							if (!record.IsEmpty)
								recordsList.Add(record);
						}
						records = recordsList;
					}
					else
					{
						openFile.File!.Position = openFile.HeaderLength;
						var recordsDict = new Dictionary<DateTime, TimeValue>();
						while (openFile.File.Position < openFile.File.Length)
						{
							var currentRecord = ReadRecord(openFile);
							if (currentRecord.Time >= startTime &&
								currentRecord.Time <= endTime)
								recordsDict[currentRecord.Time] = currentRecord;
						}
						records = recordsDict
							.Where(kvp => !kvp.Value.IsEmpty)
							.OrderBy(kvp => kvp.Key)
							.Select(kvp => kvp.Value);
					}
				}
			}
			foreach (var record in records)
			{
				yield return record;
			}

			fileTime += Config.Interval;
		}
		while (fileTime <= endTime);
	}

	public override IEnumerable<TimeValue> GetLatest(DateTime upToTime, int count)
	{
		return GetFirstOrLatest(upToTime, count, false).Reverse();
	}

	public override IEnumerable<TimeValue> GetFirst(DateTime fromTime, int count)
	{
		return GetFirstOrLatest(fromTime, count, true);
	}

	private IEnumerable<TimeValue> GetFirstOrLatest(DateTime time, int count, bool forward)
	{
		ThrowIfDisposed();

		if (count <= 0)
			yield break;

		AdaptTimeZone(ref time, useUniversalTime: true);

		var fileTime = GetFileTime(time);
		while (true)
		{
			IEnumerable<TimeValue> records = [];
			string fileName = GetFileName(fileTime);
			string fullFileName = Path.Combine(Directory, fileName);
			lock (locker)
			{
				ThrowIfDisposed();

				if (!openFiles.TryGetValue(fileName, out var openFile) ||
					openFile.File == null)
				{
					if (File.Exists(fullFileName))
					{
						openFile = OpenFile(fullFileName);
						openFiles.Add(fileName, openFile);
						if (openFile.StartTime != fileTime)
							throw new InvalidOperationException("The expected file has the wrong start time.");
					}
					else
					{
						// This file wasn't found. Are there any other files or can we stop here?
						string? nextFileName = GetAdjacentFileName(fileName, forward);
						if (nextFileName == null)
							yield break;

						// Directly skip to the next existing interval
						fileTime = ParseFileNameTime(nextFileName);
						fileTime = Config.Interval.Floor(fileTime);

						fileName = GetFileName(fileTime);
						fullFileName = Path.Combine(Directory, fileName);
						if (!openFiles.TryGetValue(fileName, out openFile) &&
							File.Exists(fullFileName))
						{
							openFile = OpenFile(fullFileName);
							openFiles.Add(fileName, openFile);
							if (openFile.StartTime != fileTime)
								throw new InvalidOperationException("The expected file has the wrong start time.");
						}
					}
				}
				if (openFile != null)
				{
					openFile.LastAccessTime = stopwatch.Elapsed;

					if (openFile.IsSorted)
					{
						var recordsList = new List<TimeValue>();
						var record = BinarySearch(openFile, time);
						if (!record.IsEmpty)
							recordsList.Add(record);

						if (forward)
						{
							while (openFile.File!.Position < openFile.File.Length &&
								recordsList.Count < count)
							{
								record = ReadRecord(openFile);
								if (!record.IsEmpty)
									recordsList.Add(record);
							}
						}
						else
						{
							// Jump back over the first-read (if any) and the next-to-read record
							int skipCount = record == TimeValue.Empty ? 1 : 2;
							long newPosition = openFile.File!.Position - openFile.RecordLength * skipCount;
							if (newPosition < 0)
								newPosition = 0;
							openFile.File!.Position = newPosition;

							while (openFile.File!.Position >= openFile.HeaderLength &&
								recordsList.Count < count)
							{
								record = ReadRecord(openFile);
								if (!record.IsEmpty)
									recordsList.Add(record);
								// Jump back over the just-read and the next-to-read record
								newPosition = openFile.File!.Position - openFile.RecordLength * 2;
								if (newPosition < 0)
									newPosition = 0;
								openFile.File!.Position = newPosition;
							}
						}
						records = recordsList;
					}
					else
					{
						openFile.File!.Position = openFile.HeaderLength;
						var recordsDict = new Dictionary<DateTime, TimeValue>();
						while (openFile.File.Position < openFile.File.Length)
						{
							var currentRecord = ReadRecord(openFile);
							if (forward && currentRecord.Time >= time ||
								!forward && currentRecord.Time <= time)
								recordsDict[currentRecord.Time] = currentRecord;
						}
						records = recordsDict
							.Where(kvp => !kvp.Value.IsEmpty)
							.OrderBy(kvp => forward ? kvp.Key.Ticks : -kvp.Key.Ticks)
							.Select(kvp => kvp.Value);
					}
				}
			}
			foreach (var record in records)
			{
				yield return record;
				count--;
				if (count == 0)
					yield break;
			}

			try
			{
				if (forward)
					fileTime += Config.Interval;
				else
					fileTime -= Config.Interval;
			}
			catch (ArgumentOutOfRangeException)
			{
				// We're way off, stop this
				break;
			}
		}
	}

	/// <summary>
	/// Performs a binary search in the sorted file for the record of the specified time.
	/// If the record exists, it is returned; otherwise an empty record is returned.
	/// After the search, the file position is either immediately after the returned record,
	/// or between the two adjacent records where the searched time would be.
	/// </summary>
	private TimeValue BinarySearch(OpenFileInfo openFile, DateTime time)
	{
		long startIndex = 0;
		long endIndex = (openFile.File!.Length - openFile.HeaderLength) / openFile.RecordLength - 1;
		var record = TimeValue.Empty;
		while (startIndex <= endIndex)
		{
			long midIndex = (startIndex + endIndex) / 2;
			openFile.File.Position = openFile.HeaderLength + midIndex * openFile.RecordLength;
			record = ReadRecord(openFile);

			if (record.Time == time)
				return record;

			if (record.Time < time)
				startIndex = midIndex + 1;
			else if (record.Time > time)
				endIndex = midIndex - 1;
		}
		if (record.Time == default)
		{
			// No record read, move the file position after the header
			openFile.File.Position = openFile.HeaderLength;
		}
		if (record.Time > time)
		{
			// Last read record time is too big, move the file position before the record
			openFile.File.Position -= openFile.RecordLength;
		}
		return TimeValue.Empty;
	}

	private void WriteRecord(TimeValue record, OpenFileInfo openFile)
	{
		openFile.File!.Write((byte)record.Flags);
		openFile.File.Write((uint)(record.Time - openFile.StartTime).TotalMilliseconds);
		openFile.File.WriteValue(record.Value, openFile.Config!.StorageType, openFile.Config.StorageFactor);
		if (openFile.Config.HasMinMaxValues)
		{
			openFile.File.WriteValue(record.MinValue, openFile.Config.StorageType, openFile.Config.StorageFactor);
			openFile.File.WriteValue(record.MaxValue, openFile.Config.StorageType, openFile.Config.StorageFactor);
		}
	}

	private TimeValue ReadRecord(OpenFileInfo openFile)
	{
		var flags = (TimeValueFlags)openFile.File!.ReadByte();
		var time = openFile.StartTime.AddMilliseconds(openFile.File!.ReadUInt32());
		double value = openFile.File.ReadValue(openFile.Config!.StorageType, openFile.Config.StorageFactor);
		double minValue = 0;
		double maxValue = 0;
		// The record layout follows the file header, which can differ from the series config
		if (openFile.Config.HasMinMaxValues)
		{
			minValue = openFile.File.ReadValue(openFile.Config.StorageType, openFile.Config.StorageFactor);
			maxValue = openFile.File.ReadValue(openFile.Config.StorageType, openFile.Config.StorageFactor);
		}
		if (!Config.HasMinMaxValues)
		{
			minValue = 0;
			maxValue = 0;
		}
		return new TimeValue(time, value, minValue, maxValue, flags);
	}

	public override void Flush()
	{
		ThrowIfDisposed();

		lock (locker)
		{
			ThrowIfDisposed();

			foreach (var openFile in openFiles.Values)
			{
				openFile.File?.Flush();
			}
		}
	}

	public override void ChangeLength(Duration newLength)
	{
		var newConfig = new TimeSeriesConfig(Config)
		{
			Length = newLength,
		};
		newConfig.Validate(isFlexible: true);

		Config = newConfig;
	}

	public override void Delete()
	{
		foreach (string fileName in System.IO.Directory.GetFiles(Directory, FileNamePrefix + "*" + FileNameExtension))
		{
			if (TryParseFileNameTime(Path.GetFileName(fileName), out _))
				File.Delete(fileName);
		}
		lock (locker)
		{
			cachedFileNames?.Clear();
		}
	}

	/// <summary>
	/// Returns the name of the file that contains the latest record, or null if the series contains
	/// no record.
	/// </summary>
	/// <remarks>
	/// Only call this within the <see cref="locker"/> lock.
	/// </remarks>
	private string? GetLatestRecordFileName()
	{
		// Records after now are in files that are never purged anyway, so now is a sufficient bound
		foreach (var record in GetLatest(timeProvider.GetUtcNow().UtcDateTime, 1))
		{
			return GetFileName(GetFileTime(record.Time));
		}
		return null;
	}

	/// <summary>
	/// Deletes all data files that only cover times before <see cref="TimeSeriesConfig.Length"/>
	/// ago.
	/// </summary>
	/// <remarks>
	/// The file that contains the latest record is always kept, however old it is. A series that is
	/// written rarely (like a setting that stays unchanged for months) would otherwise lose its
	/// current value and become empty.
	/// </remarks>
	public void PurgeFiles()
	{
		ThrowIfDisposed();

		var startFileTime = GetFileTime(StartTime);
		string startFileName = GetFileName(startFileTime);
		lock (locker)
		{
			ThrowIfDisposed();

			string? latestRecordFileName = GetLatestRecordFileName();

			foreach (string fullFileName in System.IO.Directory.GetFiles(Directory, FileNamePrefix + "*" + FileNameExtension))
			{
				string fileName = Path.GetFileName(fullFileName);
				if (TryParseFileNameTime(fileName, out _) &&
					string.CompareOrdinal(fileName, startFileName) < 0 &&
					fileName != latestRecordFileName)
				{
					if (openFiles.TryGetValue(fileName, out var openFile))
					{
						CloseFile(openFile);
						openFiles.Remove(fileName);
					}
					File.Delete(fullFileName);
					cachedFileNames?.Remove(fileName);
				}
			}
		}
	}

	public void Optimize()
	{
		ThrowIfDisposed();

		lock (locker)
		{
			ThrowIfDisposed();

			foreach (string fullFileName in System.IO.Directory.GetFiles(Directory, FileNamePrefix + "*" + FileNameExtension))
			{
				string fileName = Path.GetFileName(fullFileName);
				if (!TryParseFileNameTime(fileName, out _))
					continue;

				bool wasOpen = openFiles.TryGetValue(fileName, out var openFile);
				if (!wasOpen)
					openFile = OpenFile(fullFileName);
				if (openFile!.IsSorted && !openFile.HasEmptyRecords)
				{
					if (!wasOpen)
						CloseFile(openFile);
					continue;
				}

				// Create a new file (sorted, without empty records)
				var newFile = CreateFile(fullFileName + ".sorted", openFile.StartTime, isTemporary: true);
				newFile.File!.Position = newFile.HeaderLength;

				// This file is not sorted or has empty records
				openFile.File!.Position = openFile.HeaderLength;
				if (openFile.IsSorted)
				{
					// The file is at least sorted, so read all records and just skip empty ones.
					// Write each record directly to the new file, without buffering.
					while (openFile.File.Position < openFile.File.Length)
					{
						var currentRecord = ReadRecord(openFile);
						if (!currentRecord.IsEmpty)
							WriteRecord(currentRecord, newFile);
					}
				}
				else
				{
					// The records need to be sorted
					var recordsDict = new Dictionary<DateTime, TimeValue>();
					while (openFile.File.Position < openFile.File.Length)
					{
						var currentRecord = ReadRecord(openFile);
						recordsDict[currentRecord.Time] = currentRecord;
					}
					foreach (var record in recordsDict
						.Where(kvp => !kvp.Value.IsEmpty)
						.OrderBy(kvp => kvp.Key)
						.Select(kvp => kvp.Value))
					{
						WriteRecord(record, newFile);
					}
				}

				// Replace unsorted file with new one
				CloseFile(newFile);
				CloseFile(openFile);
				File.Move(fullFileName + ".sorted", fullFileName, true);

				if (wasOpen)
				{
					openFile = OpenFile(fullFileName);
					openFiles[fileName] = openFile;
				}
			}
		}
	}

	public override void ReleaseUnusedCachePages()
	{
		lock (locker)
		{
			foreach (var openFile in openFiles.Values)
			{
				openFile.File?.UnloadUnusedCachePages();
				openFile.File?.ResetUsedCachePages();
			}
		}
	}

	public override int UsedCachePages
	{
		get
		{
			lock (locker)
			{
				return openFiles.Values.Sum(file => file.File?.UsedCachePages ?? 0);
			}
		}
	}

	public FlexibleTimeSeriesLock GetLock()
	{
		Monitor.Enter(locker);
		return new FlexibleTimeSeriesLock(locker);
	}

	#endregion Data access
}

[ExcludeFromCodeCoverage]
public ref struct FlexibleTimeSeriesLock : IDisposable
{
	private readonly object locker;
	private bool isDisposed;

	internal FlexibleTimeSeriesLock(object locker)
	{
		this.locker = locker;
	}

	public void Dispose()
	{
		if (!isDisposed)
		{
			isDisposed = true;
			Monitor.Exit(locker);
		}
	}
}
