namespace Unclassified.TimeData.Storage;

/// <summary>
/// Flags that control how an add/update operation is processed by a <see cref="TimeSeries"/>. These
/// are separate from a record's own <see cref="TimeValueFlags"/> quality flags: they affect the
/// storage operation, not the meaning of the stored value.
/// </summary>
[Flags]
public enum ProcessingFlags
{
	/// <summary>
	/// No special processing. The record is added or updated normally.
	/// </summary>
	None = 0,

	/// <summary>
	/// The record is validated and raises the normal <see cref="TimeSeries.RecordAdded"/>
	/// notification (and participates in buffering), but is not written to storage. Used to deliver a
	/// transient, live-only value through the series' single consumption channel without persisting it.
	/// </summary>
	DoNotPersist = 0b1
}
