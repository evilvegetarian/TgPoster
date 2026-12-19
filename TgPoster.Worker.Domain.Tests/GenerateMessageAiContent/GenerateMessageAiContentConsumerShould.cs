using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Security.Cryptography;
using Shared.AiContent;
using Shared.OpenRouter;
using Shared.OpenRouter.Models.Request;
using Shared.OpenRouter.Models.Response;
using Shared.Telegram;
using Shared.Video;
using Shouldly;
using TgPoster.Worker.Domain.ConfigModels;
using TgPoster.Worker.Domain.UseCases.GenerateMessageAiContentConsumer;

namespace TgPoster.Worker.Domain.Tests.GenerateMessageAiContent;

public sealed class GenerateMessageAiContentConsumerShould : IDisposable
{
	private readonly TelegramBotManager botManager = new();
	private readonly Mock<ICryptoAES> crypto = new();
	private readonly Guid messageId = Guid.NewGuid();
	private readonly Mock<IOpenRouterClient> openRouter = new();
	private readonly Mock<IGenerateMessageAiContentConsumerStorage> storage = new();
	private readonly GenerateMessageAiContentConsumer sut;

	public GenerateMessageAiContentConsumerShould()
	{
		crypto.Setup(x => x.Decrypt("tg-secret", "enc-bot")).Returns("123456:ABC-DEF");
		crypto.Setup(x => x.Decrypt("or-secret", "enc-or")).Returns("plain-or");

		sut = new GenerateMessageAiContentConsumer(
			storage.Object,
			openRouter.Object,
			crypto.Object,
			new TelegramOptions { SecretKey = "tg-secret", TelegramSessionId = Guid.Empty },
			new OpenRouterOptions { SecretKey = "or-secret" },
			botManager,
			new VideoService(),
			NullLogger<GenerateMessageAiContentConsumer>.Instance);
	}

	public void Dispose() => botManager.Dispose();

	[Fact]
	public async Task SaveGeneratedText_WhenContextIsPendingAndOpenRouterSucceeds()
	{
		var ctx = CreateContext(isPending: true, model: "openai/gpt-4o-mini", profile: new AiPromptProfile("Тема", "Текст", null, null));
		storage.Setup(x => x.GetMessageContextAsync(messageId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(ctx);
		storage.Setup(x => x.SaveGeneratedTextIfUnchangedAsync(
				messageId, "Исходный текст", "Сгенерированный текст", It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		openRouter.Setup(x => x.SendMessageRawAsync(
				"plain-or", "openai/gpt-4o-mini", It.IsAny<List<ChatMessage>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(CreateResponse("Сгенерированный текст"));

		await sut.Consume(CreateConsumeContext());

		storage.Verify(
			x => x.SaveGeneratedTextIfUnchangedAsync(
				messageId, "Исходный текст", "Сгенерированный текст", It.IsAny<CancellationToken>()),
			Times.Once);
	}

	[Fact]
	public async Task SkipGeneration_WhenMessageIsNotPending()
	{
		storage.Setup(x => x.GetMessageContextAsync(messageId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(CreateContext(isPending: false, model: "openai/gpt-4o-mini", profile: new AiPromptProfile("Тема", null, null, null)));

		await sut.Consume(CreateConsumeContext());

		openRouter.Verify(
			x => x.SendMessageRawAsync(
				It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<ChatMessage>>(), It.IsAny<CancellationToken>()),
			Times.Never);
	}

	[Fact]
	public async Task SkipGeneration_WhenModelOrInstructionsMissing()
	{
		storage.Setup(x => x.GetMessageContextAsync(messageId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(CreateContext(isPending: true, model: null, profile: AiPromptProfile.Empty));

		await sut.Consume(CreateConsumeContext());

		storage.Setup(x => x.GetMessageContextAsync(messageId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(CreateContext(isPending: true, model: "openai/gpt-4o-mini", profile: AiPromptProfile.Empty, useAiForPosts: false));

		await sut.Consume(CreateConsumeContext());

		openRouter.Verify(
			x => x.SendMessageRawAsync(
				It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<ChatMessage>>(), It.IsAny<CancellationToken>()),
			Times.Never);
	}

	[Fact]
	public async Task SwallowOpenRouterFailure_WithoutThrowing()
	{
		storage.Setup(x => x.GetMessageContextAsync(messageId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(CreateContext(isPending: true, model: "openai/gpt-4o-mini", profile: new AiPromptProfile("Тема", "Текст", null, null)));
		openRouter.Setup(x => x.SendMessageRawAsync(
				It.IsAny<string>(), It.IsAny<string>(), It.IsAny<List<ChatMessage>>(), It.IsAny<CancellationToken>()))
			.ThrowsAsync(new InvalidOperationException("OpenRouter timeout"));

		await Should.NotThrowAsync(() => sut.Consume(CreateConsumeContext()));
		storage.Verify(
			x => x.SaveGeneratedTextIfUnchangedAsync(
				It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
			Times.Never);
	}

	private MessageAiGenerationContextDto CreateContext(
		bool isPending,
		string? model,
		AiPromptProfile profile,
		bool useAiForPosts = false
	) => new(
		messageId,
		isPending,
		"Исходный текст",
		useAiForPosts,
		"enc-bot",
		model,
		model is null ? null : "enc-or",
		profile,
		[]);

	private ConsumeContext<GenerateMessageAiContentContract> CreateConsumeContext()
	{
		var context = new Mock<ConsumeContext<GenerateMessageAiContentContract>>();
		context.SetupGet(x => x.Message).Returns(new GenerateMessageAiContentContract { MessageId = messageId });
		context.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);
		return context.Object;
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
