using Shared.Services;
using Shouldly;
using TgPoster.Exceptions.Base;
using TgPoster.Exceptions.BadRequest;

namespace Shared.Tests;

public sealed class TimePostingServiceShould
{
	private static readonly DateTimeOffset From = new(2026, 10, 19, 10, 0, 0, TimeSpan.Zero);
	private readonly TimePostingService sut = new();

	[Fact]
	public void GetTimeForPosting_ScheduleTimeNull_ThrowsException()
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>();
		var existingTimes = new List<DateTimeOffset>();
		Should.Throw<DomainException>(() => sut.GetTimeForPosting(5, scheduleTime, existingTimes));
	}

	[Fact]
	public void GetTimeForPosting_ForCurrentDay_ReturnPostingTimes()
	{
		var now = DateTimeOffset.UtcNow;
		var currentDay = now.DayOfWeek;

		var currentTimeOnly = TimeOnly.FromDateTime(now.UtcDateTime);
		var futureTime = currentTimeOnly.Add(TimeSpan.FromMinutes(22));
		var futureTime2 = currentTimeOnly.Add(TimeSpan.FromMinutes(14));

		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			{ currentDay, [futureTime2, futureTime] }
		};

		var existingTimes = new List<DateTimeOffset>();

		var result = sut.GetTimeForPosting(2, scheduleTime, existingTimes);

		result.Count.ShouldBe(2);
		result.Select(x => x.TimeOfDay).ShouldContain(futureTime.ToTimeSpan());
		result.Select(x => x.TimeOfDay).ShouldContain(futureTime2.ToTimeSpan());
		foreach (var dt in result)
		{
			now.Date.ShouldBe(dt.Date);
			dt.TimeOfDay.ShouldBeGreaterThan(now.TimeOfDay);
		}
	}

	[Fact]
	public void ReturnPostingTimes_AcrossMultipleDays_WhenNotEnoughTimesInCurrentDay()
	{
		var now = DateTimeOffset.UtcNow;
		var currentDay = now.DayOfWeek;
		var nextDay = now.AddDays(1).DayOfWeek;

		// Для текущего дня выберем время, которое возможно уже прошло – чтобы гарантированно не попасть в список.
		// Например, выберем время через 1 мин назад (если возможно) или время, которое не сработает,
		// а для следующего дня – допустим любое время.
		var pastTime = TimeOnly.FromDateTime(now.UtcDateTime).Add(-TimeSpan.FromMinutes(1));
		// Если уменьшение даёт отрицательный TimeSpan, используем 00:00.
		if (pastTime.Minute < 0 || pastTime.Hour < 0)
		{
			pastTime = new TimeOnly(0, 0);
		}

		// Для следующего дня выберем два времени.
		var postingTime1 = new TimeOnly(10, 0);
		var postingTime2 = new TimeOnly(15, 0);

		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			// В текущий день время не подходит (до now либо равно)
			{ currentDay, new List<TimeOnly> { pastTime } },
			// Для следующего дня есть корректные времена
			{ nextDay, new List<TimeOnly> { postingTime1, postingTime2 } }
		};

		var existingTimes = new List<DateTimeOffset>();

		// Act
		var result = sut.GetTimeForPosting(2, scheduleTime, existingTimes);

		// Assert
		Assert.Equal(2, result.Count);
		// Оба времени должны быть во вторник (если сегодня не понедельник) или просто следующего дня относительно now.
		var expectedDay = now.AddDays(1).Date;
		foreach (var dt in result)
		{
			Assert.Equal(expectedDay, dt.Date);
		}
	}

	[Fact]
	public void SkipPostingTime_ThatAlreadyExistsInExistingTimes()
	{
		var now = DateTimeOffset.UtcNow;
		var currentDay = now.DayOfWeek;

		var postingTime = TimeOnly.FromDateTime(now.UtcDateTime).Add(TimeSpan.FromMinutes(10));
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			{ currentDay, [postingTime] }
		};

		var expectedPostingDateTime = new DateTimeOffset(now.Date + postingTime.ToTimeSpan(), TimeSpan.Zero);

		var existingTimes = new List<DateTimeOffset> { expectedPostingDateTime };

		var result = sut.GetTimeForPosting(1, scheduleTime, existingTimes);

		result.Count.ShouldBe(1);
		var resultTime = result.First();
		resultTime.Date.ShouldBe(now.AddDays(7).Date);
		resultTime.TimeOfDay.ShouldBe(postingTime.ToTimeSpan());
	}

	[Fact]
	public void ThrowNotFoundTime_WhenFreeSlotsRequestedForEmptySchedule()
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>();

		Should.Throw<NotFoundTimeException>(() => sut.GetFreeSlots(1, scheduleTime, [], From));
	}

	[Fact]
	public void SkipOccupiedSlots_WhenGettingFreeSlots()
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			{ From.DayOfWeek, [new TimeOnly(11, 0), new TimeOnly(12, 0), new TimeOnly(13, 0)] }
		};

		var result = sut.GetFreeSlots(2, scheduleTime, [At(0, 12)], From);

		result.ShouldBe([At(0, 11), At(0, 13)]);
	}

	[Fact]
	public void ReturnFreeSlotsAscendingAndStrictlyAfterFrom_WhenScheduleTimesUnsorted()
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			{ From.DayOfWeek, [new TimeOnly(15, 0), new TimeOnly(10, 0), new TimeOnly(9, 0), new TimeOnly(11, 0)] }
		};

		var result = sut.GetFreeSlots(3, scheduleTime, [], From);

		result.ShouldBe([At(0, 11), At(0, 15), At(7, 9)]);
	}

	[Fact]
	public void ReturnFreeSlotsAcrossDays_WhenCurrentDayHasNotEnoughSlots()
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			{ From.DayOfWeek, [new TimeOnly(11, 0)] },
			{ From.AddDays(1).DayOfWeek, [new TimeOnly(9, 0)] }
		};

		var result = sut.GetFreeSlots(3, scheduleTime, [], From);

		result.ShouldBe([At(0, 11), At(1, 9), At(7, 11)]);
	}

	[Theory]
	[InlineData(0, true)]
	[InlineData(30, true)]
	[InlineData(59, true)]
	[InlineData(60, false)]
	[InlineData(-1, false)]
	public void CompareOccupiedTimeWithMinutePrecision_WhenGettingFreeSlots(int offsetSeconds, bool isOccupied)
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			{ From.DayOfWeek, [new TimeOnly(11, 0)] }
		};

		var result = sut.GetFreeSlots(1, scheduleTime, [At(0, 11).AddSeconds(offsetSeconds)], From);

		result.ShouldBe([isOccupied ? At(7, 11) : At(0, 11)]);
	}

	[Fact]
	public void ReturnFoundFreeSlots_WhenSearchLimitReached()
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			{ From.DayOfWeek, [new TimeOnly(11, 0)] }
		};

		var result = sut.GetFreeSlots(1000, scheduleTime, [], From);

		result.Count.ShouldBe(58);
		result.Last().ShouldBe(At(399, 11));
	}

	[Fact]
	public void ApplyJitterWithinBoundsAndKeepOrder_WhenGettingTimeForPosting()
	{
		var futureBase = new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(7), TimeSpan.Zero);
		var day = futureBase.DayOfWeek;
		var slots = new List<TimeOnly> { new(10, 0), new(14, 0), new(18, 0) };
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>> { [day] = slots };

		var result = sut.GetTimeForPosting(
			3, scheduleTime, futureBase.AddHours(8), jitterMinutes: 15, random: new Random(42));

		result.Count.ShouldBe(3);
		for (var i = 0; i < 3; i++)
		{
			var baseSlot = futureBase.Add(slots[i].ToTimeSpan());
			result[i].ShouldBeInRange(baseSlot.AddMinutes(-15), baseSlot.AddMinutes(15));
		}

		result[0].ShouldBeLessThan(result[1]);
		result[1].ShouldBeLessThan(result[2]);
	}

	[Fact]
	public void ClampJitterBetweenCloseSlots_SoSlotsNeverOverlapOrInvert()
	{
		var futureBase = new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(7), TimeSpan.Zero);
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[futureBase.DayOfWeek] = [new TimeOnly(12, 0), new TimeOnly(12, 15)]
		};

		for (var seed = 0; seed < 50; seed++)
		{
			var result = sut.GetTimeForPosting(
				2, scheduleTime, futureBase.AddHours(10), jitterMinutes: 10, random: new Random(seed));

			result.Count.ShouldBe(2);
			result[0].ShouldBeInRange(futureBase.AddHours(12).AddMinutes(-10), futureBase.AddHours(12).AddMinutes(7));
			result[1].ShouldBeInRange(futureBase.AddHours(12).AddMinutes(15 - 7),
				futureBase.AddHours(12).AddMinutes(15 + 10));
			result[0].ShouldBeLessThan(result[1]);
		}
	}

	[Fact]
	public void SkipCurrentSlot_WhenExistingPostWasShiftedEarlier()
	{
		var futureBase = new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(7), TimeSpan.Zero);
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[futureBase.DayOfWeek] = [new TimeOnly(12, 0), new TimeOnly(14, 0)]
		};
		// Предыдущий пост относился к слоту 12:00 и был сдвинут назад до 11:55
		var existing = futureBase.AddHours(11).AddMinutes(55);

		var result = sut.GetTimeForPosting(1, scheduleTime, existing, jitterMinutes: 10, random: new Random(1));

		var slot14 = futureBase.AddHours(14);
		result.ShouldHaveSingleItem().ShouldBeInRange(slot14.AddMinutes(-10), slot14.AddMinutes(10));
	}

	[Fact]
	public void HandleMidnightCross_WhenApplyingJitter()
	{
		var futureBase = new DateTimeOffset(DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(7), TimeSpan.Zero);
		var nextDay = futureBase.AddDays(1);
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[nextDay.DayOfWeek] = [new TimeOnly(0, 0)]
		};

		var result = sut.GetTimeForPosting(
			1, scheduleTime, futureBase.AddHours(23), jitterMinutes: 10, random: new Random(7));

		var midnight = nextDay;
		result.ShouldHaveSingleItem().ShouldBeInRange(midnight.AddMinutes(-10), midnight.AddMinutes(10));
	}

	[Theory]
	[InlineData(7)]
	[InlineData(-7)]
	public void TreatSlotAsOccupiedRegardlessOfJitterDirection_WithoutBlockingCloseNeighbor(int occupiedShiftMinutes)
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[From.DayOfWeek] = [new TimeOnly(12, 0), new TimeOnly(12, 15)]
		};
		var occupied = At(0, 12).AddMinutes(occupiedShiftMinutes);

		var result = sut.GetFreeSlots(1, scheduleTime, [occupied], From, jitterMinutes: 10, random: new Random(5));

		var slot1215 = At(0, 12).AddMinutes(15);
		result.ShouldHaveSingleItem().ShouldBeInRange(slot1215.AddMinutes(-7), slot1215.AddMinutes(10));
	}

	[Fact]
	public void EnsureFreeSlotsStrictlyAfterFrom_WhenJitterAppliedNearBoundary()
	{
		var scheduleTime = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[From.DayOfWeek] = [new TimeOnly(10, 5)]
		};

		for (var seed = 0; seed < 30; seed++)
		{
			var result = sut.GetFreeSlots(1, scheduleTime, [], From, jitterMinutes: 10, random: new Random(seed));

			result.ShouldHaveSingleItem().ShouldBeGreaterThan(From);
		}
	}

	private static DateTimeOffset At(int dayOffset, int hour) =>
		new DateTimeOffset(From.Date, TimeSpan.Zero).AddDays(dayOffset).AddHours(hour);
}