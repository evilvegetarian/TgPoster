using Shared.AiContent;
using Shared.OpenRouter.Models.Request;
using Shared.Utilities;
using Shouldly;

namespace Shared.Tests.AiContent;

public sealed class AiPostPromptComposerShould
{
	[Fact]
	public void PreserveLinksTagsMentionsAndEmoji_WhenTranslatingPost()
	{
		const string text = "<b>Hello</b> @name #news 😀 https://example.com";

		var messages = AiPostPromptComposer.BuildTranslationMessages(text, "ru");
		var translation = AiPostPromptComposer.ReadTranslation(text,
			"⟦0⟧Привет⟦1⟧ ⟦2⟧ ⟦3⟧ ⟦4⟧ ⟦5⟧");

		messages[0].Content.ToString()!.ShouldContain("«ru»");
		messages[1].Content.ShouldBe("⟦0⟧Hello⟦1⟧ ⟦2⟧ ⟦3⟧ ⟦4⟧ ⟦5⟧");
		translation.ShouldBe("<b>Привет</b> @name #news 😀 https://example.com");
	}

	[Fact]
	public void EscapeModelOutput_WhenTranslationContainsNewTags()
	{
		AiPostPromptComposer.ReadTranslation("Hello", "<b>Привет</b> & мир")
			.ShouldBe("&lt;b&gt;Привет&lt;/b&gt; &amp; мир");
	}

	[Theory]
	[InlineData("[SAME_LANGUAGE]")]
	[InlineData("Hello ⟦0⟧")]
	[InlineData("Hello @name")]
	public void SkipDuplicateTranslation_WhenAlreadyInTargetLanguage(string content)
	{
		AiPostPromptComposer.ReadTranslation("Hello @name", content).ShouldBeNull();
	}

	[Theory]
	[InlineData("Привет")]
	[InlineData("⟦1⟧Привет⟦0⟧")]
	[InlineData("⟦0⟧Привет⟦0⟧")]
	[InlineData("")]
	public void RejectTranslation_WhenModelCorruptsFormatting(string content)
	{
		Should.Throw<InvalidDataException>(() => AiPostPromptComposer.ReadTranslation("<i>Hello</i>", content));
	}

	[Fact]
	public void BuildTextPostFromTopic_WhenNoMediaAndNoExistingText()
	{
		var profile = new AiPromptProfile("Ироничный канал про .NET", "Пиши живо и кратко", "Подпись к фото", "Подпись к видео");
		var input = new AiPostGenerationInput(profile, null, "Почему упал прод в пятницу", []);

		var messages = AiPostPromptComposer.BuildMessages(input);

		messages.Count.ShouldBe(2);
		messages[0].Role.ShouldBe("system");
		var systemText = messages[0].Content.ShouldBeOfType<string>();
		systemText.ShouldContain("до 3500 символов");
		systemText.ShouldContain("Ироничный канал про .NET");
		systemText.ShouldContain("Пиши живо и кратко");
		systemText.ShouldNotContain("Подпись к фото");
		systemText.ShouldNotContain("Подпись к видео");

		var userParts = messages[1].Content.ShouldBeOfType<List<MessageContentPart>>();
		userParts.Count.ShouldBe(1);
		userParts[0].Type.ShouldBe("text");
		userParts[0].Text.ShouldNotBeNull().ShouldContain("Почему упал прод в пятницу");
	}

	[Fact]
	public void BuildPhotoCaptionWithSeparateParts_WhenPhotoAttached()
	{
		var profile = new AiPromptProfile("Путешествия", "Текст поста", "Ёмкая подпись к фото", "Подпись к видео");
		List<AiMediaAttachment> media = [new(false, 0, "data:image/jpeg;base64,AAA")];
		var input = new AiPostGenerationInput(profile, null, null, media);

		var messages = AiPostPromptComposer.BuildMessages(input);

		var systemText = messages[0].Content.ShouldBeOfType<string>();
		systemText.ShouldContain("не более 900 символов");
		systemText.ShouldContain("Ёмкая подпись к фото");
		systemText.ShouldNotContain("Подпись к видео");

		var userParts = messages[1].Content.ShouldBeOfType<List<MessageContentPart>>();
		userParts.Count.ShouldBe(3);
		userParts[0].Type.ShouldBe("text");
		userParts[1].Type.ShouldBe("text");
		userParts[1].Text.ShouldBe("Фото:");
		userParts[1].ImageUrl.ShouldBeNull();
		userParts[2].Type.ShouldBe("image_url");
		userParts[2].Text.ShouldBeNull();
		userParts[2].ImageUrl!.Url.ShouldBe("data:image/jpeg;base64,AAA");
	}

	[Fact]
	public void BuildVideoCaption_WhenVideoHasPreviewsOrWithoutPreviews()
	{
		var profile = new AiPromptProfile(null, "Общие инструкции", "Подпись к фото", "Подпись к видео");
		List<AiMediaAttachment> previews =
		[
			new(true, 1, "data:image/jpeg;base64,F1"),
			new(true, 1, "data:image/jpeg;base64,F2")
		];

		var withPreviews = AiPostPromptComposer.BuildMessages(new AiPostGenerationInput(profile, null, null, previews));
		var withoutPreviews = AiPostPromptComposer.BuildMessages(
			new AiPostGenerationInput(profile, "Черновик", null, [], HasVideoWithoutPreviews: true));

		var systemWithPreviews = withPreviews[0].Content.ShouldBeOfType<string>();
		systemWithPreviews.ShouldContain("Подпись к видео");
		systemWithPreviews.ShouldContain("не более 900 символов");
		var partsWithPreviews = withPreviews[1].Content.ShouldBeOfType<List<MessageContentPart>>();
		partsWithPreviews.Count.ShouldBe(5);
		partsWithPreviews[1].Text.ShouldBe("Кадр видео 1:");
		partsWithPreviews[3].Text.ShouldBe("Кадр видео 1:");

		var systemWithoutPreviews = withoutPreviews[0].Content.ShouldBeOfType<string>();
		systemWithoutPreviews.ShouldContain("Подпись к видео");
		systemWithoutPreviews.ShouldContain("не более 900 символов");
	}

	[Fact]
	public void StripCodeFenceAndKeepValidTelegramHtml_WhenSanitizingOutput()
	{
		var raw = "```html\n<b>Привет</b>, мир!\n```";

		var result = AiPostPromptComposer.SanitizeOutput(raw, isMediaCaption: true);

		result.ShouldBe("<b>Привет</b>, мир!");
	}

	[Fact]
	public void EscapeInvalidHtml_WhenModelReturnsUnclosedTagOrBareAngleBracket()
	{
		var unclosed = "<b>Заголовок без закрытия";
		var bareAngle = "Если x < 5, то жмём старт";

		var unclosedResult = AiPostPromptComposer.SanitizeOutput(unclosed, isMediaCaption: false);
		var bareAngleResult = AiPostPromptComposer.SanitizeOutput(bareAngle, isMediaCaption: false);

		PostSignatureComposer.IsValidTelegramHtml(unclosedResult).ShouldBeTrue();
		unclosedResult.ShouldContain("&lt;b&gt;");
		bareAngleResult.ShouldContain("&lt;");
	}

	[Fact]
	public void TruncateCaption_WhenMediaCaptionExceedsTelegramLimit()
	{
		var longText = new string('а', TelegramLimits.CaptionLength + 200);

		var result = AiPostPromptComposer.SanitizeOutput(longText, isMediaCaption: true);

		result.Length.ShouldBeLessThanOrEqualTo(TelegramLimits.CaptionLength);
		result.ShouldEndWith("…");
	}
}
