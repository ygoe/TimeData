namespace Unclassified.TimeData.UnitTests;

/// <summary>
/// Tests for <see cref="TimeZoneConversion"/>, which also converts the local times that a change to
/// daylight saving time skips.
/// </summary>
/// <remarks>
/// The tests use <see cref="TestTimeZones.MidnightDaylightSaving"/>, which skips 00:00 to 01:00
/// local on March 31.
/// </remarks>
[TestClass]
public class TimeZoneConversionShould
{
	private static readonly TimeZoneInfo timeZone = TestTimeZones.MidnightDaylightSaving;

	/// <summary>
	/// Checks that a local time skipped by the daylight saving change converts to the UTC time of
	/// the change.
	/// </summary>
	[TestMethod]
	[DataRow(0, 0)]
	[DataRow(0, 30)]
	public void ConvertSkippedLocalTimeAtFirstValidTime(int hour, int minute)
	{
		var localTime = new DateTime(2024, 3, 31, hour, minute, 0);

		var utcTime = TimeZoneConversion.ToUniversalTime(localTime, timeZone);

		Assert.AreEqual(new DateTime(2024, 3, 31, 0, 0, 0, DateTimeKind.Utc), utcTime);
		Assert.AreEqual(DateTimeKind.Utc, utcTime.Kind);
	}

	/// <summary>
	/// Checks that the UTC moment of the daylight saving change converts to the first skipped local
	/// time.
	/// </summary>
	[TestMethod]
	public void ConvertMomentOfChangeToStartOfSkippedTimes()
	{
		var utcTime = new DateTime(2024, 3, 31, 0, 0, 0, DateTimeKind.Utc);

		var localTime = TimeZoneConversion.ToLocalTime(utcTime, timeZone);

		Assert.AreEqual(new DateTime(2024, 3, 31, 0, 0, 0).Ticks, localTime.Ticks);
	}

	/// <summary>
	/// Checks that times outside the skipped range convert like <see cref="TimeZoneInfo"/> does,
	/// and back to the same UTC time.
	/// </summary>
	[TestMethod]
	[DataRow(2024, 3, 30, 23, 59)]
	[DataRow(2024, 3, 31, 0, 1)]
	[DataRow(2024, 7, 1, 12, 0)]
	public void ConvertOtherTimesLikeTimeZoneInfo(int year, int month, int day, int hour, int minute)
	{
		var utcTime = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc);

		var localTime = TimeZoneConversion.ToLocalTime(utcTime, timeZone);

		Assert.AreEqual(TimeZoneInfo.ConvertTimeFromUtc(utcTime, timeZone), localTime);
		Assert.AreEqual(utcTime, TimeZoneConversion.ToUniversalTime(localTime, timeZone));
	}
}
