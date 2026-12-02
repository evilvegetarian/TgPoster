using System.Globalization;
using System.Text.RegularExpressions;

namespace Shared.Utilities;

public sealed record TimeZoneRegion(string Code, string Title);

public sealed record TimeZonePreset(string IanaId, string City, string RegionCode);

public static partial class TimeZoneCatalog
{
	public const string DefaultTimeZoneId = "UTC";
	public const int MaxTimeZoneIdLength = 100;

	private const int MinOffsetMinutes = -12 * 60;
	private const int MaxOffsetMinutes = 14 * 60;
	private const int MoscowOffsetMinutes = 180;

	public static readonly IReadOnlyList<TimeZoneRegion> Regions =
	[
		new("ru", "🇷🇺 Россия"),
		new("eu", "🇪🇺 Европа"),
		new("am", "🌎 Америка"),
		new("as", "🌏 Азия / СНГ")
	];

	public static readonly IReadOnlyList<TimeZonePreset> Presets =
	[
		new("Europe/Kaliningrad", "Калининград", "ru"),
		new("Europe/Moscow", "Москва", "ru"),
		new("Europe/Samara", "Самара", "ru"),
		new("Asia/Yekaterinburg", "Екатеринбург", "ru"),
		new("Asia/Omsk", "Омск", "ru"),
		new("Asia/Krasnoyarsk", "Красноярск", "ru"),
		new("Asia/Novosibirsk", "Новосибирск", "ru"),
		new("Asia/Irkutsk", "Иркутск", "ru"),
		new("Asia/Yakutsk", "Якутск", "ru"),
		new("Asia/Vladivostok", "Владивосток", "ru"),
		new("Asia/Magadan", "Магадан", "ru"),
		new("Asia/Kamchatka", "Камчатка", "ru"),

		new("Europe/London", "Лондон", "eu"),
		new("Europe/Berlin", "Берлин", "eu"),
		new("Europe/Warsaw", "Варшава", "eu"),
		new("Europe/Paris", "Париж", "eu"),
		new("Europe/Madrid", "Мадрид", "eu"),
		new("Europe/Kyiv", "Киев", "eu"),
		new("Europe/Istanbul", "Стамбул", "eu"),
		new("Europe/Minsk", "Минск", "eu"),

		new("America/New_York", "Нью-Йорк", "am"),
		new("America/Chicago", "Чикаго", "am"),
		new("America/Denver", "Денвер", "am"),
		new("America/Los_Angeles", "Лос-Анджелес", "am"),
		new("America/Toronto", "Торонто", "am"),
		new("America/Mexico_City", "Мехико", "am"),
		new("America/Sao_Paulo", "Сан-Паулу", "am"),
		new("America/Argentina/Buenos_Aires", "Буэнос-Айрес", "am"),

		new("Asia/Almaty", "Алматы", "as"),
		new("Asia/Tashkent", "Ташкент", "as"),
		new("Asia/Tbilisi", "Тбилиси", "as"),
		new("Asia/Yerevan", "Ереван", "as"),
		new("Asia/Baku", "Баку", "as"),
		new("Asia/Dubai", "Дубай", "as"),
		new("Asia/Bangkok", "Бангкок", "as"),
		new("Asia/Singapore", "Сингапур", "as"),
		new("Asia/Tokyo", "Токио", "as"),
		new("Asia/Seoul", "Сеул", "as")
	];

	private static readonly Dictionary<string, TimeZonePreset> PresetsByIana =
		Presets.ToDictionary(x => x.IanaId, StringComparer.OrdinalIgnoreCase);

