using System.Text;
using System.Text.RegularExpressions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal static partial class TelegramMessageTextFormatter
{
	private const int MaxMessageLength = 4096;

	[GeneratedRegex(@"(https?://[^\s<>()]+|t\.me/[^\s<>()]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex UrlRegex();

	[GeneratedRegex(@"[ \t]+(?=\r?\n)", RegexOptions.CultureInvariant)]
	private static partial Regex TrailingSpacesBeforeNewlineRegex();

	[GeneratedRegex(@"(?<=\n)[ \t]+", RegexOptions.CultureInvariant)]
	private static partial Regex LeadingSpacesAfterNewlineRegex();

	[GeneratedRegex(@" {2,}", RegexOptions.CultureInvariant)]
	private static partial Regex MultipleSpacesRegex();

	[GeneratedRegex(@"\n{3,}", RegexOptions.CultureInvariant)]
	private static partial Regex MultipleNewlinesRegex();

	/// <summary>
	///     Форматирует текст сообщения с учётом настроек фильтрации и сохранением Telegram HTML-разметки
	/// </summary>
	/// <param name="rawText"></param>
	/// <param name="entities"></param>
	/// <param name="settings"></param>
	/// <returns></returns>
	public static string? Format(
		string? rawText,
		IReadOnlyList<MessageEntity>? entities,
		BotInboxSettingsDto settings
	)
	{
		if (settings.RemoveText || string.IsNullOrWhiteSpace(rawText))
		{
			return null;
		}

		var mappedEntities = BuildInitialEntities(rawText.Length, entities);
		var removals = CollectRemovals(rawText, mappedEntities, settings);
		var hadRemovals = removals.Count > 0;

		var currentText = rawText;
		var currentEntities = mappedEntities;

		if (hadRemovals)
		{
			var mergedRemovals = MergeRanges(removals);
			currentEntities = currentEntities
				.Where(e => !ShouldDropEntityOnRemoval(e.Entity.Type, settings))
				.ToList();
			(currentText, currentEntities) = ApplyRemovals(currentText, mergedRemovals, currentEntities);
			(currentText, currentEntities) = CleanupWhitespace(currentText, currentEntities);
		}
		else
		{
			(currentText, currentEntities) = TrimEdges(currentText, currentEntities);
		}

		if (string.IsNullOrWhiteSpace(currentText))
		{
			return null;
		}

		if (settings.StripFormatting || currentEntities.Count == 0)
		{
			var plain = EscapeHtml(currentText);
			return plain.Length <= MaxMessageLength ? plain : TruncatePlainHtml(currentText, MaxMessageLength);
		}

		var html = RenderHtml(currentText, currentEntities);
		if (html.Length <= MaxMessageLength)
		{
			return html;
		}

		var fallbackPlain = EscapeHtml(currentText);
		return fallbackPlain.Length <= MaxMessageLength
			? fallbackPlain
			: TruncatePlainHtml(currentText, MaxMessageLength);
	}

	private static List<MappedEntity> BuildInitialEntities(int textLength, IReadOnlyList<MessageEntity>? entities)
	{
		if (entities is null || entities.Count == 0)
		{
			return [];
		}

		List<MappedEntity> result = [];
		foreach (var entity in entities)
		{
			var start = Math.Clamp(entity.Offset, 0, textLength);
			var end = Math.Clamp(entity.Offset + entity.Length, 0, textLength);
			if (end > start)
			{
				result.Add(new MappedEntity(entity, start, end));
			}
		}

		return result;
	}

	private static List<TextRange> CollectRemovals(
		string text,
		IReadOnlyList<MappedEntity> entities,
		BotInboxSettingsDto settings
	)
	{
		List<TextRange> removals = [];

		if (settings.RemoveLinks)
		{
			foreach (var entity in entities)
			{
				if (entity.Entity.Type is MessageEntityType.Url or MessageEntityType.TextLink)
				{
					removals.Add(new TextRange(entity.Start, entity.End));
				}
			}

			foreach (Match match in UrlRegex().Matches(text))
			{
				if (match.Length > 0)
				{
					removals.Add(new TextRange(match.Index, match.Index + match.Length));
				}
			}
		}

		if (settings.RemoveMentions)
		{
			foreach (var entity in entities)
			{
				if (entity.Entity.Type is MessageEntityType.Mention or MessageEntityType.TextMention)
				{
					removals.Add(new TextRange(entity.Start, entity.End));
				}
			}
		}

		if (settings.RemoveHashtags)
		{
			foreach (var entity in entities)
			{
				if (entity.Entity.Type is MessageEntityType.Hashtag or MessageEntityType.Cashtag)
				{
					removals.Add(new TextRange(entity.Start, entity.End));
				}
			}
		}

		return removals;
	}

	private static bool ShouldDropEntityOnRemoval(MessageEntityType type, BotInboxSettingsDto settings) =>
		(settings.RemoveLinks && type is MessageEntityType.Url or MessageEntityType.TextLink)
		|| (settings.RemoveMentions && type is MessageEntityType.Mention or MessageEntityType.TextMention)
		|| (settings.RemoveHashtags && type is MessageEntityType.Hashtag or MessageEntityType.Cashtag);

	private static List<TextRange> MergeRanges(List<TextRange> ranges)
	{
		if (ranges.Count <= 1)
		{
			return ranges;
		}

		var sorted = ranges.OrderBy(r => r.Start).ThenBy(r => r.End).ToList();
		List<TextRange> merged = [sorted[0]];

		for (var i = 1; i < sorted.Count; i++)
		{
			var current = sorted[i];
			var last = merged[^1];
			if (current.Start <= last.End)
			{
				merged[^1] = new TextRange(last.Start, Math.Max(last.End, current.End));
			}
			else
			{
				merged.Add(current);
			}
		}

		return merged;
	}

	private static (string Text, List<MappedEntity> Entities) ApplyRemovals(
		string text,
		IReadOnlyList<TextRange> mergedRemovals,
		IReadOnlyList<MappedEntity> entities
	)
	{
		if (mergedRemovals.Count == 0)
		{
			return (text, [.. entities]);
		}

		var sb = new StringBuilder(text.Length);
		var cursor = 0;
		foreach (var removal in mergedRemovals)
		{
			if (removal.Start > cursor)
			{
				sb.Append(text, cursor, removal.Start - cursor);
			}

			cursor = removal.End;
		}

		if (cursor < text.Length)
		{
			sb.Append(text, cursor, text.Length - cursor);
		}

		var newText = sb.ToString();
		List<MappedEntity> remapped = [];
		foreach (var entity in entities)
		{
			var newStart = MapIndex(entity.Start, mergedRemovals);
			var newEnd = MapIndex(entity.End, mergedRemovals);
			if (newEnd > newStart)
			{
				remapped.Add(entity with { Start = newStart, End = newEnd });
			}
		}

		return (newText, remapped);
	}

	private static int MapIndex(int position, IReadOnlyList<TextRange> mergedRemovals)
	{
		var removed = 0;
		foreach (var range in mergedRemovals)
		{
			if (position <= range.Start)
			{
				break;
			}

			if (position >= range.End)
			{
				removed += range.End - range.Start;
			}
			else
			{
				removed += position - range.Start;
				break;
			}
		}

		return position - removed;
	}

	private static (string Text, List<MappedEntity> Entities) CleanupWhitespace(
		string text,
		List<MappedEntity> entities
	)
	{
		var normalized = text.Replace("\r\n", "\n");
		if (normalized.Length != text.Length)
		{
			// Приведение \r\n -> \n сдвигает позиции; собираем точные диапазоны удаляемых \r
			List<TextRange> crRanges = [];
			for (var i = 0; i < text.Length - 1; i++)
			{
				if (text[i] == '\r' && text[i + 1] == '\n')
				{
					crRanges.Add(new TextRange(i, i + 1));
				}
			}

			(text, entities) = ApplyRemovals(text, crRanges, entities);
		}

		List<TextRange> extraWhitespace = [];
		foreach (Match m in TrailingSpacesBeforeNewlineRegex().Matches(text))
		{
			extraWhitespace.Add(new TextRange(m.Index, m.Index + m.Length));
		}

		foreach (Match m in LeadingSpacesAfterNewlineRegex().Matches(text))
		{
			extraWhitespace.Add(new TextRange(m.Index, m.Index + m.Length));
		}

		foreach (Match m in MultipleSpacesRegex().Matches(text))
		{
			if (m.Length > 1)
			{
				extraWhitespace.Add(new TextRange(m.Index + 1, m.Index + m.Length));
			}
		}

		if (extraWhitespace.Count > 0)
		{
			(text, entities) = ApplyRemovals(text, MergeRanges(extraWhitespace), entities);
		}

		List<TextRange> extraNewlines = [];
		foreach (Match m in MultipleNewlinesRegex().Matches(text))
		{
			if (m.Length > 2)
			{
				extraNewlines.Add(new TextRange(m.Index + 2, m.Index + m.Length));
			}
		}

		if (extraNewlines.Count > 0)
		{
			(text, entities) = ApplyRemovals(text, MergeRanges(extraNewlines), entities);
		}

		return TrimEdges(text, entities);
	}

	private static (string Text, List<MappedEntity> Entities) TrimEdges(
		string text,
		List<MappedEntity> entities
	)
	{
		if (text.Length == 0)
		{
			return (text, entities);
		}

		var start = 0;
		while (start < text.Length && char.IsWhiteSpace(text[start]))
		{
			start++;
		}

		var end = text.Length;
		while (end > start && char.IsWhiteSpace(text[end - 1]))
		{
			end--;
		}

		if (start == 0 && end == text.Length)
		{
			return (text, entities);
		}

		List<TextRange> trimRanges = [];
		if (start > 0)
		{
			trimRanges.Add(new TextRange(0, start));
		}

		if (end < text.Length)
		{
			trimRanges.Add(new TextRange(end, text.Length));
		}

		return ApplyRemovals(text, trimRanges, entities);
	}

	private static string RenderHtml(string text, IReadOnlyList<MappedEntity> entities)
	{
		List<HtmlEntityTag> formattable = [];
		foreach (var mapped in entities
			         .OrderBy(e => e.Start)
			         .ThenByDescending(e => e.End - e.Start))
		{
			if (TryGetTags(mapped.Entity, out var openTag, out var closeTag))
			{
				formattable.Add(new HtmlEntityTag(mapped.Start, mapped.End, openTag, closeTag));
			}
		}

		if (formattable.Count == 0)
		{
			return EscapeHtml(text);
		}

		var boundaries = new SortedSet<int> { 0, text.Length };
		foreach (var tag in formattable)
		{
			boundaries.Add(tag.Start);
			boundaries.Add(tag.End);
		}

		var sb = new StringBuilder(text.Length + formattable.Count * 12);
		var activeStack = new List<HtmlEntityTag>();
		var prevPos = 0;

		foreach (var pos in boundaries)
		{
			if (pos > prevPos)
			{
				sb.Append(EscapeHtml(text.AsSpan(prevPos, pos - prevPos)));
			}

			var closingAny = activeStack.Any(t => t.End == pos);
			if (closingAny)
			{
				// Если закрываемый тег не на вершине стека, временно закрываем и затем восстанавливаем внутренние теги
				var reopen = new List<HtmlEntityTag>();
				while (activeStack.Count > 0)
				{
					var top = activeStack[^1];
					activeStack.RemoveAt(activeStack.Count - 1);
					sb.Append(top.CloseTag);

					if (top.End != pos)
					{
						reopen.Add(top);
					}
					else if (!activeStack.Any(t => t.End == pos))
					{
						break;
					}
				}

				for (var i = reopen.Count - 1; i >= 0; i--)
				{
					var restored = reopen[i];
					sb.Append(restored.OpenTag);
					activeStack.Add(restored);
				}
			}

			foreach (var tag in formattable.Where(t => t.Start == pos))
			{
				sb.Append(tag.OpenTag);
				activeStack.Add(tag);
			}

			prevPos = pos;
		}

		for (var i = activeStack.Count - 1; i >= 0; i--)
		{
			sb.Append(activeStack[i].CloseTag);
		}

		return sb.ToString();
	}

	private static bool TryGetTags(MessageEntity entity, out string openTag, out string closeTag)
	{
		switch (entity.Type)
		{
			case MessageEntityType.Bold:
				openTag = "<b>";
				closeTag = "</b>";
				return true;
			case MessageEntityType.Italic:
				openTag = "<i>";
				closeTag = "</i>";
				return true;
			case MessageEntityType.Underline:
				openTag = "<u>";
				closeTag = "</u>";
				return true;
			case MessageEntityType.Strikethrough:
				openTag = "<s>";
				closeTag = "</s>";
				return true;
			case MessageEntityType.Spoiler:
				openTag = "<tg-spoiler>";
				closeTag = "</tg-spoiler>";
				return true;
			case MessageEntityType.Code:
				openTag = "<code>";
				closeTag = "</code>";
				return true;
			case MessageEntityType.Pre:
				if (!string.IsNullOrWhiteSpace(entity.Language))
				{
					openTag = $"<pre><code class=\"language-{EscapeAttr(entity.Language)}\">";
					closeTag = "</code></pre>";
				}
				else
				{
					openTag = "<pre>";
					closeTag = "</pre>";
				}

				return true;
			case MessageEntityType.Blockquote:
				openTag = "<blockquote>";
				closeTag = "</blockquote>";
				return true;
			case MessageEntityType.ExpandableBlockquote:
				openTag = "<blockquote expandable>";
				closeTag = "</blockquote>";
				return true;
			case MessageEntityType.TextLink when !string.IsNullOrWhiteSpace(entity.Url):
				openTag = $"<a href=\"{EscapeAttr(entity.Url)}\">";
				closeTag = "</a>";
				return true;
			case MessageEntityType.TextMention when entity.User is not null:
				openTag = $"<a href=\"tg://user?id={entity.User.Id}\">";
				closeTag = "</a>";
				return true;
			case MessageEntityType.CustomEmoji when !string.IsNullOrWhiteSpace(entity.CustomEmojiId):
				openTag = $"<tg-emoji emoji-id=\"{EscapeAttr(entity.CustomEmojiId)}\">";
				closeTag = "</tg-emoji>";
				return true;
			default:
				openTag = string.Empty;
				closeTag = string.Empty;
				return false;
		}
	}

	private static string EscapeHtml(ReadOnlySpan<char> text)
	{
		var sb = new StringBuilder(text.Length);
		foreach (var ch in text)
		{
			switch (ch)
			{
				case '&':
					sb.Append("&amp;");
					break;
				case '<':
					sb.Append("&lt;");
					break;
				case '>':
					sb.Append("&gt;");
					break;
				default:
					sb.Append(ch);
					break;
			}
		}

		return sb.ToString();
	}

	private static string EscapeAttr(string value) =>
		EscapeHtml(value).Replace("\"", "&quot;", StringComparison.Ordinal);

	private static string TruncatePlainHtml(string rawText, int maxLength)
	{
		var sb = new StringBuilder(maxLength);
		for (var i = 0; i < rawText.Length; i++)
		{
			var ch = rawText[i];
			string token;
			if (char.IsHighSurrogate(ch) && i + 1 < rawText.Length && char.IsLowSurrogate(rawText[i + 1]))
			{
				token = rawText.Substring(i, 2);
				i++;
			}
			else
			{
				token = ch switch
				{
					'&' => "&amp;",
					'<' => "&lt;",
					'>' => "&gt;",
					_ => ch.ToString()
				};
			}

			if (sb.Length + token.Length > maxLength)
			{
				break;
			}

			sb.Append(token);
		}

		return sb.ToString();
	}

	private sealed record TextRange(int Start, int End);

	private sealed record MappedEntity(MessageEntity Entity, int Start, int End);

	private sealed record HtmlEntityTag(int Start, int End, string OpenTag, string CloseTag);
}
