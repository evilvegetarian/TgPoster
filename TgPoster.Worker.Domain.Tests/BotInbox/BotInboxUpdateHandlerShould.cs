using Amazon.S3;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Logging.Abstractions;
using MassTransit;
using Moq;
using RepostSourceMode = Shared.Enums.RepostSourceMode;
using Shared.Services;
using Shared.Telegram;
using Shouldly;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.ConfigModels;
using TgPoster.Worker.Domain.UseCases.BotInbox;
using TgPoster.Worker.Domain.UseCases.BotInbox.Modules;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;
using SenderWorker = TgPoster.Worker.Domain.UseCases.SenderMessageWorker.SenderMessageWorker;

namespace TgPoster.Worker.Domain.Tests.BotInbox;

public sealed class BotInboxUpdateHandlerShould
{
	private const long OwnerChatId = 777001;
	private static readonly DateTimeOffset FixedNow = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

	private readonly Guid botId = Guid.NewGuid();
	private readonly Guid scheduleAId = Guid.NewGuid();
	private readonly Guid scheduleBId = Guid.NewGuid();
	private readonly BotPollingTarget bot;
	private readonly Mock<IBotInboxStorage> storage = new();
	private readonly Mock<IPublishEndpoint> publisher = new();
	private readonly Mock<ITelegramBotClient> botClient = new();
	private readonly Mock<IBackgroundJobClient> jobs = new();
	private readonly PendingBotPostStore pendingStore;
	private readonly BotConversationStateStore stateStore;
	private readonly BotInboxUpdateHandler sut;

	private readonly List<SendMessageRequest> sentMessages = [];
	private readonly List<EditMessageTextRequest> editedMessages = [];
	private readonly List<EditMessageReplyMarkupRequest> clearedMarkups = [];
	private readonly List<AnswerCallbackQueryRequest> answeredCallbacks = [];

	private BotInboxSettingsDto currentSettings = BotInboxSettingsDto.Default;
	private List<BotScheduleDetails> allSchedules;
	private Dictionary<Guid, BotScheduleQueueStats> queueStats = [];
	private Dictionary<DayOfWeek, List<TimeOnly>> scheduleTimes;
	private List<DateTimeOffset> occupiedTimes = [];

