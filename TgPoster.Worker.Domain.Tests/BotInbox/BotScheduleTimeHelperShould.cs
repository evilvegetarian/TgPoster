using Shouldly;
using TgPoster.Worker.Domain.UseCases.BotInbox;

namespace TgPoster.Worker.Domain.Tests.BotInbox;

public sealed class BotScheduleTimeHelperShould
{
	[Theory]
	[InlineData(0, "UTC")]
	[InlineData(180, "UTC+3")]
	[InlineData(330, "UTC+5:30")]
	[InlineData(-300, "UTC-5")]
	public void FormatOffsetCorrectly(int minutes, string expected)
	{
		BotScheduleTimeHelper.FormatOffset(minutes).ShouldBe(expected);
	}

	[Theory]
	[InlineData("UTC", true, "UTC")]
	[InlineData("0", true, "UTC")]
	[InlineData("+3", true, "Europe/Moscow")]
	[InlineData("UTC+5", true, "Asia/Yekaterinburg")]
	[InlineData("-5", true, "America/New_York")]
	[InlineData("Europe/Berlin", true, "Europe/Berlin")]
	[InlineData("America/New_York", true, "America/New_York")]
	[InlineData("+15", false, "")]
	[InlineData("+3:10", false, "")]
	[InlineData("abc", false, "")]
	public void ParseTimeZoneInput(string input, bool expectedSuccess, string expectedIana)
	{
		var ok = BotScheduleTimeHelper.TryParseTimeZone(input, out var ianaId);

		ok.ShouldBe(expectedSuccess);
		if (expectedSuccess)
		{
			ianaId.ShouldBe(expectedIana);
		}
	}

	[Fact]
	public void ParseSpaceAndCommaSeparatedTimesAndDeduplicate()
	{
		var ok = BotScheduleTimeHelper.TryParseDayTimes("18:00, 9:30 14:00 09:30", out var times, out var error);

		ok.ShouldBeTrue();
		error.ShouldBeNull();
		times.ShouldBe([new TimeOnly(9, 30), new TimeOnly(14, 0), new TimeOnly(18, 0)]);
	}

	[Theory]
	[InlineData("09:00-15:00 2ч", new[] { "09:00", "11:00", "13:00", "15:00" })]
	[InlineData("10:00-13:00 90м", new[] { "10:00", "11:30", "13:00" })]
	[InlineData("08:00-11:00 1:30", new[] { "08:00", "09:30", "11:00" })]
	public void ParseIntervalFormat(string input, string[] expected)
	{
		var ok = BotScheduleTimeHelper.TryParseDayTimes(input, out var times, out var error);

		ok.ShouldBeTrue(error);
		times.Select(t => t.ToString("HH:mm")).ShouldBe(expected);
	}

	[Theory]
	[InlineData("18:00-09:00 2ч")]
	[InlineData("09:00-12:00 2м")]
	[InlineData("25:00 10:00")]
	public void RejectInvalidDayTimesInput(string input)
	{
		var ok = BotScheduleTimeHelper.TryParseDayTimes(input, out _, out var error);

		ok.ShouldBeFalse();
		error.ShouldNotBeNullOrWhiteSpace();
	}

