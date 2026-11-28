namespace Unclassified.TimeData;

/// <summary>
/// Converts times between universal time and the local time of a time zone, including the local
/// times that a change to daylight saving time skips.
/// </summary>
/// <remarks>
/// A local time in the gap that a change to daylight saving time skips is converted at the first
/// valid local time after the gap, and the moment of the change is converted back to the start of
/// the gap. So a fixed-grid slot that starts at a skipped time, like midnight on a day whose change
/// happens at midnight, starts at the first valid time and keeps its aligned local slot time.
/// <see cref="TimeZoneInfo"/> alone rejects a skipped local time.
/// </remarks>
internal static class TimeZoneConversion
{
	/// <summary>
	/// Converts a local time in <paramref name="timeZone"/> to universal time.
	/// </summary>
	/// <param name="localTime">The local time. Its <see cref="DateTime.Kind"/> is ignored.</param>
	/// <param name="timeZone">The time zone of <paramref name="localTime"/>.</param>
	/// <returns>The universal time, with <see cref="DateTimeKind.Utc"/>.</returns>
	public static DateTime ToUniversalTime(DateTime localTime, TimeZoneInfo timeZone)
	{
		var time = DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified);
		if (timeZone.IsInvalidTime(time))
			time = GetFirstValidTime(time, timeZone);
		return TimeZoneInfo.ConvertTimeToUtc(time, timeZone);
	}

	/// <summary>
	/// Converts a universal time to the local time in <paramref name="timeZone"/>.
	/// </summary>
	/// <param name="utcTime">The universal time.</param>
	/// <param name="timeZone">The time zone to convert to.</param>
	/// <returns>The local time, with the <see cref="DateTime.Kind"/> that
	///   <see cref="TimeZoneInfo.ConvertTimeFromUtc"/> gives it.</returns>
	public static DateTime ToLocalTime(DateTime utcTime, TimeZoneInfo timeZone)
	{
		var localTime = TimeZoneInfo.ConvertTimeFromUtc(utcTime, timeZone);
		if (!timeZone.SupportsDaylightSavingTime || utcTime == DateTime.MinValue)
			return localTime;

		// At the moment of a change to daylight saving time, the local time jumps over the gap
		var localTimeBefore = TimeZoneInfo.ConvertTimeFromUtc(utcTime.AddTicks(-1), timeZone);
		return localTime - localTimeBefore > TimeSpan.FromTicks(1) ?
			localTimeBefore.AddTicks(1) :
			localTime;
	}

	private static DateTime GetFirstValidTime(DateTime invalidTime, TimeZoneInfo timeZone)
	{
		// Time zone changes happen on whole minutes, so the gap ends on one
		var time = invalidTime.AddTicks(-(invalidTime.Ticks % TimeSpan.TicksPerMinute));
		while (timeZone.IsInvalidTime(time))
		{
			time = time.AddMinutes(1);
		}
		return time;
	}
}