	public BotInboxUpdateHandlerShould()
	{
		bot = new BotPollingTarget(botId, "encrypted", OwnerChatId, "test_bot");
		var fakeTime = new FakeTimeProvider(FixedNow);
		var timePostingService = new TimePostingService();
		pendingStore = new PendingBotPostStore(fakeTime);
		stateStore = new BotConversationStateStore(fakeTime);
		var feedStore = new BotFeedMessageStore(fakeTime);

		scheduleTimes = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Monday] = [new TimeOnly(9, 0), new TimeOnly(12, 0), new TimeOnly(15, 0), new TimeOnly(18, 0)]
		};

		allSchedules =
		[
			new(scheduleAId, "Основной", "@main_channel", true, null, false),
			new(scheduleBId, "Резервный", "@backup_channel", true, null, false)
		];

		queueStats = new Dictionary<Guid, BotScheduleQueueStats>
		{
			[scheduleAId] = new(scheduleAId, 4, FixedNow.AddHours(2), FixedNow.AddDays(2), 0, 0),
			[scheduleBId] = new(scheduleBId, 1, FixedNow.AddHours(5), FixedNow.AddHours(5), 1, 0)
		};

		storage.Setup(s => s.GetActiveSchedulesAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => allSchedules
				.Where(x => x.IsActive)
				.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName, x.TimeJitterMinutes, x.TimeZoneId))
				.ToList());
		storage.Setup(s => s.GetAllBotSchedulesAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => [.. allSchedules]);
		storage.Setup(s => s.GetBotRepostCampaignsAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync([]);
		storage.Setup(s => s.GetActiveScheduleAsync(botId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, CancellationToken _) => allSchedules
				.Where(x => x.Id == id && x.IsActive)
				.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName, x.TimeJitterMinutes, x.TimeZoneId))
				.FirstOrDefault());
		storage.Setup(s => s.GetScheduleDetailsAsync(botId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, CancellationToken _) => allSchedules.FirstOrDefault(x => x.Id == id));
		storage.Setup(s => s.GetBotQueueStatsAsync(botId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => queueStats);
		storage.Setup(s => s.GetScheduleQueueStatsAsync(botId, It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, DateTimeOffset _, CancellationToken _) =>
				queueStats.GetValueOrDefault(id, BotScheduleQueueStats.Empty(id)));
		storage.Setup(s => s.GetSettingsAsync(botId, It.IsAny<long>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => currentSettings);
		storage.Setup(s => s.SaveSettingsAsync(botId, It.IsAny<long>(), It.IsAny<BotInboxSettingsDto>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, long _, BotInboxSettingsDto dto, CancellationToken _) =>
			{
				currentSettings = dto;
				return dto;
			});
		storage.Setup(s => s.ResolveChatActorAsync(
				botId, It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(BotChatAuthResult.Unauthorized);
		storage.Setup(s => s.GetScheduleTimeAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => scheduleTimes);
		storage.Setup(s => s.GetOccupiedTimesAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => occupiedTimes);

		SetupExecuteInLock();

		botClient.Setup(c => c.SendRequest(It.IsAny<SendMessageRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => sentMessages.Add((SendMessageRequest)req))
			.ReturnsAsync((IRequest<Message> req, CancellationToken _) => new Message
			{
				Id = 500 + sentMessages.Count,
				Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
				Text = ((SendMessageRequest)req).Text
			});

		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageTextRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => editedMessages.Add((EditMessageTextRequest)req))
			.ReturnsAsync(new Message { Id = 501 });

		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageReplyMarkupRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => clearedMarkups.Add((EditMessageReplyMarkupRequest)req))
			.ReturnsAsync(new Message { Id = 501 });

		botClient.Setup(c => c.SendRequest(It.IsAny<AnswerCallbackQueryRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<bool>, CancellationToken>((req, _) =>
				answeredCallbacks.Add((AnswerCallbackQueryRequest)req))
			.ReturnsAsync(true);

		var ui = new BotUiClient(NullLogger<BotUiClient>.Instance);
		var homeModule = new HomeBotModule(storage.Object, ui, fakeTime);
		var repostPoolModule = new RepostPoolBotModule(
			storage.Object,
			stateStore,
			ui,
			new Mock<IAmazonS3>().Object,
			new S3Options { AccessKey = "test", SecretKey = "test", ServiceUrl = "http://127.0.0.1:9000", BucketName = "test" },
			NullLogger<RepostPoolBotModule>.Instance);
		var inboxModule = new InboxBotModule(
			storage.Object, timePostingService, pendingStore, ui, fakeTime, publisher.Object,
			repostPoolModule,
			NullLogger<InboxBotModule>.Instance);
		var postActionsModule = new PostActionsBotModule(
			storage.Object, pendingStore, inboxModule, jobs.Object, ui, fakeTime);
		var channelModule = new ChannelBotModule(storage.Object, ui, fakeTime);
		var gridModule = new ScheduleGridBotModule(storage.Object, stateStore, ui, fakeTime);
		var queueModule = new ScheduleQueueBotModule(storage.Object, timePostingService, ui, fakeTime);
		var signatureModule = new ScheduleSignatureBotModule(storage.Object, stateStore, ui);
		var membersModule = new BotMembersModule(storage.Object, stateStore, feedStore, pendingStore, ui, fakeTime);

		sut = new BotInboxUpdateHandler(
			storage.Object,
			stateStore,
			feedStore,
			pendingStore,
			ui,
			homeModule,
			channelModule,
			repostPoolModule,
			inboxModule,
			membersModule,
			fakeTime,
			[homeModule, inboxModule, postActionsModule, channelModule, gridModule, queueModule, signatureModule, repostPoolModule, membersModule],
			[
				new DayTimesInputHandler(gridModule),
				new JitterInputHandler(gridModule),
				new TimeZoneInputHandler(gridModule),
				signatureModule,
				repostPoolModule,
				new MemberInviteNameInputHandler(membersModule),
				new MemberTelegramIdInputHandler(membersModule),
				new MemberRenameInputHandler(membersModule)
			],
			[repostPoolModule]);
	}

	[Fact]
	public async Task IgnoreUpdates_WhenChatIsNotPrivateOwner()
	{
		var foreignPrivate = new Update
		{
			Message = new Message
			{
				Id = 1,
				Chat = new Chat { Id = OwnerChatId + 1, Type = ChatType.Private },
				Text = "чужое сообщение"
			}
		};
		var groupChat = new Update
		{
			Message = new Message
			{
				Id = 2,
				Chat = new Chat { Id = OwnerChatId, Type = ChatType.Group },
				Text = "группа"
			}
		};
		var foreignCallback = new Update
		{
			CallbackQuery = new CallbackQuery
			{
				Id = "cb-1",
				From = new User { Id = 1, FirstName = "Stranger" },
				Message = new Message
				{
					Id = 3,
					Chat = new Chat { Id = OwnerChatId + 1, Type = ChatType.Private }
				},
				Data = "in:tgl:links"
			}
		};

		await sut.HandleUpdateAsync(botClient.Object, bot, foreignPrivate, CancellationToken.None);
		await sut.HandleUpdateAsync(botClient.Object, bot, groupChat, CancellationToken.None);
		await sut.HandleUpdateAsync(botClient.Object, bot, foreignCallback, CancellationToken.None);

		sentMessages.ShouldBeEmpty();
		editedMessages.ShouldBeEmpty();
		storage.Verify(s => s.CreateMessageAsync(
			It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
	}

	[Fact]
	public async Task SendCompactReplyKeyboardAndHomeSummary_WhenStartCommandReceived()
	{
		var update = CreatePrivateTextUpdate("/start", 10);

		await sut.HandleUpdateAsync(botClient.Object, bot, update, CancellationToken.None);

		sentMessages.Count.ShouldBe(2);
		var replyMarkup = sentMessages[0].ReplyMarkup.ShouldBeOfType<ReplyKeyboardMarkup>();
		replyMarkup.ResizeKeyboard.ShouldBe(true);
		replyMarkup.IsPersistent.ShouldBe(true);
		replyMarkup.Keyboard.SelectMany(r => r).Select(b => b.Text)
			.ShouldBe([
				BotNavigation.HomeButtonText,
				BotNavigation.ChannelsButtonText,
				BotNavigation.RepostPoolButtonText,
				BotNavigation.InboxButtonText
			]);

		var homeMessage = sentMessages[1];
		homeMessage.ParseMode.ShouldBe(ParseMode.Html);
		homeMessage.Text.ShouldContain("<b>test_bot</b>");
		homeMessage.Text.ShouldContain("Основной");
		homeMessage.Text.ShouldContain("4 в очереди");
		homeMessage.Text.ShouldContain("⚠️ 1 ош.");

		var inlineCallbacks = homeMessage.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
		inlineCallbacks.ShouldContain(BotNavigation.ChannelsList());
		inlineCallbacks.ShouldContain(BotNavigation.InboxOpen);
		inlineCallbacks.ShouldContain(BotNavigation.HomeRefresh);
	}

	[Fact]
	public async Task PersistActiveScheduleAndResetToAskMode_WhenInboxTargetCallbacksClicked()
	{
		var selectB = BotCallbackCodec.Build(BotNavigation.InboxRoute, "set", BotCallbackCodec.EncodeGuid(scheduleBId));
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(selectB), CancellationToken.None);

		currentSettings.ActiveScheduleId.ShouldBe(scheduleBId);
		editedMessages.Count.ShouldBe(1);
		answeredCallbacks.Last().Text.ShouldBe("Активный канал: Резервный");

		var askMode = BotCallbackCodec.Build(BotNavigation.InboxRoute, "ask");
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(askMode), CancellationToken.None);

		currentSettings.ActiveScheduleId.ShouldBeNull();
		editedMessages.Count.ShouldBe(2);
		answeredCallbacks.Last().Text.ShouldBe("Включён выбор для каждого поста");
	}

	[Fact]
	public async Task ToggleAndResetFiltersWhileKeepingActiveSchedule_WhenFilterCallbacksClicked()
	{
		currentSettings = currentSettings with { ActiveScheduleId = scheduleAId };

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("in:tgl:links"), CancellationToken.None);
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("in:tgl:media"), CancellationToken.None);

		currentSettings.RemoveLinks.ShouldBeTrue();
		currentSettings.RemoveMedia.ShouldBeTrue();
		currentSettings.ActiveScheduleId.ShouldBe(scheduleAId);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("in:rst"), CancellationToken.None);

		currentSettings.RemoveLinks.ShouldBeFalse();
		currentSettings.RemoveMedia.ShouldBeFalse();
		currentSettings.ActiveScheduleId.ShouldBe(scheduleAId);
	}

	[Fact]
	public async Task AskScheduleAndSaveIntoNearestFreeSlot_WhenNoActiveScheduleSelected()
	{
		occupiedTimes = [new DateTimeOffset(2026, 11, 30, 15, 0, 0, TimeSpan.Zero)];
		var createdId = Guid.NewGuid();
		DateTimeOffset? savedTime = null;
		string? savedText = null;
		storage.Setup(s => s.CreateMessageAsync(
				scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken, bool>(
				(_, text, time, _, _, _) =>
				{
					savedText = text;
					savedTime = time;
				})
			.ReturnsAsync(createdId);

		var postUpdate = CreatePrivateTextUpdate("Тестовый пост", 42, [
			new MessageEntity { Type = MessageEntityType.Bold, Offset = 0, Length = 8 }
		]);

		await sut.HandleUpdateAsync(botClient.Object, bot, postUpdate, CancellationToken.None);

		storage.Verify(s => s.CreateMessageAsync(
			It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
		var prompt = sentMessages.ShouldHaveSingleItem();
		prompt.ReplyParameters!.MessageId.ShouldBe(42);
		var keyboard = prompt.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>();
		var encodedA = BotCallbackCodec.EncodeGuid(scheduleAId);
		var selectCallback = keyboard.InlineKeyboard.SelectMany(r => r)
			.Select(b => b.CallbackData!)
			.First(d => d.StartsWith("po:sel:") && d.EndsWith(encodedA));

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(selectCallback), CancellationToken.None);

		savedText.ShouldBe("<b>Тестовый</b> пост");
		// 12:00 — ближайший свободный слот после 10:02 (15:00 уже занято)
		savedTime.ShouldBe(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
		var edit = editedMessages.ShouldHaveSingleItem();
		edit.Text.ShouldContain("Основной");
		var expectedDelete = BotCallbackCodec.Build("po", "del", BotCallbackCodec.EncodeGuid(createdId));
		edit.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData)
			.ShouldContain(expectedDelete);
	}

	[Fact]
	public async Task QueueTranslation_WhenBotPostUsesTranslationSchedule()
	{
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleBId };
		var id = Guid.NewGuid();
		storage.Setup(s => s.CreateMessageAsync(scheduleBId, "Hello", It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>())).ReturnsAsync(id);
		storage.Setup(s => s.NeedsTranslationAsync(botId, id, It.IsAny<CancellationToken>())).ReturnsAsync(true);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Hello", 77), CancellationToken.None);

		publisher.Verify(x => x.Publish(It.Is<TranslateMessageContract>(m => m.MessageId == id),
			It.IsAny<CancellationToken>()), Times.Once);
		publisher.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task SaveImmediatelyWithFilters_WhenActiveScheduleSelected()
	{
		currentSettings = BotInboxSettingsDto.Default with
		{
			ActiveScheduleId = scheduleBId,
			RemoveLinks = true
		};
		var createdId = Guid.NewGuid();
		string? savedText = null;
		storage.Setup(s => s.CreateMessageAsync(
				scheduleBId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken, bool>(
				(_, text, _, _, _, _) => savedText = text)
			.ReturnsAsync(createdId);

		var update = CreatePrivateTextUpdate("Новость https://t.me/source", 77);

		await sut.HandleUpdateAsync(botClient.Object, bot, update, CancellationToken.None);

		savedText.ShouldBe("Новость");
		var reply = sentMessages.ShouldHaveSingleItem();
		reply.ParseMode.ShouldBe(ParseMode.Html);
		reply.Text.ShouldContain("Резервный");
		reply.Text.ShouldContain("без ссылок");
		var expectedDelete = BotCallbackCodec.Build("po", "del", BotCallbackCodec.EncodeGuid(createdId));
		reply.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData)
			.ShouldContain(expectedDelete);
	}

	[Fact]
	public async Task SaveAlbumWithPhotosAndVideoThumbnail_WhenMediaGroupHandled()
	{
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleAId };
		IReadOnlyList<BotInboxMediaItem>? savedMedia = null;
		string? savedText = null;
		storage.Setup(s => s.CreateMessageAsync(
				scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken, bool>(
				(_, text, _, media, _, _) =>
				{
					savedText = text;
					savedMedia = media;
				})
			.ReturnsAsync(Guid.NewGuid());

		List<Message> album =
		[
			new()
			{
				Id = 102,
				Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
				Video = new Video
				{
					FileId = "video-1",
					MimeType = "video/mp4",
					Duration = 45,
					Thumbnail = new PhotoSize { FileId = "thumb-1", Width = 320, Height = 180 }
				}
			},
			new()
			{
				Id = 101,
				Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
				Caption = "Подпись альбома",
				Photo =
				[
					new PhotoSize { FileId = "photo-small", FileSize = 100 },
					new PhotoSize { FileId = "photo-big", FileSize = 5000 }
				]
			}
		];

		await sut.HandlePostGroupAsync(botClient.Object, bot, album, CancellationToken.None);

		savedText.ShouldBe("Подпись альбома");
		savedMedia.ShouldNotBeNull();
		savedMedia.Count.ShouldBe(2);
		savedMedia[0].TgFileId.ShouldBe("photo-big");
		savedMedia[0].IsVideo.ShouldBeFalse();
		savedMedia[1].TgFileId.ShouldBe("video-1");
		savedMedia[1].IsVideo.ShouldBeTrue();
		savedMedia[1].Duration.ShouldBe(TimeSpan.FromSeconds(45));
		savedMedia[1].ThumbnailTgFileId.ShouldBe("thumb-1");
	}

	[Fact]
	public async Task NotSavePostAndWarn_WhenRemoveMediaLeavesEmptyPost()
	{
		currentSettings = BotInboxSettingsDto.Default with
		{
			ActiveScheduleId = scheduleAId,
			RemoveMedia = true
		};

		var photoOnly = new Update
		{
			Message = new Message
			{
				Id = 55,
				Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
				Photo = [new PhotoSize { FileId = "photo-1", FileSize = 1000 }]
			}
		};

		await sut.HandleUpdateAsync(botClient.Object, bot, photoOnly, CancellationToken.None);

		storage.Verify(s => s.CreateMessageAsync(
			It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("не осталось ни текста, ни медиа");
	}

	[Fact]
	public async Task Warn_WhenScheduleHasNoConfiguredTimeSlots()
	{
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleAId };
		scheduleTimes = [];

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Пост", 11),
			CancellationToken.None);

		storage.Verify(s => s.CreateMessageAsync(
			It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("не настроены дни и время публикаций");
	}

	[Fact]
	public async Task WarnAboutUnconfiguredSchedule_WhenAllDaysHaveEmptyTimeLists()
	{
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleAId };
		scheduleTimes = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Monday] = [],
			[DayOfWeek.Tuesday] = []
		};

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Пост", 12),
			CancellationToken.None);

		storage.Verify(s => s.CreateMessageAsync(
			It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("не настроены дни и время публикаций");
	}

	[Fact]
	public async Task SaveIntoNearestFreeSlotBeyond400Days_WhenFirst400DaysAreFullyOccupied()
	{
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleAId };
		scheduleTimes = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Monday] = [new TimeOnly(12, 0)]
		};

		var firstMonday = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
		occupiedTimes = Enumerable.Range(0, 60)
			.Select(week => firstMonday.AddDays(week * 7))
			.ToList();

		DateTimeOffset? savedTime = null;
		storage.Setup(s => s.CreateMessageAsync(
				scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken, bool>(
				(_, _, time, _, _, _) => savedTime = time)
			.ReturnsAsync(Guid.NewGuid());

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Дальний пост", 13),
			CancellationToken.None);

		savedTime.ShouldBe(firstMonday.AddDays(60 * 7));
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("✅ Пост добавлен");
	}

	[Fact]
	public async Task SaveIntoGapBeyond400Days_WhenFirst400DaysAreOccupiedAndGapExistsAfter()
	{
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleAId };
		scheduleTimes = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Monday] = [new TimeOnly(12, 0)]
		};

		var firstMonday = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
		occupiedTimes = Enumerable.Range(0, 66)
			.Where(week => week != 60)
			.Select(week => firstMonday.AddDays(week * 7))
			.ToList();

		DateTimeOffset? savedTime = null;
		storage.Setup(s => s.CreateMessageAsync(
				scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken, bool>(
				(_, _, time, _, _, _) => savedTime = time)
			.ReturnsAsync(Guid.NewGuid());

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Пост в дырку", 14),
			CancellationToken.None);

		savedTime.ShouldBe(firstMonday.AddDays(60 * 7));
	}

	[Fact]
	public async Task DeleteMessageOrAlert_WhenDeleteCallbackClicked()
	{
		var msgId = Guid.NewGuid();
		var deleteCallback = BotCallbackCodec.Build("po", "del", BotCallbackCodec.EncodeGuid(msgId));
		storage.Setup(s => s.DeletePendingMessageAsync(botId, msgId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(deleteCallback),
			CancellationToken.None);

		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("удалён из очереди");
		answeredCallbacks.Last().Text.ShouldBe("Пост удалён");

		storage.Setup(s => s.DeletePendingMessageAsync(botId, msgId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(deleteCallback),
			CancellationToken.None);

		answeredCallbacks.Last().ShowAlert.ShouldBe(true);
	}

	[Fact]
	public async Task CancelPendingPost_WhenCancelCallbackClicked()
	{
		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Черновик", 20),
			CancellationToken.None);

		var keyboard = sentMessages.ShouldHaveSingleItem().ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>();
		var cancelData = keyboard.InlineKeyboard.SelectMany(r => r)
			.Select(b => b.CallbackData!)
			.First(d => d.StartsWith("po:can:"));
		var pendingId = cancelData["po:can:".Length..];

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(cancelData), CancellationToken.None);

		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("отменено");
		pendingStore.TryTake(botId, OwnerChatId, pendingId, out _).ShouldBeFalse();
	}

	[Fact]
	public async Task DisplayPostTimeInScheduleTimeZoneAndShowPublishNowButton_WhenScheduleHasTimeZone()
	{
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleAId };
		allSchedules[0] = allSchedules[0] with { TimeZoneId = "Asia/Yekaterinburg" };

		var createdId = Guid.NewGuid();
		storage.Setup(s => s.CreateMessageAsync(
				scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.ReturnsAsync(createdId);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Пост в Asia/Yekaterinburg", 81),
			CancellationToken.None);

		var reply = sentMessages.ShouldHaveSingleItem();
		// Слот 12:00 UTC в поясе Asia/Yekaterinburg (UTC+5) должен показаться как 17:00 (UTC+5)
		reply.Text.ShouldContain("30.11.2026 17:00 (UTC+5)");
		var callbacks = reply.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
		var encodedCreated = BotCallbackCodec.EncodeGuid(createdId);
		callbacks.ShouldContain(BotCallbackCodec.Build("po", "now", encodedCreated));
		callbacks.ShouldContain(BotCallbackCodec.Build("po", "del", encodedCreated));
	}

	[Fact]
	public async Task EnqueueImmediateSendOrAlert_WhenPublishNowCallbackClicked()
	{
		var msgId = Guid.NewGuid();
		var nowCallback = BotCallbackCodec.Build("po", "now", BotCallbackCodec.EncodeGuid(msgId));
		storage.Setup(s => s.PrepareMessageForImmediateSendAsync(
				botId, msgId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(nowCallback),
			CancellationToken.None);

		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("отправляется");
		jobs.Verify(j => j.Create(
			It.Is<Job>(job => job.Type == typeof(SenderWorker)
			                  && job.Method.Name == nameof(SenderWorker.SendMessageAsync)
			                  && Equals(job.Args[0], msgId)),
			It.IsAny<EnqueuedState>()), Times.Once);

		storage.Setup(s => s.PrepareMessageForImmediateSendAsync(
				botId, msgId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(nowCallback),
			CancellationToken.None);

		answeredCallbacks.Last().ShowAlert.ShouldBe(true);
	}

	[Fact]
	public async Task CancelAwaitingInputAndClearPromptMarkup_WhenCancelCallbackOrCommandUsed()
	{
		var returnData = BotNavigation.GridOpen(scheduleAId);
		stateStore.Set(botId, OwnerChatId, ScheduleGridBotModule.TimeZoneInputKey, scheduleAId, 444, returnData);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(BotCallbackCodec.CancelInput),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		var edited = editedMessages.ShouldHaveSingleItem();
		edited.Text.ShouldContain("отменён");
		edited.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData)
			.ShouldContain(returnData);

		stateStore.Set(botId, OwnerChatId, ScheduleGridBotModule.TimeZoneInputKey, scheduleAId, 445, returnData);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("/cancel", 83),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		clearedMarkups.ShouldContain(m => m.MessageId == 445);
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("отменён");
	}

	[Fact]
	public async Task ClearStaleInputState_WhenUserClicksNavigationCallback()
	{
		stateStore.Set(botId, OwnerChatId, ScheduleGridBotModule.TimeZoneInputKey, scheduleAId, 450,
			BotNavigation.GridOpen(scheduleAId));

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(BotNavigation.HomeOpen),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		clearedMarkups.ShouldContain(m => m.MessageId == 450);
		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("test_bot");
	}

	[Fact]
	public async Task EscapeHtmlCharactersInBotAndScheduleNames()
	{
		var xssBot = new BotPollingTarget(botId, "encrypted", OwnerChatId, "Bot <Test> & Co");
		allSchedules[0] = allSchedules[0] with { Name = "Канал <1> & 2", ChannelName = "@ch<x>" };
		currentSettings = currentSettings with { ActiveScheduleId = scheduleAId };

		await sut.HandleUpdateAsync(botClient.Object, xssBot, CreatePrivateTextUpdate("/menu", 90),
			CancellationToken.None);

		var msg = sentMessages.ShouldHaveSingleItem();
		msg.Text.ShouldContain("Bot &lt;Test&gt; &amp; Co");
		msg.Text.ShouldContain("Канал &lt;1&gt; &amp; 2");
		msg.Text.ShouldContain("@ch&lt;x&gt;");
	}

	[Fact]
	public async Task SaveIncomingPostToRepostPool_WhenActiveRepostCampaignSelected()
	{
		var campaignId = Guid.NewGuid();
		var createdPromoId = Guid.NewGuid();
		currentSettings = BotInboxSettingsDto.Default with { ActiveRepostSettingsId = campaignId };

		var campaign = new BotRepostCampaignItem(
			campaignId,
			"Посев в чатах",
			null,
			RepostSourceMode.MediaPoolOnly,
			true,
			3,
			3,
			1,
			1);
		storage.Setup(s => s.GetBotRepostCampaignsAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync([campaign]);
		storage.Setup(s => s.GetBotRepostCampaignAsync(botId, campaignId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(campaign);
		storage.Setup(s => s.CreateBotPromoItemAsync(
				botId,
				campaignId,
				It.Is<string[]>(c => c.Length == 1 && c[0] == "Креатив для пула"),
				It.Is<IReadOnlyList<BotSavePromoFileInput>>(f => f.Count == 0),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(createdPromoId);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Креатив для пула", 95),
			CancellationToken.None);

		storage.Verify(s => s.CreateMessageAsync(
			It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
		storage.Verify(s => s.CreateBotPromoItemAsync(
			botId,
			campaignId,
			It.Is<string[]>(c => c.Length == 1 && c[0] == "Креатив для пула"),
			It.Is<IReadOnlyList<BotSavePromoFileInput>>(f => f.Count == 0),
			It.IsAny<CancellationToken>()), Times.Once);
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("Посев в чатах");
	}

	private void SetupExecuteInLock()
	{
		storage.Setup(s => s.ExecuteInScheduleLockAsync(
				It.IsAny<Guid>(),
				It.IsAny<Func<CancellationToken, Task<It.IsAnyType>>>(),
				It.IsAny<CancellationToken>()))
			.Returns(new InvocationFunc(invocation =>
			{
				var func = invocation.Arguments[1];
				var ct = (CancellationToken)invocation.Arguments[2];
				return ((dynamic)func)(ct);
			}));
	}

	private static Update CreatePrivateTextUpdate(
		string text,
		int messageId,
		MessageEntity[]? entities = null
	) => new()
	{
		Message = new Message
		{
			Id = messageId,
			Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
			Text = text,
			Entities = entities
		}
	};

	private static Update CreateCallbackUpdate(string data) => new()
	{
		CallbackQuery = new CallbackQuery
		{
			Id = $"cb-{Guid.NewGuid():N}",
			From = new User { Id = OwnerChatId, FirstName = "Owner" },
			Message = new Message
			{
				Id = 900,
				Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private }
			},
			Data = data
		}
	};

	private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}
}