	[Fact]
	public void ShiftDaysAcrossMidnightBidirectionally_ForPositiveOffset()
	{
		// Вторник 02:00 в UTC+5 = Понедельник 21:00 в UTC
		var local = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Tuesday] = [new TimeOnly(2, 0)]
		};

		var utc = BotScheduleTimeHelper.ToUtcSchedule(local, 300);

		utc.ShouldContainKey(DayOfWeek.Monday);
		utc[DayOfWeek.Monday].ShouldBe([new TimeOnly(21, 0)]);
		utc.ContainsKey(DayOfWeek.Tuesday).ShouldBeFalse();

		var backToLocal = BotScheduleTimeHelper.ToLocalSchedule(utc, 300);

		backToLocal.ShouldContainKey(DayOfWeek.Tuesday);
		backToLocal[DayOfWeek.Tuesday].ShouldBe([new TimeOnly(2, 0)]);
	}

	[Fact]
	public void ShiftDaysAcrossMidnightBidirectionally_ForNegativeOffset()
	{
		// Воскресенье 23:00 в UTC-3 = Понедельник 02:00 в UTC
		var local = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Sunday] = [new TimeOnly(23, 0)]
		};

		var utc = BotScheduleTimeHelper.ToUtcSchedule(local, -180);

		utc.ShouldContainKey(DayOfWeek.Monday);
		utc[DayOfWeek.Monday].ShouldBe([new TimeOnly(2, 0)]);

		var backToLocal = BotScheduleTimeHelper.ToLocalSchedule(utc, -180);

		backToLocal.ShouldContainKey(DayOfWeek.Sunday);
		backToLocal[DayOfWeek.Sunday].ShouldBe([new TimeOnly(23, 0)]);
	}

	[Theory]
	[InlineData(1, 23, 30)]
	[InlineData(7, 22, 30)]
	public void ShiftDaysBidirectionallyWithIanaTimeZone_AcrossDst(int month, int expectedUtcHour, int expectedUtcMinute)
	{
		var instant = new DateTimeOffset(2026, month, 15, 12, 0, 0, TimeSpan.Zero);
		var local = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Tuesday] = [new TimeOnly(0, 30)]
		};

		var utc = BotScheduleTimeHelper.ToUtcSchedule(local, "Europe/Berlin", instant);

		utc.ShouldContainKey(DayOfWeek.Monday);
		utc[DayOfWeek.Monday].ShouldBe([new TimeOnly(expectedUtcHour, expectedUtcMinute)]);

		var backToLocal = BotScheduleTimeHelper.ToLocalSchedule(utc, "Europe/Berlin", instant);

		backToLocal.ShouldContainKey(DayOfWeek.Tuesday);
		backToLocal[DayOfWeek.Tuesday].ShouldBe([new TimeOnly(0, 30)]);
	}

	[Theory]
	[InlineData(0, "выкл")]
	[InlineData(-5, "выкл")]
	[InlineData(15, "±15 мин")]
	public void FormatTimeJitterCorrectly(int minutes, string expected)
	{
		BotScheduleTimeHelper.FormatTimeJitter(minutes).ShouldBe(expected);
	}

	[Theory]
	[InlineData("0", true, 0)]
	[InlineData("выкл", true, 0)]
	[InlineData("off", true, 0)]
	[InlineData("15", true, 15)]
	[InlineData("±15 мин", true, 15)]
	[InlineData("+-10m", true, 10)]
	[InlineData("+60", true, 60)]
	[InlineData("-5", false, 0)]
	[InlineData("61", false, 0)]
	[InlineData("abc", false, 0)]
	public void ParseTimeJitter(string input, bool expectedSuccess, int expectedMinutes)
	{
		var ok = BotScheduleTimeHelper.TryParseTimeJitter(input, out var minutes, out var error);

		ok.ShouldBe(expectedSuccess);
		if (expectedSuccess)
		{
			error.ShouldBeNull();
			minutes.ShouldBe(expectedMinutes);
		}
		else
		{
			error.ShouldNotBeNullOrWhiteSpace();
		}
	}

	[Theory]
	[InlineData("UTC", 1, "UTC")]
	[InlineData("Europe/Moscow", 1, "Москва (UTC+3)")]
	[InlineData("Asia/Yekaterinburg", 1, "Екатеринбург (UTC+5)")]
	[InlineData("Europe/Berlin", 1, "Берлин (UTC+1)")]
	[InlineData("Europe/Berlin", 7, "Берлин (UTC+2)")]
	[InlineData(null, 1, "UTC")]
	public void FormatTimeZoneLabelCorrectly(string? timeZoneId, int month, string expected)
	{
		var instant = new DateTimeOffset(2026, month, 15, 12, 0, 0, TimeSpan.Zero);
		BotScheduleTimeHelper.FormatTimeZoneLabel(timeZoneId, instant).ShouldBe(expected);
	}

	[Theory]
	[InlineData("Москва", true, "Europe/Moscow")]
	[InlineData("мск", true, "Europe/Moscow")]
	[InlineData("Екатеринбург", true, "Asia/Yekaterinburg")]
	[InlineData("екб", true, "Asia/Yekaterinburg")]
	[InlineData("Калининград", true, "Europe/Kaliningrad")]
	[InlineData("Владивосток", true, "Asia/Vladivostok")]
	[InlineData("Камчатка", true, "Asia/Kamchatka")]
	[InlineData("Берлин", true, "Europe/Berlin")]
	[InlineData("Нью-Йорк", true, "America/New_York")]
	[InlineData("мск+2", true, "Asia/Yekaterinburg")]
	[InlineData("msk-1", true, "Europe/Kaliningrad")]
	[InlineData("мск+15", false, "")]
	[InlineData("неизвестный", false, "")]
	public void ParseCityIanaAndMoscowRelativeTimeZone(string input, bool expectedSuccess, string expectedIana)
	{
		var ok = BotScheduleTimeHelper.TryParseTimeZone(input, out var ianaId);

		ok.ShouldBe(expectedSuccess);
		if (expectedSuccess)
		{
			ianaId.ShouldBe(expectedIana);
		}
	}

	[Theory]
	[InlineData("25.12.2026 18:30", "Europe/Moscow", "2026-12-25T15:30:00+00:00")]
	[InlineData("2026-12-25 18:30", "Europe/Moscow", "2026-12-25T15:30:00+00:00")]
	[InlineData("25.12 18:30", "Europe/Moscow", "2026-12-25T15:30:00+00:00")]
	[InlineData("10.01 09:00", "Europe/Moscow", "2027-01-10T06:00:00+00:00")]
	[InlineData("сегодня 18:00", "Europe/Moscow", "2026-12-06T15:00:00+00:00")]
	[InlineData("завтра 14:00", "Europe/Moscow", "2026-12-07T11:00:00+00:00")]
	[InlineData("послезавтра 09:15", "Europe/Moscow", "2026-12-08T06:15:00+00:00")]
	[InlineData("16:30", "Europe/Moscow", "2026-12-06T13:30:00+00:00")]
	[InlineData("14:00", "Europe/Moscow", "2026-12-07T11:00:00+00:00")]
	[InlineData("+30м", "Europe/Moscow", "2026-12-06T12:30:00+00:00")]
	[InlineData("+2ч", "Europe/Moscow", "2026-12-06T14:00:00+00:00")]
	[InlineData("+1ч 30м", "UTC", "2026-12-06T13:30:00+00:00")]
	public void ParsePostDateTime_WithTimeZoneAndFormats(string input, string timeZoneId, string expectedUtcIso)
	{
		// 2026-12-06 12:00 UTC = 15:00 Europe/Moscow
		var utcNow = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

		var ok = BotScheduleTimeHelper.TryParsePostDateTime(input, timeZoneId, utcNow, out var utcTime, out var error);

		ok.ShouldBeTrue(error);
		error.ShouldBeNull();
		utcTime.ShouldBe(DateTimeOffset.Parse(expectedUtcIso));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("сегодня 14:00")]
	[InlineData("01.12.2026 10:00")]
	[InlineData("31.02 12:00")]
	[InlineData("+0м")]
	[InlineData("+400д")]
	[InlineData("абракадабра")]
	public void RejectInvalidOrPastPostDateTime(string input)
	{
		var utcNow = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

		var ok = BotScheduleTimeHelper.TryParsePostDateTime(input, "Europe/Moscow", utcNow, out _, out var error);

		ok.ShouldBeFalse();
		error.ShouldNotBeNullOrWhiteSpace();
	}
}