	private static readonly Dictionary<string, string> CityAliases = new(StringComparer.OrdinalIgnoreCase)
	{
		["калининград"] = "Europe/Kaliningrad",
		["kaliningrad"] = "Europe/Kaliningrad",
		["москва"] = "Europe/Moscow",
		["мск"] = "Europe/Moscow",
		["msk"] = "Europe/Moscow",
		["moscow"] = "Europe/Moscow",
		["спб"] = "Europe/Moscow",
		["питер"] = "Europe/Moscow",
		["санкт-петербург"] = "Europe/Moscow",
		["saint petersburg"] = "Europe/Moscow",
		["казань"] = "Europe/Moscow",
		["kazan"] = "Europe/Moscow",
		["самара"] = "Europe/Samara",
		["samara"] = "Europe/Samara",
		["ижевск"] = "Europe/Samara",
		["саратов"] = "Europe/Samara",
		["екатеринбург"] = "Asia/Yekaterinburg",
		["екб"] = "Asia/Yekaterinburg",
		["yekaterinburg"] = "Asia/Yekaterinburg",
		["ekaterinburg"] = "Asia/Yekaterinburg",
		["пермь"] = "Asia/Yekaterinburg",
		["челябинск"] = "Asia/Yekaterinburg",
		["уфа"] = "Asia/Yekaterinburg",
		["тюмень"] = "Asia/Yekaterinburg",
		["омск"] = "Asia/Omsk",
		["omsk"] = "Asia/Omsk",
		["красноярск"] = "Asia/Krasnoyarsk",
		["krasnoyarsk"] = "Asia/Krasnoyarsk",
		["новосибирск"] = "Asia/Novosibirsk",
		["нск"] = "Asia/Novosibirsk",
		["novosibirsk"] = "Asia/Novosibirsk",
		["томск"] = "Asia/Tomsk",
		["барнаул"] = "Asia/Barnaul",
		["кемерово"] = "Asia/Novokuznetsk",
		["иркутск"] = "Asia/Irkutsk",
		["irkutsk"] = "Asia/Irkutsk",
		["улан-удэ"] = "Asia/Irkutsk",
		["якутск"] = "Asia/Yakutsk",
		["yakutsk"] = "Asia/Yakutsk",
		["чита"] = "Asia/Chita",
		["благовещенск"] = "Asia/Yakutsk",
		["владивосток"] = "Asia/Vladivostok",
		["vladivostok"] = "Asia/Vladivostok",
		["хабаровск"] = "Asia/Vladivostok",
		["магадан"] = "Asia/Magadan",
		["magadan"] = "Asia/Magadan",
		["сахалин"] = "Asia/Sakhalin",
		["южно-сахалинск"] = "Asia/Sakhalin",
		["камчатка"] = "Asia/Kamchatka",
		["петропавловск-камчатский"] = "Asia/Kamchatka",
		["kamchatka"] = "Asia/Kamchatka",

		["лондон"] = "Europe/London",
		["london"] = "Europe/London",
		["берлин"] = "Europe/Berlin",
		["berlin"] = "Europe/Berlin",
		["варшава"] = "Europe/Warsaw",
		["warsaw"] = "Europe/Warsaw",
		["париж"] = "Europe/Paris",
		["paris"] = "Europe/Paris",
		["мадрид"] = "Europe/Madrid",
		["madrid"] = "Europe/Madrid",
		["киев"] = "Europe/Kyiv",
		["kyiv"] = "Europe/Kyiv",
		["kiev"] = "Europe/Kyiv",
		["стамбул"] = "Europe/Istanbul",
		["istanbul"] = "Europe/Istanbul",
		["минск"] = "Europe/Minsk",
		["minsk"] = "Europe/Minsk",

		["нью-йорк"] = "America/New_York",
		["нью йорк"] = "America/New_York",
		["new york"] = "America/New_York",
		["чикаго"] = "America/Chicago",
		["chicago"] = "America/Chicago",
		["денвер"] = "America/Denver",
		["denver"] = "America/Denver",
		["лос-анджелес"] = "America/Los_Angeles",
		["лос анджелес"] = "America/Los_Angeles",
		["los angeles"] = "America/Los_Angeles",
		["торонто"] = "America/Toronto",
		["toronto"] = "America/Toronto",
		["мехико"] = "America/Mexico_City",
		["mexico"] = "America/Mexico_City",
		["сан-паулу"] = "America/Sao_Paulo",
		["sao paulo"] = "America/Sao_Paulo",
		["буэнос-айрес"] = "America/Argentina/Buenos_Aires",
		["buenos aires"] = "America/Argentina/Buenos_Aires",

		["алматы"] = "Asia/Almaty",
		["almaty"] = "Asia/Almaty",
		["астана"] = "Asia/Almaty",
		["astana"] = "Asia/Almaty",
		["ташкент"] = "Asia/Tashkent",
		["tashkent"] = "Asia/Tashkent",
		["тбилиси"] = "Asia/Tbilisi",
		["tbilisi"] = "Asia/Tbilisi",
		["ереван"] = "Asia/Yerevan",
		["yerevan"] = "Asia/Yerevan",
		["баку"] = "Asia/Baku",
		["baku"] = "Asia/Baku",
		["дубай"] = "Asia/Dubai",
		["dubai"] = "Asia/Dubai",
		["бангкок"] = "Asia/Bangkok",
		["bangkok"] = "Asia/Bangkok",
		["сингапур"] = "Asia/Singapore",
		["singapore"] = "Asia/Singapore",
		["токио"] = "Asia/Tokyo",
		["tokyo"] = "Asia/Tokyo",
		["сеул"] = "Asia/Seoul",
		["seoul"] = "Asia/Seoul"
	};

