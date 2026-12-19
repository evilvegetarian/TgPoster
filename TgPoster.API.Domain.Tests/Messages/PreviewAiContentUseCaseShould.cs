using Microsoft.AspNetCore.Http;
using Moq;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.OpenRouter;
using Shared.OpenRouter.Models.Request;
using Shared.OpenRouter.Models.Response;
using Shared.Telegram;
using Shared.Video;
using Shouldly;
using Telegram.Bot;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.CreateMessagesFromFiles;
using TgPoster.API.Domain.UseCases.Messages.GenerateAiContent;
using TgPoster.API.Domain.UseCases.Messages.ListMessage;
using TgPoster.API.Domain.UseCases.Messages.PreviewAiContent;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.Tests.Messages;

public sealed class PreviewAiContentUseCaseShould : IDisposable
{
	private readonly TelegramBotManager botManager = new();
	private readonly Mock<ICryptoAES> crypto = new();
	private readonly Mock<IOpenRouterClient> openRouter = new();
	private readonly Guid scheduleId = Guid.NewGuid();
	private readonly Mock<IPreviewAiContentStorage> storage = new();
	private readonly PreviewAiContentUseCase sut;
	private readonly Mock<ITelegramService> telegramService = new();
	private readonly Guid userId = Guid.NewGuid();

	public PreviewAiContentUseCaseShould()
	{
		var identity = new Mock<IIdentityProvider>();
		identity.Setup(x => x.Current).Returns(new Identity(userId));

		storage.Setup(x => x.ExistScheduleAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		storage.Setup(x => x.GetOpenRouterByScheduleAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new OpenRouterDto { ScheduleId = scheduleId, Model = "openai/gpt-4o-mini", Token = "enc" });
		storage.Setup(x => x.GetPromptSettingByScheduleAsync(scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new GenerateAiContentPromptSettingDto
			{
				Topic = "IT-канал", TextPrompt = "Коротко", PhotoPrompt = "Подпись к фото", VideoPrompt = "Подпись к видео"
			});

		crypto.Setup(x => x.Decrypt("secret", "enc")).Returns("plain");
		crypto.Setup(x => x.Decrypt("tg-secret", "enc-bot")).Returns("123456:ABC-DEF");
		openRouter.Setup(x => x.ToLocalImageDataUrl(It.IsAny<byte[]>(), It.IsAny<string>()))
			.Returns("data:image/png;base64,AAA");
		openRouter.Setup(x => x.SendMessageRawAsync(
				"plain", "openai/gpt-4o-mini", It.IsAny<List<ChatMessage>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(CreateResponse("<b>Готовый пост</b>"));

		var botStorage = new Mock<IGetTelegramBotStorage>();
		botStorage.Setup(x => x.GetTelegramBotByScheduleIdAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new TelegramBotDto { ApiTelegram = "enc-bot", ChatId = 1 });

		var tokenService = new TelegramTokenService(
			botStorage.Object, identity.Object, crypto.Object, new TelegramOptions { SecretKey = "tg-secret" });

		sut = new PreviewAiContentUseCase(
			storage.Object,
			openRouter.Object,
			crypto.Object,
			telegramService.Object,
			tokenService,
			botManager,
			new VideoService(),
			new OpenRouterOptions { SecretKey = "secret" },
			identity.Object);
	}

	public void Dispose() => botManager.Dispose();

	[Fact]
	public async Task GenerateTextPost_WhenOnlyTopicProvided()
	{
		var command = new PreviewAiContentCommand(scheduleId, null, "Релиз .NET 10", null, [], []);

		var response = await sut.Handle(command, CancellationToken.None);

		response.Content.ShouldBe("<b>Готовый пост</b>");
		openRouter.Verify(
			x => x.SendMessageRawAsync(
				"plain",
				"openai/gpt-4o-mini",
				It.Is<List<ChatMessage>>(m => m.Count == 2),
				It.IsAny<CancellationToken>()),
			Times.Once);
	}

	[Fact]
	public async Task IncludeUploadedAndExistingImages_WhenGeneratingCaption()
	{
		var messageId = Guid.NewGuid();
		var existingFileId = Guid.NewGuid();
		storage.Setup(x => x.GetMessageFilesAsync(
				messageId, scheduleId, userId, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync([new FileDto { Id = existingFileId, ContentType = "image/png", TgFileId = "tg-photo" }]);
		telegramService.Setup(x => x.GetByteFileAsync(It.IsAny<TelegramBotClient>(), "tg-photo", It.IsAny<CancellationToken>()))
			.ReturnsAsync([1, 2, 3]);

		var uploadedFile = CreateImageFormFile("pic.png", "image/png", [4, 5, 6]);
		var command = new PreviewAiContentCommand(
			scheduleId, null, "Утренний кофе", messageId, [existingFileId], [uploadedFile]);

		var response = await sut.Handle(command, CancellationToken.None);

		response.Content.ShouldBe("<b>Готовый пост</b>");
		openRouter.Verify(
			x => x.SendMessageRawAsync(
				"plain",
				"openai/gpt-4o-mini",
				It.Is<List<ChatMessage>>(m =>
					((List<MessageContentPart>)m[1].Content).Count(p => p.Type == "image_url") == 2),
				It.IsAny<CancellationToken>()),
			Times.Once);
	}

	[Fact]
	public async Task ThrowScheduleNotFound_WhenScheduleNotOwned()
	{
		storage.Setup(x => x.ExistScheduleAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);
		var command = new PreviewAiContentCommand(scheduleId, "Текст", null, null, [], []);

		await Should.ThrowAsync<ScheduleNotFoundException>(() => sut.Handle(command, CancellationToken.None));
	}

	[Fact]
	public async Task ThrowOpenRouterNotFound_WhenModelMissing()
	{
		storage.Setup(x => x.GetOpenRouterByScheduleAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync((OpenRouterDto?)null);
		var command = new PreviewAiContentCommand(scheduleId, "Текст", null, null, [], []);

		await Should.ThrowAsync<OpenRouterSettingNotFoundException>(() => sut.Handle(command, CancellationToken.None));
	}

	[Fact]
	public async Task ThrowPromptGenerationException_WhenAllInputsAndProfileAreEmpty()
	{
		storage.Setup(x => x.GetPromptSettingByScheduleAsync(scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync((GenerateAiContentPromptSettingDto?)null);
		var command = new PreviewAiContentCommand(scheduleId, null, null, null, [], []);

		await Should.ThrowAsync<PromptGenerationException>(() => sut.Handle(command, CancellationToken.None));
	}

	private static IFormFile CreateImageFormFile(string name, string contentType, byte[] content)
	{
		var stream = new MemoryStream(content);
		return new FormFile(stream, 0, content.Length, "Files", name)
		{
			Headers = new HeaderDictionary(),
			ContentType = contentType
		};
	}

	private static ChatCompletionResponse CreateResponse(string content) => new()
	{
		Id = "resp-1",
		Model = "openai/gpt-4o-mini",
		Usage = new UsageStats(),
		Choices =
		[
			new Choice
			{
				Message = new ChatMessage { Role = "assistant", Content = content },
				FinishReason = "stop"
			}
		]
	};
}
