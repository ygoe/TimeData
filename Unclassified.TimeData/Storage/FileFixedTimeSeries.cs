using System.Text;

namespace Unclassified.TimeData.Storage;

/// <summary>
/// A time series that stores records at a fixed time grid in a single file.
/// </summary>
/// <remarks>
/// <para>
/// The file is named <c>{fileNamePrefix}.db</c> and works as a ring buffer of fixed size: the slot
/// of a record follows from its time, so writing a record overwrites its slot in place and the file
/// never grows beyond <see cref="FixedTimeSeries.MaxRecordCount"/> records. Each record takes one
/// byte for its flags plus the size of the <see cref="TimeSeriesConfig.StorageType"/>, three times
/// with <see cref="TimeSeriesConfig.HasMinMaxValues"/>.
/// </para>
/// <para>
/// The file stays open until the series is disposed. Changes are written to the disk on
/// <see cref="Flush"/> and <see cref="TimeSeries.Dispose()"/>.
/// </para>
/// </remarks>
public class FileFixedTimeSeries : FixedTimeSeries
{
	#region Constants

	private const string FileSignature = "TSDBfi";

	#endregion Constants

	#region Private data

	private readonly Lock locker = new();
	internal readonly string fileName;

	private TimeSeriesFile? file;
	private bool useUniversalTime;
	private DateTime latestTime;
	private uint latestIndex = uint.MaxValue;
	private int headerLength;
	private int recordLength;

	// TODO: Add timer to close file when unused for a while (like in FlexibleTimeSeries)
	// - Then apply the same structure with OpenFileInfo from FlexibleTimeSeries and extract shared code

	#endregion Private data

	#region Constructors

	/// <summary>
	/// Initializes a new instance of the <see cref="FileFixedTimeSeries"/> class, opening the
	/// existing file or creating a new one.
	/// </summary>
	/// <param name="directory">The directory that holds the data file. It must exist.</param>
	/// <param name="fileNamePrefix">The name of the data file, without the <c>.db</c>
	///   extension.</param>
	/// <param name="createConfig">The configuration of the series. It is used to create a new file
	///   and to check an existing one. Its <see cref="TimeSeriesConfig.TimeZone"/> is always used,
	///   because the file does not store it.</param>
	/// <param name="allowRecreate">Allows a <see cref="TimeSeriesConfig.Length"/> that differs from
	///   the existing file, by copying the records into a file of the new length (see
	///   <see cref="ChangeLength"/>). Without it, a different length throws.</param>
	/// <param name="autoConfig">Takes the whole configuration from the existing file, except for
	///   the time zone, without checking <paramref name="createConfig"/>. The file must
	///   exist.</param>
	/// <remarks>
	/// An existing file keeps its storage type, storage factor and min/max setting even if
	/// <paramref name="createConfig"/> specifies others; <see cref="TimeSeries.Config"/> shows the
	/// values in effect. A different <see cref="TimeSeriesConfig.Interval"/> is never accepted,
	/// because the records could not be mapped to the new grid.
	/// </remarks>
	/// <exception cref="ArgumentException"><paramref name="createConfig"/> is invalid (see
	///   <see cref="TimeSeriesConfig.Validate"/>).</exception>
	/// <exception cref="InvalidOperationException">The existing file has a different interval, or
	///   a different length without <paramref name="allowRecreate"/>.</exception>
	/// <exception cref="FileNotFoundException"><paramref name="autoConfig"/> is set and the file
	///   does not exist.</exception>
	/// <exception cref="FormatException">The existing file is no fixed time series
	///   file.</exception>
	/// <exception cref="NotSupportedException">The existing file has an unsupported format
	///   version.</exception>
	public FileFixedTimeSeries(string directory, string fileNamePrefix, TimeSeriesConfig createConfig, bool allowRecreate = false, bool autoConfig = false)
		: base(directory, fileNamePrefix)
	{
		fileName = Path.Combine(Directory, FileNamePrefix + ".db");
		if (!autoConfig)
			createConfig.Validate(isFlexible: false);

		if (File.Exists(fileName))
		{
			OpenFile();
			TimeSeriesConfig readConfig;
			bool recreateNeeded;
			try
			{
				readConfig = ReadFileHeader(createConfig.TimeZone);
				recreateNeeded = !autoConfig && CompareConfig(readConfig, createConfig, allowRecreate);
			}
			catch
			{
				// The caller gets no instance to dispose
				CloseFile();
				throw;
			}
			Config = readConfig;
			if (recreateNeeded)
			{
				SetHeaderAndRecordLength();
				ChangeLength(createConfig.Length);
			}
		}
		else
		{
			if (autoConfig)
				throw new FileNotFoundException("File must exist for automatic configuration.");
			Config = createConfig;

			useUniversalTime = DetermineUseUniversalTime(Config);

			CreateFile();
			WriteFileHeader();
			// Don't leave the file empty until the next interval flushing
			file!.Flush();
		}
		SetHeaderAndRecordLength();

		long extraLength = (file!.Length - headerLength) % recordLength;
		if (extraLength > 0)
		{
			// The file contains an incomplete record at the end. This will lead to read failures.
			// Delete the extra data in the file.
			file.Length -= extraLength;
		}
	}

