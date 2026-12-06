using Shared.Enums;

namespace Shared.Utilities;

/// <summary>
/// Каталог стандартных эмодзи-реакций Telegram Bot API и утилиты выбора и нормализации
/// </summary>
public static class TelegramReactionCatalog
{
	public static readonly IReadOnlyList<string> Popular =
	[
		"👍", "❤", "🔥", "🥰", "👏", "😁", "🎉", "🤩",
		"😱", "🤯", "💯", "🤣", "⚡", "🏆", "🙏", "👌"
	];

	public static readonly IReadOnlyList<string> Other =
	[
		"👎", "🤔", "🤬", "😢", "🤮", "💩", "🕊", "🤡",
		"🥱", "🥴", "😍", "🐳", "❤‍🔥", "🌚", "🌭", "🍌",
		"💔", "🤨", "😐", "🍓", "🍾", "💋", "🖕", "😈",
		"😴", "😭", "🤓", "👻", "👨‍💻", "👀", "🎃", "🙈",
		"😇", "😨", "🤝", "✍", "🤗", "🫡", "🎅", "🎄",
		"☃", "💅", "🤪", "🗿", "🆒", "💘", "🙉", "🦄",
		"😘", "💊", "🙊", "😎", "👾", "🤷‍♂", "🤷", "🤷‍♀",
		"😡"
	];

	public static readonly IReadOnlyList<string> All = [.. Popular, .. Other];

	private static readonly HashSet<string> AllowedSet = new(All, StringComparer.Ordinal);

	private static readonly Dictionary<string, string> DisplayMap = new(StringComparer.Ordinal)
	{
		["❤"] = "❤️",
		["🕊"] = "🕊️",
		["❤‍🔥"] = "❤️‍🔥",
		["⚡"] = "⚡️",
		["✍"] = "✍️",
		["☃"] = "☃️",
		["🤷‍♂"] = "🤷‍♂️",
		["🤷‍♀"] = "🤷‍♀️"
	};

	/// <summary>
	/// Нормализует эмодзи реакции (удаляет пробелы и U+FE0F) и проверяет наличие в списке Telegram Bot API
	/// </summary>
	/// <param name="raw"></param>
	/// <param name="normalized"></param>
	/// <returns></returns>
	public static bool TryNormalize(string? raw, out string normalized)
	{
		normalized = string.Empty;
		if (string.IsNullOrWhiteSpace(raw))
		{
			return false;
		}

		var candidate = raw.Trim().Replace("\uFE0F", string.Empty, StringComparison.Ordinal);
		if (!AllowedSet.Contains(candidate))
		{
			return false;
		}

		normalized = candidate;
		return true;
	}

	/// <summary>
	/// Нормализует список реакций с дедупликацией и сохранением порядка
	/// </summary>
	/// <param name="emojis"></param>
	/// <param name="normalized"></param>
	/// <param name="invalidEmoji"></param>
	/// <returns></returns>
	public static bool TryNormalizeList(
		IEnumerable<string> emojis,
		out string[] normalized,
		out string? invalidEmoji
	)
	{
		List<string> result = [];
		HashSet<string> seen = new(StringComparer.Ordinal);

		foreach (var item in emojis)
		{
			if (!TryNormalize(item, out var canonical))
			{
				normalized = [];
				invalidEmoji = item;
				return false;
			}

			if (seen.Add(canonical))
			{
				result.Add(canonical);
			}
		}

		normalized = [.. result];
		invalidEmoji = null;
		return true;
	}

	/// <summary>
	/// Выбирает эмодзи для реакции с учётом режима расписания или возвращает null, если ставить не нужно
	/// </summary>
	/// <param name="mode"></param>
	/// <param name="emojis"></param>
	/// <param name="random"></param>
	/// <returns></returns>
	public static string? PickReaction(
		ScheduleReactionMode mode,
		IReadOnlyList<string>? emojis,
		Random? random = null
	) =>
		mode switch
		{
			ScheduleReactionMode.Off => null,
			ScheduleReactionMode.Selected => emojis switch
			{
				null or { Count: 0 } => null,
				{ Count: 1 } => emojis[0],
				_ => emojis[(random ?? Random.Shared).Next(emojis.Count)]
			},
			ScheduleReactionMode.Random => All[(random ?? Random.Shared).Next(All.Count)],
			_ => null
		};

	/// <summary>
	/// Возвращает отображаемый вариант эмодзи с variation selector там, где он нужен для цветного рендера
	/// </summary>
	/// <param name="canonicalEmoji"></param>
	/// <returns></returns>
	public static string FormatForDisplay(string canonicalEmoji) =>
		DisplayMap.TryGetValue(canonicalEmoji, out var display) ? display : canonicalEmoji;
}
