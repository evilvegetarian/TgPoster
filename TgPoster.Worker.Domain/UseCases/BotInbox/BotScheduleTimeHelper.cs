using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Shared.Services;
using Shared.Utilities;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal static partial class BotScheduleTimeHelper
{
	private const int MaxSlotsPerDay = 48;
	private const int MinIntervalMinutes = 5;

	public static readonly DayOfWeek[] OrderedDaysOfWeek =
	[
		DayOfWeek.Monday,
		DayOfWeek.Tuesday,
		DayOfWeek.Wednesday,
		DayOfWeek.Thursday,
		DayOfWeek.Friday,
		DayOfWeek.Saturday,
		DayOfWeek.Sunday
	];

	[GeneratedRegex(@"^\s*(\d{1,2}:\d{2})\s*[-–—]\s*(\d{1,2}:\d{2})\s+(.+?)\s*$", RegexOptions.CultureInvariant)]
	private static partial Regex IntervalRegex();

	[GeneratedRegex(@"^(\d{1,4})\s*(ч|h|час|часа|часов|м|m|мин|min)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex StepUnitRegex();

	[GeneratedRegex(@"^(?:±|\+-|\+)?\s*(\d{1,3})\s*(?:м|мин|m|min)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex JitterRegex();

	[GeneratedRegex(@"^\+\s*(?:(\d{1,5})\s*(?:ч|час|часа|часов|h))?\s*(?:(\d{1,6})\s*(?:м|мин|минута|минуты|минут|m|min))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex RelativeOffsetRegex();

	[GeneratedRegex(@"^(сегодня|today|завтра|tomorrow|послезавтра)\s+(\d{1,2}:\d{2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex RelativeDayTimeRegex();

	[GeneratedRegex(@"^(\d{1,2})\.(\d{1,2})\s+(\d{1,2}:\d{2})$", RegexOptions.CultureInvariant)]
	private static partial Regex ShortDateTimeRegex();

	/// <summary>
	///     Форматирует случайный разброс времени публикации в человекочитаемую строку
	/// </summary>
	/// <param name="minutes"></param>
	/// <returns></returns>
	public static string FormatTimeJitter(int minutes) =>
		minutes <= 0 ? "выкл" : $"±{minutes} мин";

	/// <summary>
	///     Разбирает пользовательский ввод разброса времени публикации (от 0 до 60 минут)
	/// </summary>
	/// <param name="input"></param>
	/// <param name="minutes"></param>
	/// <param name="error"></param>
	/// <returns></returns>
	public static bool TryParseTimeJitter(string? input, out int minutes, out string? error)
	{
		minutes = 0;
		error = null;

		if (string.IsNullOrWhiteSpace(input))
		{
			error = $"Укажите целое число от 0 до {TimePostingService.MaxTimeJitterMinutes} (например: 15 или 0 для отключения)";
			return false;
		}

		var trimmed = input.Trim();
		if (string.Equals(trimmed, "выкл", StringComparison.OrdinalIgnoreCase)
		    || string.Equals(trimmed, "off", StringComparison.OrdinalIgnoreCase))
		{
			minutes = 0;
			return true;
		}

		var match = JitterRegex().Match(trimmed);
		if (!match.Success
		    || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
		{
			error = $"Некорректное значение. Укажите число от 0 до {TimePostingService.MaxTimeJitterMinutes} (например: 15 или ±10 мин)";
			return false;
		}

		if (parsed < 0 || parsed > TimePostingService.MaxTimeJitterMinutes)
		{
			error = $"Разброс должен быть от 0 до {TimePostingService.MaxTimeJitterMinutes} минут";
			return false;
		}

		minutes = parsed;
		return true;
	}

	/// <summary>
	///     Форматирует смещение часового пояса в человекочитаемую строку (например, UTC+3)
	/// </summary>
	/// <param name="offsetMinutes"></param>
	/// <returns></returns>
	public static string FormatOffset(int offsetMinutes) => TimeZoneCatalog.FormatOffset(offsetMinutes);

	/// <summary>
	///     Форматирует часовой пояс с городом и смещением на указанный момент времени
	/// </summary>
	/// <param name="timeZoneId"></param>
	/// <param name="utcInstant"></param>
	/// <returns></returns>
	public static string FormatTimeZoneLabel(string? timeZoneId, DateTimeOffset utcInstant) =>
		TimeZoneCatalog.FormatLabel(timeZoneId, utcInstant);

	/// <summary>
	///     Форматирует UTC-дату и время в локальном часовом поясе расписания
	/// </summary>
	/// <param name="utcTime"></param>
	/// <param name="timeZoneId"></param>
	/// <returns></returns>
	public static string FormatLocalDateTime(DateTimeOffset utcTime, string? timeZoneId) =>
		TimeZoneCatalog.FormatDateTime(utcTime, timeZoneId);

	/// <summary>
	///     Разбирает пользовательский ввод часового пояса в канонический IANA ID
	/// </summary>
	/// <param name="input"></param>
	/// <param name="ianaId"></param>
	/// <returns></returns>
	public static bool TryParseTimeZone(string? input, out string ianaId) =>
		TimeZoneCatalog.TryParseInput(input, out ianaId);

	/// <summary>
	///     Конвертирует недельную сетку расписания из UTC в локальный часовой пояс на указанный момент
	/// </summary>
	/// <param name="utcSchedule"></param>
	/// <param name="timeZoneId"></param>
	/// <param name="utcInstant"></param>
	/// <returns></returns>
	public static Dictionary<DayOfWeek, List<TimeOnly>> ToLocalSchedule(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> utcSchedule,
		string? timeZoneId,
		DateTimeOffset utcInstant
	) => ShiftSchedule(utcSchedule, TimeZoneCatalog.GetUtcOffsetMinutes(timeZoneId, utcInstant));

	/// <summary>
	///     Конвертирует недельную сетку расписания из локального часового пояса в UTC на указанный момент
	/// </summary>
	/// <param name="localSchedule"></param>
	/// <param name="timeZoneId"></param>
	/// <param name="utcInstant"></param>
	/// <returns></returns>
	public static Dictionary<DayOfWeek, List<TimeOnly>> ToUtcSchedule(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> localSchedule,
		string? timeZoneId,
		DateTimeOffset utcInstant
	) => ShiftSchedule(localSchedule, -TimeZoneCatalog.GetUtcOffsetMinutes(timeZoneId, utcInstant));

	/// <summary>
	///     Конвертирует недельную сетку расписания из UTC в локальный часовой пояс по заданному смещению
	/// </summary>
	/// <param name="utcSchedule"></param>
	/// <param name="offsetMinutes"></param>
	/// <returns></returns>
	public static Dictionary<DayOfWeek, List<TimeOnly>> ToLocalSchedule(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> utcSchedule,
		int offsetMinutes
	) => ShiftSchedule(utcSchedule, offsetMinutes);

	/// <summary>
	///     Конвертирует недельную сетку расписания из локального часового пояса в UTC по заданному смещению
	/// </summary>
	/// <param name="localSchedule"></param>
	/// <param name="offsetMinutes"></param>
	/// <returns></returns>
	public static Dictionary<DayOfWeek, List<TimeOnly>> ToUtcSchedule(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> localSchedule,
		int offsetMinutes
	) => ShiftSchedule(localSchedule, -offsetMinutes);

	/// <summary>
	///     Разбирает пользовательский ввод даты и времени публикации с учётом часового пояса расписания
	/// </summary>
	/// <param name="input"></param>
	/// <param name="timeZoneId"></param>
	/// <param name="utcNow"></param>
	/// <param name="utcTime"></param>
	/// <param name="error"></param>
	/// <returns></returns>
	public static bool TryParsePostDateTime(
		string? input,
		string? timeZoneId,
		DateTimeOffset utcNow,
		out DateTimeOffset utcTime,
		out string? error
	)
	{
		utcTime = default;
		error = null;

		if (string.IsNullOrWhiteSpace(input))
		{
			error = "Введите дату и время публикации, например: 25.12 18:30, завтра 14:00, 18:30 или +2ч";
			return false;
		}

		var trimmed = input.Trim();
		var offsetMatch = RelativeOffsetRegex().Match(trimmed);
		if (offsetMatch.Success)
		{
			var hasHours = offsetMatch.Groups[1].Success;
			var hasMinutes = offsetMatch.Groups[2].Success;
			if (!hasHours && !hasMinutes)
			{
				error = "Укажите сдвиг времени, например: +30м, +2ч или +1ч 30м";
				return false;
			}

			var hours = hasHours && int.TryParse(offsetMatch.Groups[1].Value, NumberStyles.None,
				CultureInfo.InvariantCulture, out var parsedHours)
				? parsedHours
				: 0;
			var minutes = hasMinutes && int.TryParse(offsetMatch.Groups[2].Value, NumberStyles.None,
				CultureInfo.InvariantCulture, out var parsedMinutes)
				? parsedMinutes
				: 0;

			var totalMinutes = (long)hours * 60 + minutes;
			if (totalMinutes <= 0)
			{
				error = "Время публикации должно быть в будущем";
				return false;
			}

			if (totalMinutes > 365L * 24 * 60)
			{
				error = "Сдвиг времени не может превышать 365 дней";
				return false;
			}

			utcTime = utcNow.ToUniversalTime().AddMinutes(totalMinutes);
			return true;
		}

		var tz = TimeZoneCatalog.ResolveOrUtc(timeZoneId);
		var localNow = TimeZoneInfo.ConvertTime(utcNow, tz);

		DateTime localDateTime;

		var relativeDayMatch = RelativeDayTimeRegex().Match(trimmed);
		if (relativeDayMatch.Success)
		{
			if (!TryParseTime(relativeDayMatch.Groups[2].Value, out var dayTime))
			{
				error = "Некорректное время. Используйте формат ЧЧ:ММ, например 14:30";
				return false;
			}

			var dayOffset = relativeDayMatch.Groups[1].Value.ToLowerInvariant() switch
			{
				"сегодня" or "today" => 0,
				"завтра" or "tomorrow" => 1,
				"послезавтра" => 2,
				_ => -1
			};

			localDateTime = localNow.Date.AddDays(dayOffset).Add(dayTime.ToTimeSpan());
		}
		else if (DateTime.TryParseExact(
			trimmed,
			[
				"dd.MM.yyyy HH:mm",
				"d.M.yyyy H:mm",
				"d.M.yyyy HH:mm",
				"dd.MM.yyyy H:mm",
				"dd.MM.yy HH:mm",
				"d.M.yy H:mm",
				"d.M.yy HH:mm",
				"dd.MM.yy H:mm",
				"yyyy-MM-dd HH:mm",
				"yyyy-MM-dd H:mm"
			],
			CultureInfo.InvariantCulture,
			DateTimeStyles.None,
			out var fullLocal))
		{
			localDateTime = fullLocal;
		}
		else if (ShortDateTimeRegex().Match(trimmed) is { Success: true } shortMatch)
		{
			if (!int.TryParse(shortMatch.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var day)
			    || !int.TryParse(shortMatch.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var month)
			    || !TryParseTime(shortMatch.Groups[3].Value, out var shortTime))
			{
				error = "Некорректная дата или время. Пример: 25.12 18:30";
				return false;
			}

			var year = localNow.Year;
			DateOnly parsedDate;
			try
			{
				parsedDate = new DateOnly(year, month, day);
			}
			catch (ArgumentOutOfRangeException)
			{
				error = $"Некорректная дата «{day:D2}.{month:D2}»";
				return false;
			}

			if (parsedDate < DateOnly.FromDateTime(localNow.Date))
			{
				year++;
				try
				{
					parsedDate = new DateOnly(year, month, day);
				}
				catch (ArgumentOutOfRangeException)
				{
					error = $"Некорректная дата «{day:D2}.{month:D2}»";
					return false;
				}
			}

			localDateTime = parsedDate.ToDateTime(shortTime);
		}
		else if (TryParseTime(trimmed, out var onlyTime))
		{
			localDateTime = localNow.Date.Add(onlyTime.ToTimeSpan());
			if (localDateTime <= localNow.DateTime)
			{
				localDateTime = localNow.Date.AddDays(1).Add(onlyTime.ToTimeSpan());
			}
		}
		else
		{
			error = "Не удалось распознать дату и время. Примеры: 25.12 18:30, 25.12.2026 18:30, завтра 14:00, 18:30, +2ч";
			return false;
		}

		if (tz.IsInvalidTime(localDateTime))
		{
			error = "Указанное время не существует из-за перевода часов";
			return false;
		}

		utcTime = new DateTimeOffset(localDateTime, tz.GetUtcOffset(localDateTime)).ToUniversalTime();
		if (utcTime <= utcNow)
		{
			error = "Время публикации должно быть в будущем";
			return false;
		}

		return true;
	}

	/// <summary>
	///     Разбирает пользовательский ввод времени для дня: список времён или интервал с шагом
	/// </summary>
	/// <param name="input"></param>
	/// <param name="times"></param>
	/// <param name="error"></param>
	/// <returns></returns>
	public static bool TryParseDayTimes(string? input, out List<TimeOnly> times, out string? error)
	{
		times = [];
		error = null;

		if (string.IsNullOrWhiteSpace(input))
		{
			error = "Введите время публикаций, например: 10:00 14:00 18:00 или 09:00-21:00 2ч";
			return false;
		}

		var intervalMatch = IntervalRegex().Match(input);
		if (intervalMatch.Success)
		{
			return TryParseInterval(intervalMatch, out times, out error);
		}

		var tokens = input.Split([' ', ',', ';', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries);
		if (tokens.Length == 0)
		{
			error = "Не найдено ни одного времени";
			return false;
		}

		var parsed = new SortedSet<TimeOnly>();
		foreach (var token in tokens)
		{
			if (!TryParseTime(token, out var time))
			{
				error = $"Некорректное время «{token}». Используйте формат ЧЧ:ММ, например 09:30 или 18:00";
				return false;
			}

			parsed.Add(time);
		}

		if (parsed.Count > MaxSlotsPerDay)
		{
			error = $"Слишком много слотов в одном дне (максимум {MaxSlotsPerDay})";
			return false;
		}

		times = [.. parsed];
		return true;
	}

	/// <summary>
	///     Форматирует недельную сетку в компактный текстовый вид (Пн–Вс)
	/// </summary>
	/// <param name="localSchedule"></param>
	/// <returns></returns>
	public static string FormatScheduleGrid(IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> localSchedule)
	{
		var sb = new StringBuilder();
		foreach (var day in OrderedDaysOfWeek)
		{
			var name = GetDayShortName(day);
			if (localSchedule.TryGetValue(day, out var dayTimes) && dayTimes.Count > 0)
			{
				var formatted = string.Join(", ",
					dayTimes.OrderBy(t => t).Select(t => t.ToString("HH:mm", CultureInfo.InvariantCulture)));
				sb.Append(name).Append(": ").AppendLine(formatted);
			}
			else
			{
				sb.Append(name).AppendLine(": —");
			}
		}

		return sb.ToString().TrimEnd();
	}

	/// <summary>
	///     Возвращает короткое русское обозначение дня недели
	/// </summary>
	/// <param name="day"></param>
	/// <returns></returns>
	public static string GetDayShortName(DayOfWeek day) => day switch
	{
		DayOfWeek.Monday => "Пн",
		DayOfWeek.Tuesday => "Вт",
		DayOfWeek.Wednesday => "Ср",
		DayOfWeek.Thursday => "Чт",
		DayOfWeek.Friday => "Пт",
		DayOfWeek.Saturday => "Сб",
		DayOfWeek.Sunday => "Вс",
		_ => day.ToString()
	};

	private static Dictionary<DayOfWeek, List<TimeOnly>> ShiftSchedule(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> source,
		int deltaMinutes
	)
	{
		var sets = new Dictionary<DayOfWeek, SortedSet<TimeOnly>>();

		foreach (var (day, dayTimes) in source)
		{
			foreach (var time in dayTimes)
			{
				var shiftedMinutes = time.Hour * 60 + time.Minute + deltaMinutes;
				var dayShift = shiftedMinutes >= 0
					? shiftedMinutes / 1440
					: (shiftedMinutes - 1439) / 1440;
				var minuteOfDay = ((shiftedMinutes % 1440) + 1440) % 1440;
				var targetDay = (DayOfWeek)(((int)day + dayShift % 7 + 7) % 7);
				var targetTime = new TimeOnly(minuteOfDay / 60, minuteOfDay % 60);

				if (!sets.TryGetValue(targetDay, out var set))
				{
					set = [];
					sets[targetDay] = set;
				}

				set.Add(targetTime);
			}
		}

		return sets.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
	}

	private static bool TryParseInterval(Match match, out List<TimeOnly> times, out string? error)
	{
		times = [];
		error = null;

		if (!TryParseTime(match.Groups[1].Value, out var start)
		    || !TryParseTime(match.Groups[2].Value, out var end))
		{
			error = "Некорректные границы интервала. Пример: 09:00-21:00 2ч";
			return false;
		}

		if (start > end)
		{
			error = "Время начала не может быть позже времени окончания";
			return false;
		}

		if (!TryParseStepMinutes(match.Groups[3].Value, out var stepMinutes))
		{
			error = "Некорректный шаг интервала. Примеры: 2ч, 90м, 1:30";
			return false;
		}

		if (stepMinutes < MinIntervalMinutes)
		{
			error = $"Минимальный шаг интервала — {MinIntervalMinutes} минут";
			return false;
		}

		var startMinutes = start.Hour * 60 + start.Minute;
		var endMinutes = end.Hour * 60 + end.Minute;

		List<TimeOnly> generated = [];
		for (var m = startMinutes; m <= endMinutes; m += stepMinutes)
		{
			generated.Add(new TimeOnly(m / 60, m % 60));
			if (generated.Count > MaxSlotsPerDay)
			{
				error = $"Слишком много слотов в одном дне (максимум {MaxSlotsPerDay})";
				return false;
			}
		}

		times = generated;
		return true;
	}

	private static bool TryParseStepMinutes(string rawStep, out int stepMinutes)
	{
		stepMinutes = 0;
		var trimmed = rawStep.Trim();

		if (TimeOnly.TryParseExact(trimmed, ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None,
			    out var stepTime))
		{
			stepMinutes = stepTime.Hour * 60 + stepTime.Minute;
			return stepMinutes > 0;
		}

		var match = StepUnitRegex().Match(trimmed);
		if (!match.Success
		    || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
		    || value <= 0)
		{
			return false;
		}

		var unit = match.Groups[2].Value.ToLowerInvariant();
		stepMinutes = unit is "ч" or "h" or "час" or "часа" or "часов"
			? value * 60
			: value;
		return stepMinutes > 0 && stepMinutes <= 1440;
	}

	private static bool TryParseTime(string token, out TimeOnly time) =>
		TimeOnly.TryParseExact(token.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None,
			out time);
}
