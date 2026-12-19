using System.Text;
using System.Text.RegularExpressions;
using Shared.CrossPosting;

namespace Shared.Utilities;

/// <summary>
/// Очистка ссылок и @упоминаний из Telegram HTML-текста с сохранением остальных тегов форматирования
/// </summary>
public static partial class TelegramHtmlLinkCleaner
{
	/// <summary>
	/// Удаляет ссылки и упоминания из HTML-текста, если включён флаг <paramref name="removeLinks" />
	/// </summary>
	/// <param name="html"></param>
	/// <param name="removeLinks"></param>
	/// <returns></returns>
	public static string? Clean(string? html, bool removeLinks)
	{
		if (string.IsNullOrWhiteSpace(html))
		{
			return null;
		}

		if (!removeLinks)
		{
			return html.Trim();
		}

		// Сначала вырезаем HTML-ссылки целиком вместе с текстом анкора
		var result = AnchorTagRegex().Replace(html, string.Empty);

		// Внутри оставшихся HTML-тегов (например, custom emoji или code language) текст не трогаем
		result = StripPlainUrlsAndMentionsOutsideTags(result);

		// Повторно схлопываем пустые парные теги на случай вложенного форматирования (например, <b><i> </i></b>)
		string prev;
		do
		{
			prev = result;
			result = EmptyPairedTagRegex().Replace(result, string.Empty);
		} while (result != prev);

		result = NormalizeWhitespace(result);

		return string.IsNullOrWhiteSpace(TelegramHtmlToText.Convert(result))
			? null
			: result;
	}

	private static string StripPlainUrlsAndMentionsOutsideTags(string html)
	{
		var matches = HtmlTagRegex().Matches(html);
		if (matches.Count == 0)
		{
			return StripPlainUrlsAndMentions(html);
		}

		var sb = new StringBuilder(html.Length);
		var lastIndex = 0;
		foreach (Match match in matches)
		{
			if (match.Index > lastIndex)
			{
				sb.Append(StripPlainUrlsAndMentions(html[lastIndex..match.Index]));
			}

			sb.Append(match.Value);
			lastIndex = match.Index + match.Length;
		}

		if (lastIndex < html.Length)
		{
			sb.Append(StripPlainUrlsAndMentions(html[lastIndex..]));
		}

		return sb.ToString();
	}

	private static string StripPlainUrlsAndMentions(string text)
	{
		var result = PlainUrlRegex().Replace(text, string.Empty);
		result = MentionRegex().Replace(result, string.Empty);
		return result;
	}

	private static string NormalizeWhitespace(string text)
	{
		var result = NewLineRegex().Replace(text, "\n");
		result = TrailingSpacesBeforeNewlineRegex().Replace(result, string.Empty);
		result = LeadingSpacesAfterNewlineRegex().Replace(result, string.Empty);
		result = MultipleSpacesRegex().Replace(result, " ");
		result = MultipleNewlinesRegex().Replace(result, "\n\n");
		return result.Trim();
	}

	[GeneratedRegex(@"<a\b[^>]*>.*?</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
	private static partial Regex AnchorTagRegex();

	[GeneratedRegex(@"<[^<>]+>", RegexOptions.CultureInvariant)]
	private static partial Regex HtmlTagRegex();

	[GeneratedRegex(@"(https?://|t\.me/|www\.)[^\s<>()]*[^\s<>().,!?;:]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex PlainUrlRegex();

	[GeneratedRegex(@"(?<![a-zA-Z0-9._%+-])@[a-zA-Z0-9_]{3,}", RegexOptions.CultureInvariant)]
	private static partial Regex MentionRegex();

	[GeneratedRegex(@"<(b|i|u|s|code|pre|blockquote|tg-spoiler|span)(?:\s+[^>]*)?>\s*</\1>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex EmptyPairedTagRegex();

	[GeneratedRegex(@"\r\n|\r", RegexOptions.CultureInvariant)]
	private static partial Regex NewLineRegex();

	[GeneratedRegex(@"[ \t]+(?=\n)", RegexOptions.CultureInvariant)]
	private static partial Regex TrailingSpacesBeforeNewlineRegex();

	[GeneratedRegex(@"(?<=\n)[ \t]+", RegexOptions.CultureInvariant)]
	private static partial Regex LeadingSpacesAfterNewlineRegex();

	[GeneratedRegex(@" {2,}", RegexOptions.CultureInvariant)]
	private static partial Regex MultipleSpacesRegex();

	[GeneratedRegex(@"\n{3,}", RegexOptions.CultureInvariant)]
	private static partial Regex MultipleNewlinesRegex();
}