	private static readonly Dictionary<int, string> OffsetDefaultIana = new()
	{
		[-300] = "America/New_York",
		[120] = "Europe/Kaliningrad",
		[180] = "Europe/Moscow",
		[240] = "Europe/Samara",
		[300] = "Asia/Yekaterinburg",
		[330] = "Asia/Kolkata",
		[360] = "Asia/Omsk",
		[420] = "Asia/Krasnoyarsk",
		[480] = "Asia/Irkutsk",
		[540] = "Asia/Yakutsk",
		[600] = "Asia/Vladivostok",
		[660] = "Asia/Magadan",
		[720] = "Asia/Kamchatka"
	};

	[GeneratedRegex(@"^(?:UTC|GMT)?\s*([+-])?\s*(\d{1,2})(?::(\d{2}))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex OffsetRegex();

	[GeneratedRegex(@"^(?:мск|msk|москва)\s*([+-])\s*(\d{1,2})(?::(\d{2}))?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex MoscowRelativeRegex();

	/// <summary>
	///     Возвращает пресеты часовых поясов выбранного региона вместе с их глобальными индексами
	/// </summary>
	/// <param name="regionCode"></param>
	/// <returns></returns>
	public static IReadOnlyList<(int Index, TimeZonePreset Preset)> GetPresetsByRegion(string regionCode)
	{
		List<(int Index, TimeZonePreset Preset)> list = [];
		for (var i = 0; i < Presets.Count; i++)
		{
			if (string.Equals(Presets[i].RegionCode, regionCode, StringComparison.Ordinal))
			{
				list.Add((i, Presets[i]));
			}
		}

		return list;
	}

	/// <summary>
	///     Проверяет и преобразует идентификатор часового пояса IANA в объект <see cref="TimeZoneInfo" />
	/// </summary>
	/// <param name="id"></param>
	/// <param name="timeZone"></param>
	/// <param name="canonicalIanaId"></param>
	/// <returns></returns>
	public static bool TryResolveTimeZone(string? id, out TimeZoneInfo timeZone, out string canonicalIanaId)
	{
		timeZone = TimeZoneInfo.Utc;
		canonicalIanaId = DefaultTimeZoneId;

		if (string.IsNullOrWhiteSpace(id))
		{
			return false;
		}

		var trimmed = id.Trim();
		if (string.Equals(trimmed, "UTC", StringComparison.OrdinalIgnoreCase)
		    || string.Equals(trimmed, "Etc/UTC", StringComparison.OrdinalIgnoreCase)
		    || string.Equals(trimmed, "Etc/GMT", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		if (PresetsByIana.TryGetValue(trimmed, out var preset))
		{
			return TryFindByIana(preset.IanaId, preset.IanaId, out timeZone, out canonicalIanaId);
		}

		if (string.Equals(trimmed, "Europe/Kiev", StringComparison.OrdinalIgnoreCase))
		{
			return TryFindByIana("Europe/Kyiv", "Europe/Kyiv", out timeZone, out canonicalIanaId);
		}

		if (TryFindByIana(trimmed, trimmed, out timeZone, out canonicalIanaId))
		{
			return true;
		}

		// Попытка нормализации регистра сегментов IANA-идентификатора (например, asia/bishkek -> Asia/Bishkek)
		var normalizedCase = NormalizeIanaCasing(trimmed);
		if (!string.Equals(normalizedCase, trimmed, StringComparison.Ordinal)
		    && TryFindByIana(normalizedCase, normalizedCase, out timeZone, out canonicalIanaId))
		{
			return true;
		}

		return false;
	}

	/// <summary>
	///     Возвращает объект <see cref="TimeZoneInfo" /> для указанного IANA ID или UTC, если пояс не найден
	/// </summary>
	/// <param name="timeZoneId"></param>
	/// <returns></returns>
	public static TimeZoneInfo ResolveOrUtc(string? timeZoneId) =>
		TryResolveTimeZone(timeZoneId, out var tz, out _) ? tz : TimeZoneInfo.Utc;

	/// <summary>
	///     Возвращает смещение часового пояса в минутах на указанный момент времени (с учётом летнего/зимнего времени)
	/// </summary>
	/// <param name="timeZoneId"></param>
	/// <param name="utcInstant"></param>
	/// <returns></returns>
	public static int GetUtcOffsetMinutes(string? timeZoneId, DateTimeOffset utcInstant) =>
		(int)ResolveOrUtc(timeZoneId).GetUtcOffset(utcInstant).TotalMinutes;

	/// <summary>
	///     Форматирует смещение часового пояса в строку вида UTC+3 или UTC-5
	/// </summary>
	/// <param name="offsetMinutes"></param>
	/// <returns></returns>
	public static string FormatOffset(int offsetMinutes)
	{
		if (offsetMinutes == 0)
		{
			return DefaultTimeZoneId;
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
	///     Форматирует часовой пояс с городом и текущим смещением (например, Берлин (UTC+1))
	/// </summary>
	/// <param name="timeZoneId"></param>
	/// <param name="utcInstant"></param>
	/// <returns></returns>
	public static string FormatLabel(string? timeZoneId, DateTimeOffset utcInstant)
	{
		if (!TryResolveTimeZone(timeZoneId, out var tz, out var canonical)
		    || string.Equals(canonical, DefaultTimeZoneId, StringComparison.Ordinal))
		{
			return DefaultTimeZoneId;
		}

		var offsetMinutes = (int)tz.GetUtcOffset(utcInstant).TotalMinutes;
		var offsetLabel = FormatOffset(offsetMinutes);
		return PresetsByIana.TryGetValue(canonical, out var preset)
			? $"{preset.City} ({offsetLabel})"
			: $"{canonical} ({offsetLabel})";
	}

	/// <summary>
	///     Форматирует UTC-дату и время в локальном часовом поясе с учётом DST на дату события
	/// </summary>
	/// <param name="utcTime"></param>
	/// <param name="timeZoneId"></param>
	/// <returns></returns>
	public static string FormatDateTime(DateTimeOffset utcTime, string? timeZoneId)
	{
		var tz = ResolveOrUtc(timeZoneId);
		var local = TimeZoneInfo.ConvertTime(utcTime, tz);
		var offsetLabel = FormatOffset((int)local.Offset.TotalMinutes);
		return $"{local.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)} ({offsetLabel})";
	}

	/// <summary>
	///     Разбирает пользовательский ввод (IANA ID, название города, мск+2 или числовое смещение UTC) в канонический IANA ID
	/// </summary>
	/// <param name="input"></param>
	/// <param name="ianaId"></param>
	/// <returns></returns>
	public static bool TryParseInput(string? input, out string ianaId)
	{
		ianaId = DefaultTimeZoneId;
		if (string.IsNullOrWhiteSpace(input))
		{
			return false;
		}

		var normalized = input.Trim().Replace('ё', 'е').Replace('Ё', 'Е');

		if (TryResolveTimeZone(normalized, out _, out ianaId))
		{
			return true;
		}

		if (CityAliases.TryGetValue(normalized, out var cityIana)
		    && TryResolveTimeZone(cityIana, out _, out ianaId))
		{
			return true;
		}

		var mskMatch = MoscowRelativeRegex().Match(normalized);
		if (mskMatch.Success)
		{
			return TryParseSignedMinutes(mskMatch, out var deltaMinutes)
			       && TryMapOffsetMinutesToIana(MoscowOffsetMinutes + deltaMinutes, out ianaId);
		}

		var offsetMatch = OffsetRegex().Match(normalized);
		if (offsetMatch.Success)
		{
			return TryParseSignedMinutes(offsetMatch, out var totalMinutes)
			       && TryMapOffsetMinutesToIana(totalMinutes, out ianaId);
		}

		return false;
	}

	private static bool TryFindByIana(
		string lookupId,
		string preferredCanonical,
		out TimeZoneInfo timeZone,
		out string canonicalIanaId
	)
	{
		timeZone = TimeZoneInfo.Utc;
		canonicalIanaId = DefaultTimeZoneId;

		if (TimeZoneInfo.TryConvertIanaIdToWindowsId(lookupId, out _)
		    && TimeZoneInfo.TryFindSystemTimeZoneById(lookupId, out var found))
		{
			timeZone = found;
			canonicalIanaId = preferredCanonical;
			return true;
		}

		if (string.Equals(lookupId, "Europe/Kyiv", StringComparison.OrdinalIgnoreCase)
		    && TimeZoneInfo.TryConvertIanaIdToWindowsId("Europe/Kiev", out _)
		    && TimeZoneInfo.TryFindSystemTimeZoneById("Europe/Kiev", out var kievTz))
		{
			timeZone = kievTz;
			canonicalIanaId = "Europe/Kyiv";
			return true;
		}

		return false;
	}

	private static string NormalizeIanaCasing(string value)
	{
		var parts = value.Split('/');
		for (var i = 0; i < parts.Length; i++)
		{
			var segment = parts[i];
			if (string.IsNullOrEmpty(segment))
			{
				continue;
			}

			var chars = segment.ToLowerInvariant().ToCharArray();
			chars[0] = char.ToUpperInvariant(chars[0]);
			for (var j = 1; j < chars.Length; j++)
			{
				if (chars[j - 1] is '_' or '-')
				{
					chars[j] = char.ToUpperInvariant(chars[j]);
				}
			}

			parts[i] = new string(chars);
		}

		return string.Join('/', parts);
	}

	private static bool TryParseSignedMinutes(Match match, out int totalMinutes)
	{
		totalMinutes = 0;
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

		totalMinutes = sign * (hours * 60 + minutes);
		return totalMinutes is >= MinOffsetMinutes and <= MaxOffsetMinutes;
	}

	private static bool TryMapOffsetMinutesToIana(int totalMinutes, out string ianaId)
	{
		ianaId = DefaultTimeZoneId;
		if (totalMinutes is < MinOffsetMinutes or > MaxOffsetMinutes)
		{
			return false;
		}

		if (totalMinutes == 0)
		{
			ianaId = DefaultTimeZoneId;
			return true;
		}

		if (OffsetDefaultIana.TryGetValue(totalMinutes, out var mapped)
		    && TryResolveTimeZone(mapped, out _, out ianaId))
		{
			return true;
		}

		if (totalMinutes % 60 == 0)
		{
			var hours = totalMinutes / 60;
			// В POSIX Etc/GMT знак инвертирован: Etc/GMT-3 означает UTC+3
			var posixSign = hours > 0 ? "-" : "+";
			var candidate = $"Etc/GMT{posixSign}{Math.Abs(hours)}";
			if (TryResolveTimeZone(candidate, out _, out ianaId))
			{
				return true;
			}
		}

		return false;
	}
}
