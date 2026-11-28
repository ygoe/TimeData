namespace Unclassified.TimeData.UnitTests.TestSupport;

/// <summary>
/// Custom time zones for tests that need a daylight saving time change no real time zone has.
/// </summary>
internal static class TestTimeZones
{
	/// <summary>
	/// A time zone at UTC+0 whose daylight saving time of 1 hour starts at midnight on March 31
	/// and ends at 01:00 on October 27, so 00:00 to 01:00 on March 31 is skipped.
	/// </summary>
	public static TimeZoneInfo MidnightDaylightSaving { get; } = CreateMidnightDaylightSaving();

	private static TimeZoneInfo CreateMidnightDaylightSaving()
	{
		var start = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 3, 31);
		var end = TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 1, 0, 0), 10, 27);
		var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
			DateTime.MinValue.Date,
			DateTime.MaxValue.Date,
			TimeSpan.FromHours(1),
			start,
			end);
		return TimeZoneInfo.CreateCustomTimeZone(
			"MidnightDst",
			TimeSpan.Zero,
			"MidnightDst",
			"Standard",
			"Daylight",
			[rule]);
	}
}