	#endregion Constructors

	#region Properties

	/// <inheritdoc/>
	public override bool UseUniversalTime => useUniversalTime;

	/// <summary>
	/// Gets the earliest time that can be stored in this series.
	/// </summary>
	/// <remarks>
	/// It lies <see cref="TimeSeriesConfig.Length"/> before <see cref="EndTime"/>, in the stored
	/// time zone, or is <see cref="DateTime.MinValue"/> while the file is empty.
	/// </remarks>
	public override DateTime StartTime =>
		latestTime > DateTime.MinValue ? latestTime - Config.Length : DateTime.MinValue;

	/// <inheritdoc/>
	public override DateTime EndTime => latestTime;

	#endregion Properties

	#region File management

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			CloseFile();
		}
		base.Dispose(disposing);
	}

	private static bool CompareConfig(TimeSeriesConfig readConfig, TimeSeriesConfig createConfig, bool allowRecreate)
	{
		bool recreateNeeded = false;
		if (readConfig.Interval != createConfig.Interval)
		{
			throw new InvalidOperationException($"Configured interval ({createConfig.Interval}) does not match existing file ({readConfig.Interval}).");
		}
		if (readConfig.Length != createConfig.Length)
		{
			if (allowRecreate)
			{
				recreateNeeded = true;
			}
			else
			{
				throw new InvalidOperationException($"Configured length ({createConfig.Length}) does not match existing file ({readConfig.Length}).");
			}
		}
		return recreateNeeded;
	}

	private void OpenFile()
	{
		file ??= TimeSeriesFile.Open(fileName);
	}

	private void CreateFile()
	{
		file ??= TimeSeriesFile.CreateNew(fileName);
	}

	private void CloseFile()
	{
		file?.Dispose();
		file = null;
	}

	/// <summary>
	/// Reads the configuration and the latest record position from the file header.
	/// </summary>
	/// <param name="timeZone">The time zone of the returned config, which the file does not store.</param>
	private TimeSeriesConfig ReadFileHeader(TimeZoneInfo timeZone)
	{
		if (file == null)
			throw new InvalidOperationException("File not opened.");

		headerLength = 0;
		file.Position = 0;

		string signature = Encoding.ASCII.GetString(file.ReadBytes(FileSignature.Length));
		if (signature != FileSignature)
			throw new FormatException("Invalid file signature.");

		byte version = file.ReadByte();
		if (version != 1)
			throw new NotSupportedException($"File format version {version} is not supported.");

		var storageType = (TimeSeriesStorageType)file.ReadByte();
		double storageFactor = file.ReadDouble();

		long intervalTicks = file.ReadInt64();
		int intervalMonths = file.ReadInt32();
		var interval = new Duration(intervalTicks, intervalMonths);

		long lengthTicks = file.ReadInt64();
		int lengthMonths = file.ReadInt32();
		var length = new Duration(lengthTicks, lengthMonths);

		bool hasMinMaxValues = file.ReadBoolean();

		useUniversalTime = file.ReadBoolean();

		latestIndex = file.ReadUInt32();
		latestTime = new DateTime(file.ReadInt64(), useUniversalTime ? DateTimeKind.Utc : DateTimeKind.Local);

		return new()
		{
			StorageType = storageType,
			StorageFactor = storageFactor,
			Interval = interval,
			Length = length,
			HasMinMaxValues = hasMinMaxValues,
			TimeZone = timeZone
		};
	}

	private void WriteFileHeader()
	{
		if (file == null)
			throw new InvalidOperationException("File not opened.");

		file.Position = 0;

		file.Write(Encoding.ASCII.GetBytes(FileSignature));

		byte version = 1;
		file.Write(version);

		file.Write((byte)Config.StorageType);
		file.Write(Config.StorageFactor);

		file.Write(Config.Interval.Ticks);
		file.Write(Config.Interval.Months);

		file.Write(Config.Length.Ticks);
		file.Write(Config.Length.Months);

		file.Write(Config.HasMinMaxValues);

		file.Write(useUniversalTime);

		file.Write(latestIndex);
		file.Write(latestTime.Ticks);
	}

	private void SetHeaderAndRecordLength()
	{
		headerLength = (int)file!.Position;

		// The number of bytes for the storage type
		recordLength = Config.StorageType switch
		{
			TimeSeriesStorageType.Int8 => 1,
			TimeSeriesStorageType.Int16 => 2,
			TimeSeriesStorageType.Int32 => 4,
			TimeSeriesStorageType.Float16 => 2,
			TimeSeriesStorageType.Float32 => 4,
			TimeSeriesStorageType.Float64 => 8,
			_ => throw new NotSupportedException($"Storage type {Config.StorageType} is not supported.")
		};
		// Min and max values have the same type
		if (Config.HasMinMaxValues)
		{
			recordLength *= 3;
		}
		// Add the slot options field (1 byte)
		recordLength++;
	}

	private void UpdateFileHeader()
	{
		if (file == null)
			throw new InvalidOperationException("File not opened.");

		file.Position = headerLength - (sizeof(uint) + sizeof(long));

		file.Write(latestIndex);
		file.Write(latestTime.Ticks);
	}

	#endregion File management

	#region Data access

	/// <inheritdoc/>
	public override void AddOrUpdate(TimeValue record, ProcessingFlags processingFlags = ProcessingFlags.None)
	{
		ThrowIfDisposed();
		record.Validate();
		if (record.Time == default)
			throw new ArgumentException("Cannot add or update a record without a time.");

		AdaptTimeZone(ref record, useUniversalTime);

		bool recordWritten = false;
		lock (locker)
		{
			ThrowIfDisposed();

			if (!Config.Interval.IsAligned(record.Time))
				throw new ArgumentException("The record time is not aligned to the file interval.");
			if (file == null)
				throw new InvalidOperationException("File not opened.");

			if ((processingFlags & ProcessingFlags.DoNotPersist) != 0)
			{
				// Validated above, but emit without touching the file
				recordWritten = true;
			}
			else if (latestIndex == uint.MaxValue)
			{
				// The file is empty, just start it here
				WriteRecordToEmptyFile(record);
				recordWritten = true;
			}
			else if (record.Time > latestTime)
			{
				// Shift the file's time range to the new value, erasing all new slots
				long indexIncrement = Config.Interval.CountSteps(latestTime, record.Time);
				if (indexIncrement >= MaxRecordCount)
				{
					// The new record is so far in the future that all others will be erased,
					// empty the file and start with an empty file
					file.Length = headerLength;
					WriteRecordToEmptyFile(record);
					recordWritten = true;
				}
				else
				{
					// Set the new base time and erase all old records in the remapped slots
					while (true)
					{
						latestTime += Config.Interval;
						latestIndex = (uint)((latestIndex + 1) % MaxRecordCount);
						if (latestTime >= record.Time)
							break;
						WriteRecord(TimeValue.EmptyFor(latestTime));
					}
					recordWritten = WriteRecord(record);

					// Update the file's time range in the header
					UpdateFileHeader();
				}
			}
			else
			{
				// The new record is within the current file time range, just write to the
				// designated index if not too old
				recordWritten = WriteRecord(record);
			}
		}

		if (recordWritten)
			RaiseRecordAdded(record);
	}

	/// <inheritdoc/>
	public override TimeValue Get(DateTime time)
	{
		ThrowIfDisposed();

		AdaptTimeZone(ref time, useUniversalTime);

		lock (locker)
		{
			ThrowIfDisposed();

			if (file == null)
				throw new InvalidOperationException("File not opened.");
			if (!Config.Interval.IsAligned(time))
				return TimeValue.Empty;

			long index = GetIndex(time);
			if (index == -1)
				return TimeValue.Empty;

			file.Position = headerLength + index * recordLength;
			if (file.Position >= file.Length)
				return TimeValue.Empty;

			AdaptTimeZone(ref time, useUniversalTime: true);
			return ReadRecord(time);
		}
	}

	private void WriteRecordToEmptyFile(TimeValue record)
	{
		latestIndex = 0;
		latestTime = record.Time;
		UpdateFileHeader();
		WriteRecord(record);
	}

	private bool WriteRecord(TimeValue record)
	{
		long index = GetIndex(record.Time);
		if (index == -1)
			return false;

		long newPosition = headerLength + index * recordLength;

		if (newPosition > file!.Length)
		{
			// We want to write after the end of the file, making it longer. But that would fill
			// all records in between with 0 bytes, generating invalid records. So, first fill the
			// skipped area with empty records.
			file.Position = file.Length;
			do
			{
				file.Write((byte)TimeValueFlags.EmptyRecord);
				file.WriteValue(0, Config.StorageType, Config.StorageFactor);
				if (Config.HasMinMaxValues)
				{
					file.WriteValue(0, Config.StorageType, Config.StorageFactor);
					file.WriteValue(0, Config.StorageType, Config.StorageFactor);
				}
			}
			while (newPosition > file.Length);
		}

		file.Position = newPosition;

		file.Write((byte)record.Flags);
		file.WriteValue(record.Value, Config.StorageType, Config.StorageFactor);
		if (Config.HasMinMaxValues)
		{
			file.WriteValue(record.MinValue, Config.StorageType, Config.StorageFactor);
			file.WriteValue(record.MaxValue, Config.StorageType, Config.StorageFactor);
		}
		return true;
	}

	private long GetIndex(DateTime time)
	{
		if (time == latestTime)
			return latestIndex;
		if (time > latestTime)
			return -1;
		if (time <= latestTime - Config.Length)
			return -1;

		long index = latestIndex - Config.Interval.CountSteps(time, latestTime);
		if (index < 0)
			index += MaxRecordCount;
		if (index < 0)
			throw new ArgumentOutOfRangeException(nameof(time), "The time is too old. Should not happen here.");
		return index;
	}

	private TimeValue ReadRecord(DateTime time)
	{
		var flags = (TimeValueFlags)file!.ReadByte();
		double value = file.ReadValue(Config.StorageType, Config.StorageFactor);
		double minValue = 0;
		double maxValue = 0;
		if (Config.HasMinMaxValues)
		{
			minValue = file.ReadValue(Config.StorageType, Config.StorageFactor);
			maxValue = file.ReadValue(Config.StorageType, Config.StorageFactor);
		}
		return new TimeValue(time, value, minValue, maxValue, flags);
	}

	/// <inheritdoc/>
	public override void Flush()
	{
		ThrowIfDisposed();

		lock (locker)
		{
			ThrowIfDisposed();

			file!.Flush();
		}
	}

	/// <inheritdoc/>
	public override void ChangeLength(Duration newLength)
	{
		ThrowIfDisposed();

		var newConfig = new TimeSeriesConfig(Config)
		{
			Length = newLength,
		};
		newConfig.Validate(isFlexible: false);

		lock (locker)
		{
			ThrowIfDisposed();

			// Copy the records to a new file with the changed length
			string tmpPrefix = "~tmp~" + FileNamePrefix;
			// A leftover from an interrupted earlier call would be reopened with its stale records
			File.Delete(Path.Combine(Directory, tmpPrefix + ".db"));
			var newSeries = new FileFixedTimeSeries(Directory, tmpPrefix, newConfig);
			foreach (var record in GetRange(DateTime.MinValue, DateTime.MaxValue))
			{
				newSeries.AddOrUpdate(record);
			}
			newSeries.Dispose();

			// Replace the file
			CloseFile();
			File.Move(newSeries.fileName, fileName, true);
			OpenFile();
			ResetMaxRecordCount();
			var readConfig = ReadFileHeader(Config.TimeZone);
			Config = readConfig;
			SetHeaderAndRecordLength();
		}
	}

	/// <inheritdoc/>
	public override void Delete()
	{
		lock (locker)
		{
			File.Delete(fileName);
		}
	}

	/// <inheritdoc/>
	public override void ReleaseUnusedCachePages()
	{
		lock (locker)
		{
			file?.UnloadUnusedCachePages();
			file?.ResetUsedCachePages();
		}
	}

	/// <inheritdoc/>
	public override int UsedCachePages
	{
		get
		{
			lock (locker)
			{
				return file?.UsedCachePages ?? 0;
			}
		}
	}

	#endregion Data access
}
