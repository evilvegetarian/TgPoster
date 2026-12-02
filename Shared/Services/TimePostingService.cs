using TgPoster.Exceptions.BadRequest;

namespace Shared.Services;

public sealed class TimePostingService
{
	public const int MaxTimeJitterMinutes = 60;
	private const int FreeSlotsMaxDaysAhead = 400;

	public List<DateTimeOffset> GetTimeForPosting(
		int messageCount,
		Dictionary<DayOfWeek, List<TimeOnly>> scheduleTime,
		DateTimeOffset existMessageTimePosting,
		int jitterMinutes = 0,
		Random? random = null
	)
	{
		var normalized = BuildNormalizedSchedule(scheduleTime);
		if (messageCount <= 0)
		{
			return [];
		}

		var threshold = existMessageTimePosting > DateTimeOffset.UtcNow
			? existMessageTimePosting
			: DateTimeOffset.UtcNow;
		var thresholdMinute = ToMinute(threshold);
		var startDate = threshold.UtcDateTime.Date;
		var rng = random ?? Random.Shared;

		List<DateTimeOffset> dateTimes = [];
		for (var day = 0; dateTimes.Count < messageCount; day++)
		{
			var date = startDate.AddDays(day);
			if (!normalized.TryGetValue(date.DayOfWeek, out var times))
			{
				continue;
			}

			for (var i = 0; i < times.Count; i++)
			{
				if (jitterMinutes <= 0)
				{
					var slot = new DateTimeOffset(date + times[i].ToTimeSpan(), TimeSpan.Zero);
					if (slot <= threshold)
					{
						continue;
					}

					dateTimes.Add(slot);
				}
				else
				{
					var slotMinute = ToSlotMinute(date, times[i]);
					var (jLeft, jRight) = GetJitterBounds(normalized, date, times, i, jitterMinutes);
					if (slotMinute - jLeft <= thresholdMinute)
					{
						continue;
					}

					var offset = rng.Next(-jLeft, jRight + 1);
					dateTimes.Add(FromMinute(slotMinute + offset));
				}

				if (dateTimes.Count >= messageCount)
				{
					break;
				}
			}
		}

		return dateTimes;
	}

	public List<DateTimeOffset> GetTimeForPosting(
		int messageCount,
		Dictionary<DayOfWeek, List<TimeOnly>> scheduleTime,
		List<DateTimeOffset> existMessageTimePosting,
		int jitterMinutes = 0,
		Random? random = null
	)
	{
		var lastTime = existMessageTimePosting.OrderByDescending(x => x).FirstOrDefault();
		return GetTimeForPosting(messageCount, scheduleTime, lastTime, jitterMinutes, random);
	}

	public List<DateTimeOffset> GetFreeSlots(
		int count,
		Dictionary<DayOfWeek, List<TimeOnly>> scheduleTime,
		IReadOnlyCollection<DateTimeOffset> occupied,
		DateTimeOffset from,
		int jitterMinutes = 0,
		Random? random = null
	)
	{
		var normalized = BuildNormalizedSchedule(scheduleTime);
		if (count <= 0)
		{
			return [];
		}

		var fromMinute = ToMinute(from);
		var rng = random ?? Random.Shared;
		var taken = new SortedSet<long>(occupied.Select(ToMinute));
		List<DateTimeOffset> slots = [];
		var startDate = from.UtcDateTime.Date;

		for (var day = 0; day <= FreeSlotsMaxDaysAhead && slots.Count < count; day++)
		{
			var date = startDate.AddDays(day);
			if (!normalized.TryGetValue(date.DayOfWeek, out var times))
			{
				continue;
			}

			for (var i = 0; i < times.Count; i++)
			{
				if (jitterMinutes <= 0)
				{
					var slot = new DateTimeOffset(date + times[i].ToTimeSpan(), TimeSpan.Zero);
					if (slot <= from || !taken.Add(ToMinute(slot)))
					{
						continue;
					}

					slots.Add(slot);
				}
				else
				{
					var slotMinute = ToSlotMinute(date, times[i]);
					if (slotMinute <= fromMinute)
					{
						continue;
					}

					var (jLeft, jRight) = GetJitterBounds(normalized, date, times, i, jitterMinutes);
					if (taken.GetViewBetween(slotMinute - jLeft, slotMinute + jRight).Count > 0)
					{
						continue;
					}

					var minMinute = Math.Max(slotMinute - jLeft, fromMinute + 1);
					var maxMinute = slotMinute + jRight;
					var chosenMinute = minMinute + rng.Next((int)(maxMinute - minMinute + 1));

					taken.Add(chosenMinute);
					slots.Add(FromMinute(chosenMinute));
				}

				if (slots.Count == count)
				{
					break;
				}
			}
		}

		return slots;
	}

