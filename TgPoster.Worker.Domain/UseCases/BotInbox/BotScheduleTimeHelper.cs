using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Shared.Services;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal static partial class BotScheduleTimeHelper
{
	private const int MaxSlotsPerDay = 48;
	private const int MinIntervalMinutes = 5;
	private const int MinOffsetMinutes = -12 * 60;
	private const int MaxOffsetMinutes = 14 * 60;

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

	[GeneratedRegex(@"^(?:UTC)?\s*([+-])?\s*(\d{1,2})(?::(\d{2}))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex TimeZoneRegex();

	[GeneratedRegex(@"^(\d{1,4})\s*(ч|h|час|часа|часов|м|m|мин|min)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex StepUnitRegex();

	[GeneratedRegex(@"^(?:±|\+-|\+)?\s*(\d{1,3})\s*(?:м|мин|m|min)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex JitterRegex();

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
	public static string FormatOffset(int offsetMinutes)
	{
		if (offsetMinutes == 0)
		{
			return "UTC";
		}

		var sign = offsetMinutes > 0 ? "+" : "-";
		var abs = Math.Abs(offsetMinutes);
		var hours = abs / 60;
		var minutes = abs % 60;
		return minutes == 0
			? $"UTC{sign}{hours}"
			: $"UTC{sign}{hours}:{minutes:D2}";
	}

	/// <summary>
	///     Форматирует UTC-дату и время в локальный часовой пояс бота
	/// </summary>
	/// <param name="utcTime"></param>
	/// <param name="offsetMinutes"></param>
	/// <returns></returns>
	public static string FormatLocalDateTime(DateTimeOffset utcTime, int offsetMinutes)
	{
		var local = utcTime.ToOffset(TimeSpan.FromMinutes(offsetMinutes));
		return $"{local.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)} ({FormatOffset(offsetMinutes)})";
	}

	/// <summary>
	///     Разбирает строку часового пояса в смещение в минутах относительно UTC
	/// </summary>
	/// <param name="input"></param>
	/// <param name="offsetMinutes"></param>
	/// <returns></returns>
	public static bool TryParseTimeZoneOffset(string? input, out int offsetMinutes)
	{
		offsetMinutes = 0;
		if (string.IsNullOrWhiteSpace(input))
		{
			return false;
		}

		var trimmed = input.Trim();
		if (string.Equals(trimmed, "UTC", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		var match = TimeZoneRegex().Match(trimmed);
		if (!match.Success)
		{
			return false;
		}

		var sign = match.Groups[1].Value == "-" ? -1 : 1;
		if (!int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var hours))
		{
			return false;
		}

		var minutes = 0;
		if (match.Groups[3].Success
		    && !int.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out minutes))
		{
			return false;
		}

		if (minutes is < 0 or >= 60 || minutes % 15 != 0)
		{
			return false;
		}

		var total = sign * (hours * 60 + minutes);
		if (total is < MinOffsetMinutes or > MaxOffsetMinutes)
		{
			return false;
		}

		offsetMinutes = total;
		return true;
	}

	/// <summary>
	///     Конвертирует недельную сетку расписания из UTC в локальный часовой пояс бота
	/// </summary>
	/// <param name="utcSchedule"></param>
	/// <param name="offsetMinutes"></param>
	/// <returns></returns>
	public static Dictionary<DayOfWeek, List<TimeOnly>> ToLocalSchedule(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> utcSchedule,
		int offsetMinutes
	) => ShiftSchedule(utcSchedule, offsetMinutes);

	/// <summary>
	///     Конвертирует недельную сетку расписания из локального часового пояса бота в UTC
	/// </summary>
	/// <param name="localSchedule"></param>
	/// <param name="offsetMinutes"></param>
	/// <returns></returns>
	public static Dictionary<DayOfWeek, List<TimeOnly>> ToUtcSchedule(
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> localSchedule,
		int offsetMinutes
	) => ShiftSchedule(localSchedule, -offsetMinutes);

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
