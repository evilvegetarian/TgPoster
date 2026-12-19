using Moq;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.AiContent;
using Shared.Enums;
using Shared.OpenRouter;
using Shared.OpenRouter.Models.Request;
using Shared.OpenRouter.Models.Response;
using Shouldly;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.UseCases.PromptSetting.GeneratePromptSetting;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.Tests.PromptSetting;

public sealed class GeneratePromptSettingUseCaseShould
{
	private const string ValidJson = """
	                                 {"topic":"Канал про бэкенд","textPrompt":"Пиши структурно","photoPrompt":"Подпись к фото","videoPrompt":"Подпись к видео"}
	                                 """;

	private readonly Mock<ICryptoAES> crypto = new();
	private readonly Mock<IOpenRouterClient> openRouter = new();
	private readonly Guid scheduleId = Guid.NewGuid();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Mock<IGeneratePromptSettingStorage> storage = new();
	private readonly GeneratePromptSettingUseCase sut;
	private readonly Mock<ITelegramMessageService> tgMessages = new();
	private readonly Guid userId = Guid.NewGuid();

	public GeneratePromptSettingUseCaseShould()
	{
		var identity = new Mock<IIdentityProvider>();
		identity.Setup(x => x.Current).Returns(new Identity(userId));

		storage.Setup(x => x.ExistScheduleAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		storage.Setup(x => x.GetOpenRouterAsync(scheduleId, It.IsAny<Guid?>(), userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new PromptOpenRouterCredentialsDto("openai/gpt-4o-mini", "enc-token"));
		storage.Setup(x => x.IsTelegramSessionAuthorizedAsync(sessionId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		crypto.Setup(x => x.Decrypt("secret", "enc-token")).Returns("plain-token");
		openRouter.Setup(x => x.SendMessageRawAsync(
				"plain-token",
				"openai/gpt-4o-mini",
				It.IsAny<List<ChatMessage>>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(CreateResponse(ValidJson));

		sut = new GeneratePromptSettingUseCase(
			storage.Object,
			tgMessages.Object,
			openRouter.Object,
			crypto.Object,
			new OpenRouterOptions { SecretKey = "secret" },
			identity.Object);
	}

	[Fact]
	public async Task GeneratePrompts_WhenSourceIsTopicOnly()
	{
		var command = new GeneratePromptSettingCommand(
			scheduleId, null, PromptGenerationSource.TopicOnly, "Котики и мемы", null, null, 20);

		var result = await sut.Handle(command, CancellationToken.None);

		result.Topic.ShouldBe("Канал про бэкенд");
		result.TextPrompt.ShouldBe("Пиши структурно");
		result.PhotoPrompt.ShouldBe("Подпись к фото");
		result.VideoPrompt.ShouldBe("Подпись к видео");
		result.AnalyzedMessagesCount.ShouldBe(0);
	}

	[Fact]
	public async Task NormalizeChannelLinkAndAnalyzeHistory_WhenSourceIsTelegramChannel()
	{
		var peer = TelegramPeer.Channel(123, 456);
		tgMessages.Setup(x => x.ResolveChannelAsync(sessionId, "my_channel", It.IsAny<CancellationToken>(), false))
			.ReturnsAsync(TelegramOperationResult<TelegramChatInfo>.Success(new TelegramChatInfo
			{
				Id = 123, AccessHash = 456, Title = "My Channel", Username = "my_channel", Peer = peer
			}));
		tgMessages.Setup(x => x.GetHistoryAsync(
				sessionId, peer, 20, 0, null, 0, It.IsAny<CancellationToken>(), false))
			.ReturnsAsync(TelegramOperationResult<TelegramHistoryPage>.Success(new TelegramHistoryPage
			{
				Messages =
				[
					new TelegramMessage { Id = 1, Date = DateTime.UtcNow, Text = "Достаточно длинный пост для анализа стиля канала" },
					new TelegramMessage { Id = 2, Date = DateTime.UtcNow, Text = "коротко" },
					new TelegramMessage { Id = 3, Date = DateTime.UtcNow, Text = "Ещё один интересный пост с фотографией", Media = new TelegramMessageMedia { Type = TelegramMediaType.Photo } }
				]
			}));

		var command = new GeneratePromptSettingCommand(
			scheduleId, null, PromptGenerationSource.TelegramChannel, null, "https://t.me/my_channel/123", sessionId, 10);

		var result = await sut.Handle(command, CancellationToken.None);

		result.AnalyzedMessagesCount.ShouldBe(2);
		tgMessages.Verify(x => x.ResolveChannelAsync(sessionId, "my_channel", It.IsAny<CancellationToken>(), false), Times.Once);
	}

	[Fact]
	public async Task AnalyzeRecentSchedulePosts_WhenSourceIsScheduleMessages()
	{
		storage.Setup(x => x.GetRecentSchedulePostsAsync(scheduleId, 15, It.IsAny<CancellationToken>()))
			.ReturnsAsync([
				new PromptSamplePost("Пост из очереди", true, false),
				new PromptSamplePost("Второй пост из очереди", false, true)
			]);

		var command = new GeneratePromptSettingCommand(
			scheduleId, null, PromptGenerationSource.ScheduleMessages, null, null, null, 15);

		var result = await sut.Handle(command, CancellationToken.None);

		result.AnalyzedMessagesCount.ShouldBe(2);
	}

	[Fact]
	public async Task ThrowScheduleNotFound_WhenScheduleNotOwned()
	{
		storage.Setup(x => x.ExistScheduleAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);
		var command = new GeneratePromptSettingCommand(
			scheduleId, null, PromptGenerationSource.TopicOnly, "Тема", null, null, 20);

		await Should.ThrowAsync<ScheduleNotFoundException>(() => sut.Handle(command, CancellationToken.None));
	}

	[Fact]
	public async Task ThrowOpenRouterNotFound_WhenModelNotConfigured()
	{
		storage.Setup(x => x.GetOpenRouterAsync(scheduleId, It.IsAny<Guid?>(), userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync((PromptOpenRouterCredentialsDto?)null);
		var command = new GeneratePromptSettingCommand(
			scheduleId, null, PromptGenerationSource.TopicOnly, "Тема", null, null, 20);

		await Should.ThrowAsync<OpenRouterSettingNotFoundException>(() => sut.Handle(command, CancellationToken.None));
	}

	[Fact]
	public async Task ThrowPromptGenerationException_WhenTelegramSessionUnauthorized()
	{
		storage.Setup(x => x.IsTelegramSessionAuthorizedAsync(sessionId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);
		var command = new GeneratePromptSettingCommand(
			scheduleId, null, PromptGenerationSource.TelegramChannel, null, "@test", sessionId, 10);

		await Should.ThrowAsync<PromptGenerationException>(() => sut.Handle(command, CancellationToken.None));
	}

	[Fact]
	public async Task ThrowPromptGenerationException_WhenChannelHasNoTextMessagesAndNoTopic()
	{
		var peer = TelegramPeer.Channel(1, 2);
		tgMessages.Setup(x => x.ResolveChannelAsync(sessionId, "empty_channel", It.IsAny<CancellationToken>(), false))
			.ReturnsAsync(TelegramOperationResult<TelegramChatInfo>.Success(new TelegramChatInfo
			{
				Id = 1, AccessHash = 2, Title = "Empty", Username = "empty_channel", Peer = peer
			}));
		tgMessages.Setup(x => x.GetHistoryAsync(
				sessionId, peer, 20, 0, null, 0, It.IsAny<CancellationToken>(), false))
			.ReturnsAsync(TelegramOperationResult<TelegramHistoryPage>.Success(new TelegramHistoryPage
			{
				Messages = []
			}));
		var command = new GeneratePromptSettingCommand(
			scheduleId, null, PromptGenerationSource.TelegramChannel, null, "@empty_channel", sessionId, 10);

		await Should.ThrowAsync<PromptGenerationException>(() => sut.Handle(command, CancellationToken.None));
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
