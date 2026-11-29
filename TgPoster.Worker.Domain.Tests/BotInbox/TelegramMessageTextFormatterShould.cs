using Shouldly;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TgPoster.Worker.Domain.UseCases.BotInbox;

namespace TgPoster.Worker.Domain.Tests.BotInbox;

public sealed class TelegramMessageTextFormatterShould
{
	[Fact]
	public void PreserveHtmlFormatting_WhenDefaultSettings()
	{
		const string raw = "Привет мир и <b>код</b>";
		MessageEntity[] entities =
		[
			new() { Type = MessageEntityType.Bold, Offset = 0, Length = 10 },
			new() { Type = MessageEntityType.Italic, Offset = 7, Length = 3 },
			new() { Type = MessageEntityType.Code, Offset = 13, Length = 10 }
		];

		var result = TelegramMessageTextFormatter.Format(raw, entities, BotInboxSettingsDto.Default);

		result.ShouldBe("<b>Привет <i>мир</i></b> и <code>&lt;b&gt;код&lt;/b&gt;</code>");
	}

	[Fact]
	public void RenderLinksPreSpoilerAndBlockquote_WhenEntitiesPresent()
	{
		const string raw = "Ссылка код спойлер цитата";
		MessageEntity[] entities =
		[
			new() { Type = MessageEntityType.TextLink, Offset = 0, Length = 6, Url = "https://example.com?a=1&b=2" },
			new() { Type = MessageEntityType.Pre, Offset = 7, Length = 3, Language = "csharp" },
			new() { Type = MessageEntityType.Spoiler, Offset = 11, Length = 7 },
			new() { Type = MessageEntityType.ExpandableBlockquote, Offset = 19, Length = 6 }
		];

		var result = TelegramMessageTextFormatter.Format(raw, entities, BotInboxSettingsDto.Default);

		result.ShouldBe(
			"<a href=\"https://example.com?a=1&amp;b=2\">Ссылка</a> "
			+ "<pre><code class=\"language-csharp\">код</code></pre> "
			+ "<tg-spoiler>спойлер</tg-spoiler> "
			+ "<blockquote expandable>цитата</blockquote>");
	}

	[Fact]
	public void ReturnNull_WhenRemoveTextEnabled()
	{
		var settings = BotInboxSettingsDto.Default with { RemoveText = true };

		var result = TelegramMessageTextFormatter.Format("Любой текст", null, settings);

		result.ShouldBeNull();
	}

	[Fact]
	public void RemoveLinksAndKeepFormatting_WhenRemoveLinksEnabled()
	{
		const string raw = "Важная новость подробнее https://t.me/mychannel и тут";
		MessageEntity[] entities =
		[
			new() { Type = MessageEntityType.Bold, Offset = 0, Length = 6 },
			new() { Type = MessageEntityType.TextLink, Offset = 15, Length = 9, Url = "https://example.com" },
			new() { Type = MessageEntityType.Url, Offset = 25, Length = 22 },
			new() { Type = MessageEntityType.Italic, Offset = 50, Length = 3 }
		];
		var settings = BotInboxSettingsDto.Default with { RemoveLinks = true };

		var result = TelegramMessageTextFormatter.Format(raw, entities, settings);

		result.ShouldBe("<b>Важная</b> новость и <i>тут</i>");
	}

	[Fact]
	public void RemoveRawUrlWithoutEntities_WhenRemoveLinksEnabled()
	{
		const string raw = "Читай на t.me/channel_name завтра";
		var settings = BotInboxSettingsDto.Default with { RemoveLinks = true };

		var result = TelegramMessageTextFormatter.Format(raw, null, settings);

		result.ShouldBe("Читай на завтра");
	}

	[Fact]
	public void RemoveMentionsAndHashtags_WhenEnabled()
	{
		const string raw = "Пост от @author про #dotnet #news";
		MessageEntity[] entities =
		[
			new() { Type = MessageEntityType.Mention, Offset = 8, Length = 7 },
			new() { Type = MessageEntityType.Hashtag, Offset = 20, Length = 7 },
			new() { Type = MessageEntityType.Hashtag, Offset = 28, Length = 5 }
		];
		var settings = BotInboxSettingsDto.Default with { RemoveMentions = true, RemoveHashtags = true };

		var result = TelegramMessageTextFormatter.Format(raw, entities, settings);

		result.ShouldBe("Пост от про");
	}

	[Fact]
	public void StripTagsAndEscapeHtml_WhenStripFormattingEnabled()
	{
		const string raw = "Жирный <текст> & ещё";
		MessageEntity[] entities =
		[
			new() { Type = MessageEntityType.Bold, Offset = 0, Length = 6 }
		];
		var settings = BotInboxSettingsDto.Default with { StripFormatting = true };

		var result = TelegramMessageTextFormatter.Format(raw, entities, settings);

		result.ShouldBe("Жирный &lt;текст&gt; &amp; ещё");
	}

	[Fact]
	public void ReturnNull_WhenTextBecomesEmptyAfterFiltering()
	{
		const string raw = "@channel https://t.me/channel #promo";
		MessageEntity[] entities =
		[
			new() { Type = MessageEntityType.Mention, Offset = 0, Length = 8 },
			new() { Type = MessageEntityType.Url, Offset = 9, Length = 20 },
			new() { Type = MessageEntityType.Hashtag, Offset = 30, Length = 6 }
		];
		var settings = BotInboxSettingsDto.Default with
		{
			RemoveLinks = true,
			RemoveMentions = true,
			RemoveHashtags = true
		};

		var result = TelegramMessageTextFormatter.Format(raw, entities, settings);

		result.ShouldBeNull();
	}

	[Fact]
	public void FallbackToPlainTextWithinLimit_WhenHtmlExceeds4096Characters()
	{
		var chars = Enumerable.Repeat('a', 3500).ToArray();
		var raw = new string(chars);
		var entities = Enumerable.Range(0, 200)
			.Select(i => new MessageEntity { Type = MessageEntityType.Bold, Offset = i * 2, Length = 1 })
			.ToArray();

		var result = TelegramMessageTextFormatter.Format(raw, entities, BotInboxSettingsDto.Default);

		result.ShouldNotBeNull();
		result.Length.ShouldBeLessThanOrEqualTo(4096);
		result.ShouldBe(raw);
	}
}