	private static Dictionary<DayOfWeek, List<TimeOnly>> BuildNormalizedSchedule(
		Dictionary<DayOfWeek, List<TimeOnly>> scheduleTime
	)
	{
		var normalized = new Dictionary<DayOfWeek, List<TimeOnly>>();
		foreach (var (day, times) in scheduleTime)
		{
			if (times is not { Count: > 0 })
			{
				continue;
			}

			normalized[day] = times.Distinct().Order().ToList();
		}

		if (normalized.Count == 0)
		{
			throw new NotFoundTimeException();
		}

		return normalized;
	}

	private static (int Left, int Right) GetJitterBounds(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> normalized,
		DateTime date,
		List<TimeOnly> dayTimes,
		int slotIndex,
		int jitterMinutes
	)
	{
		if (jitterMinutes <= 0)
		{
			return (0, 0);
		}

		var slotMinute = ToSlotMinute(date, dayTimes[slotIndex]);
		var prevSlotMinute = FindPreviousSlotMinute(normalized, date, dayTimes, slotIndex);
		var nextSlotMinute = FindNextSlotMinute(normalized, date, dayTimes, slotIndex);

		var gapPrev = slotMinute - prevSlotMinute;
		var gapNext = nextSlotMinute - slotMinute;

		var jLeft = (int)Math.Min(jitterMinutes, (gapPrev - 1) / 2);
		var jRight = (int)Math.Min(jitterMinutes, (gapNext - 1) / 2);
		return (jLeft, jRight);
	}

	private static long FindPreviousSlotMinute(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> normalized,
		DateTime date,
		List<TimeOnly> dayTimes,
		int slotIndex
	)
	{
		if (slotIndex > 0)
		{
			return ToSlotMinute(date, dayTimes[slotIndex - 1]);
		}

		for (var offset = 1; offset <= 7; offset++)
		{
			var prevDate = date.AddDays(-offset);
			if (normalized.TryGetValue(prevDate.DayOfWeek, out var prevTimes))
			{
				return ToSlotMinute(prevDate, prevTimes[^1]);
			}
		}

		return ToSlotMinute(date, dayTimes[slotIndex]);
	}

	private static long FindNextSlotMinute(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> normalized,
		DateTime date,
		List<TimeOnly> dayTimes,
		int slotIndex
	)
	{
		if (slotIndex < dayTimes.Count - 1)
		{
			return ToSlotMinute(date, dayTimes[slotIndex + 1]);
		}

		for (var offset = 1; offset <= 7; offset++)
		{
			var nextDate = date.AddDays(offset);
			if (normalized.TryGetValue(nextDate.DayOfWeek, out var nextTimes))
			{
				return ToSlotMinute(nextDate, nextTimes[0]);
			}
		}

		return ToSlotMinute(date, dayTimes[slotIndex]);
	}

	private static long ToSlotMinute(DateTime utcDate, TimeOnly time) =>
		ToMinute(new DateTimeOffset(utcDate + time.ToTimeSpan(), TimeSpan.Zero));

	private static long ToMinute(DateTimeOffset value) => value.UtcTicks / TimeSpan.TicksPerMinute;

	private static DateTimeOffset FromMinute(long minute) =>
		new(minute * TimeSpan.TicksPerMinute, TimeSpan.Zero);
}