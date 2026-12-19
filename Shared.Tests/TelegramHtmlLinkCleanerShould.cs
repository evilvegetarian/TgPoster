using Shared.Utilities;
using Shouldly;

namespace Shared.Tests;

public sealed class TelegramHtmlLinkCleanerShould
{
	[Fact]
	public void Clean_WhenRemoveLinksFalse_ReturnsTrimmedOriginal()
	{
		var html = "  <b>Привет</b> https://example.com @mychannel  ";

		var result = TelegramHtmlLinkCleaner.Clean(html, false);

		result.ShouldBe("<b>Привет</b> https://example.com @mychannel");
	}

	[Fact]
	public void Clean_WhenNullOrWhitespace_ReturnsNull()
	{
		TelegramHtmlLinkCleaner.Clean(null, true).ShouldBeNull();
		TelegramHtmlLinkCleaner.Clean("   \n\t ", true).ShouldBeNull();
		TelegramHtmlLinkCleaner.Clean("   ", false).ShouldBeNull();
	}

	[Fact]
	public void Clean_RemovesPlainUrlsAndMentions_PreservingFormatting()
	{
		var html = "<b>Новость</b>: заходи на https://example.com/path и t.me/test_chan или www.site.ru! Пиши @support_bot\n<i>Подробнее в профиле</i>";

		var result = TelegramHtmlLinkCleaner.Clean(html, true);

		result.ShouldBe("<b>Новость</b>: заходи на и или ! Пиши\n<i>Подробнее в профиле</i>");
	}

	[Fact]
	public void Clean_RemovesAnchorTagsWithInnerText()
	{
		var html = "Смотри <a href=\"https://t.me/channel\"><b>мой канал</b></a> и <tg-spoiler>секрет</tg-spoiler>";

		var result = TelegramHtmlLinkCleaner.Clean(html, true);

		result.ShouldBe("Смотри и <tg-spoiler>секрет</tg-spoiler>");
	}

	[Fact]
	public void Clean_RemovesEmptyPairedTagsAfterStrippingLinks()
	{
		var html = "Привет <b><a href=\"https://t.me/a\">ссылка</a></b> <i>@user_name</i> мир";

		var result = TelegramHtmlLinkCleaner.Clean(html, true);

		result.ShouldBe("Привет мир");
	}

	[Fact]
	public void Clean_WhenOnlyLinksAndMentions_ReturnsNull()
	{
		var html = "<b><a href=\"https://t.me/a\">канал</a></b> @my_channel https://example.com";

		var result = TelegramHtmlLinkCleaner.Clean(html, true);

		result.ShouldBeNull();
	}

	[Fact]
	public void Clean_CollapsesExtraBlankLinesAndSpaces()
	{
		var html = "Первая строка\n\n\n\nhttps://example.com\n\n\nВторая строка   ";

		var result = TelegramHtmlLinkCleaner.Clean(html, true);

		result.ShouldBe("Первая строка\n\nВторая строка");
	}

	[Fact]
	public void Clean_PreservesEmailAddresses()
	{
		var html = "Пиши на test@example.com или @mychannel";

		var result = TelegramHtmlLinkCleaner.Clean(html, true);

		result.ShouldBe("Пиши на test@example.com или");
	}
}
