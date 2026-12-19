using Shared.AiContent;
using Shouldly;

namespace Shared.Tests.AiContent;

public sealed class AiPromptGeneratorComposerShould
{
	[Fact]
	public void IncludeTopicAndLabeledSamples_WhenBuildingMessages()
	{
		List<PromptSamplePost> samples =
		[
			new("Первый пост с фото", HasPhoto: true, HasVideo: false),
			new("Второй пост с видео", HasPhoto: false, HasVideo: true),
			new("Третий текстовый пост", HasPhoto: false, HasVideo: false)
		];

		var messages = AiPromptGeneratorComposer.BuildMessages("DevOps без боли", "Ops Channel", "Описание", samples);

		messages.Count.ShouldBe(2);
		var userText = messages[1].Content.ShouldBeOfType<string>();
		userText.ShouldContain("DevOps без боли");
		userText.ShouldContain("Ops Channel");
		userText.ShouldContain("[Фото]");
		userText.ShouldContain("[Видео]");
		userText.ShouldContain("[Текст]");
	}

	[Fact]
	public void ParseCleanJsonAndCodeFencedJson_WhenResponseIsValid()
	{
		var clean = """
		            {"topic":"Т","textPrompt":"Текст","photoPrompt":"Фото","videoPrompt":"Видео"}
		            """;
		var fenced = """
		             ```json
		             {"topic":"Тема","textPrompt":"Текст 2","photoPrompt":"Фото 2","videoPrompt":"Видео 2"}
		             ```
		             """;

		var cleanResult = AiPromptGeneratorComposer.TryParseResponse(clean);
		var fencedResult = AiPromptGeneratorComposer.TryParseResponse(fenced);

		cleanResult.ShouldNotBeNull();
		cleanResult.Topic.ShouldBe("Т");
		cleanResult.TextPrompt.ShouldBe("Текст");
		cleanResult.PhotoPrompt.ShouldBe("Фото");
		cleanResult.VideoPrompt.ShouldBe("Видео");

		fencedResult.ShouldNotBeNull();
		fencedResult.Topic.ShouldBe("Тема");
		fencedResult.TextPrompt.ShouldBe("Текст 2");
		fencedResult.PhotoPrompt.ShouldBe("Фото 2");
		fencedResult.VideoPrompt.ShouldBe("Видео 2");
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("не json")]
	[InlineData("""{"topic":"Т","textPrompt":"","photoPrompt":"Фото","videoPrompt":"Видео"}""")]
	public void ReturnNull_WhenResponseIsInvalidOrIncomplete(string? raw)
	{
		var result = AiPromptGeneratorComposer.TryParseResponse(raw);

		result.ShouldBeNull();
	}
}
