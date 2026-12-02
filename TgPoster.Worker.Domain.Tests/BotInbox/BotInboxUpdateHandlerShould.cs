using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.Services;
using Shouldly;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox;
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
	private readonly Mock<ITelegramBotClient> botClient = new();
	private readonly Mock<IBackgroundJobClient> jobs = new();
	private readonly PendingBotPostStore pendingStore;
	private readonly BotConversationStateStore stateStore;
	private readonly BotInboxUpdateHandler sut;

	private readonly List<SendMessageRequest> sentMessages = [];
	private readonly List<EditMessageTextRequest> editedMessages = [];
	private readonly List<AnswerCallbackQueryRequest> answeredCallbacks = [];

	private BotInboxSettingsDto currentSettings = BotInboxSettingsDto.Default;
	private Dictionary<DayOfWeek, List<TimeOnly>> scheduleTimes;
	private List<DateTimeOffset> occupiedTimes = [];

	public BotInboxUpdateHandlerShould()
	{
		bot = new BotPollingTarget(botId, "encrypted", OwnerChatId, "test_bot");
		var fakeTime = new FakeTimeProvider(FixedNow);
		var timePostingService = new TimePostingService();
		pendingStore = new PendingBotPostStore(fakeTime);
		stateStore = new BotConversationStateStore(fakeTime);

		scheduleTimes = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Monday] = [new TimeOnly(9, 0), new TimeOnly(12, 0), new TimeOnly(15, 0), new TimeOnly(18, 0)]
		};

		var schedules = new List<BotInboxScheduleItem>
		{
			new(scheduleAId, "Основной", "@main_channel"),
			new(scheduleBId, "Резервный", "@backup_channel")
		};

		storage.Setup(s => s.GetActiveSchedulesAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(schedules);
		storage.Setup(s => s.GetActiveScheduleAsync(botId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, CancellationToken _) => schedules.FirstOrDefault(x => x.Id == id));
		storage.Setup(s => s.GetSettingsAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => currentSettings);
		storage.Setup(s => s.SaveSettingsAsync(botId, It.IsAny<BotInboxSettingsDto>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, BotInboxSettingsDto dto, CancellationToken _) =>
			{
				currentSettings = dto;
				return dto;
			});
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

		botClient.Setup(c => c.SendRequest(It.IsAny<AnswerCallbackQueryRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<bool>, CancellationToken>((req, _) =>
				answeredCallbacks.Add((AnswerCallbackQueryRequest)req))
			.ReturnsAsync(true);

		var managementHandler = new BotScheduleManagementHandler(
			storage.Object,
			timePostingService,
			stateStore,
			fakeTime);

		sut = new BotInboxUpdateHandler(
			storage.Object,
			timePostingService,
			pendingStore,
			stateStore,
			managementHandler,
			jobs.Object,
			fakeTime,
			NullLogger<BotInboxUpdateHandler>.Instance);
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
				Data = "cfg:links"
			}
		};

		await sut.HandleUpdateAsync(botClient.Object, bot, foreignPrivate, CancellationToken.None);
		await sut.HandleUpdateAsync(botClient.Object, bot, groupChat, CancellationToken.None);
		await sut.HandleUpdateAsync(botClient.Object, bot, foreignCallback, CancellationToken.None);

		sentMessages.ShouldBeEmpty();
		editedMessages.ShouldBeEmpty();
		storage.Verify(s => s.CreateMessageAsync(
			It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task SendReplyKeyboardAndScheduleMenu_WhenStartCommandReceived()
	{
		var update = CreatePrivateTextUpdate("/start", 10);

		await sut.HandleUpdateAsync(botClient.Object, bot, update, CancellationToken.None);

		sentMessages.Count.ShouldBe(2);
		var replyMarkup = sentMessages[0].ReplyMarkup.ShouldBeOfType<ReplyKeyboardMarkup>();
		replyMarkup.ResizeKeyboard.ShouldBe(true);
		replyMarkup.Keyboard.SelectMany(r => r).Select(b => b.Text)
			.ShouldBe([
				BotInboxUpdateHandler.ScheduleButtonText,
				BotInboxUpdateHandler.ManageButtonText,
				BotInboxUpdateHandler.SettingsButtonText
			]);

		var inlineMarkup = sentMessages[1].ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>();
		inlineMarkup.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData)
			.ShouldContain($"sch:{scheduleAId:N}");
		inlineMarkup.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData)
			.ShouldContain("sch:ask");
	}

	[Fact]
	public async Task PersistActiveScheduleAndResetToAskMode_WhenScheduleCallbacksClicked()
	{
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate($"sch:{scheduleBId:N}"),
			CancellationToken.None);

		currentSettings.ActiveScheduleId.ShouldBe(scheduleBId);
		editedMessages.Count.ShouldBe(1);
		answeredCallbacks.Last().Text.ShouldBe("Активное расписание: Резервный");

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("sch:ask"), CancellationToken.None);

		currentSettings.ActiveScheduleId.ShouldBeNull();
		editedMessages.Count.ShouldBe(2);
		answeredCallbacks.Last().Text.ShouldBe("Включён выбор для каждого поста");
	}

	[Fact]
	public async Task ToggleAndResetSettingsWhileKeepingActiveSchedule_WhenSettingsCallbacksClicked()
	{
		currentSettings = currentSettings with { ActiveScheduleId = scheduleAId, TimeZoneOffsetMinutes = 180 };

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("cfg:links"), CancellationToken.None);
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("cfg:media"), CancellationToken.None);

		currentSettings.RemoveLinks.ShouldBeTrue();
		currentSettings.RemoveMedia.ShouldBeTrue();
		currentSettings.ActiveScheduleId.ShouldBe(scheduleAId);
		currentSettings.TimeZoneOffsetMinutes.ShouldBe(180);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("cfg:reset"), CancellationToken.None);

		currentSettings.RemoveLinks.ShouldBeFalse();
		currentSettings.RemoveMedia.ShouldBeFalse();
		currentSettings.ActiveScheduleId.ShouldBe(scheduleAId);
		currentSettings.TimeZoneOffsetMinutes.ShouldBe(180);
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
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken>(
				(_, text, time, _, _) =>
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
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()), Times.Never);
		var prompt = sentMessages.ShouldHaveSingleItem();
		prompt.ReplyParameters!.MessageId.ShouldBe(42);
		var keyboard = prompt.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>();
		var selectCallback = keyboard.InlineKeyboard.SelectMany(r => r)
			.Select(b => b.CallbackData!)
			.First(d => d.StartsWith("ps:") && d.EndsWith(scheduleAId.ToString("N")));

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(selectCallback), CancellationToken.None);

		savedText.ShouldBe("<b>Тестовый</b> пост");
		// 12:00 — ближайший свободный слот после 10:02 (15:00 уже занято)
		savedTime.ShouldBe(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
		var edit = editedMessages.ShouldHaveSingleItem();
		edit.Text.ShouldContain("Основной");
		edit.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData)
			.ShouldContain($"del:{createdId:N}");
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
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken>(
				(_, text, _, _, _) => savedText = text)
			.ReturnsAsync(createdId);

		var update = CreatePrivateTextUpdate("Новость https://t.me/source", 77);

		await sut.HandleUpdateAsync(botClient.Object, bot, update, CancellationToken.None);

		savedText.ShouldBe("Новость");
		var reply = sentMessages.ShouldHaveSingleItem();
		reply.Text.ShouldContain("Резервный");
		reply.Text.ShouldContain("без ссылок");
		reply.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData)
			.ShouldContain($"del:{createdId:N}");
	}

	[Fact]
	public async Task SaveAlbumWithPhotosAndVideoThumbnail_WhenMediaGroupHandled()
	{
		currentSettings = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleAId };
		IReadOnlyList<BotInboxMediaItem>? savedMedia = null;
		string? savedText = null;
		storage.Setup(s => s.CreateMessageAsync(
				scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken>(
				(_, text, _, media, _) =>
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
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()), Times.Never);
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
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()), Times.Never);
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
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()), Times.Never);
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
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken>(
				(_, _, time, _, _) => savedTime = time)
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
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken>(
				(_, _, time, _, _) => savedTime = time)
			.ReturnsAsync(Guid.NewGuid());

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Пост в дырку", 14),
			CancellationToken.None);

		savedTime.ShouldBe(firstMonday.AddDays(60 * 7));
	}

	[Fact]
	public async Task DeleteMessageOrAlert_WhenDeleteCallbackClicked()
	{
		var msgId = Guid.NewGuid();
		storage.Setup(s => s.DeletePendingMessageAsync(botId, msgId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate($"del:{msgId:N}"),
			CancellationToken.None);

		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("удалён из очереди");
		answeredCallbacks.Last().Text.ShouldBe("Пост удалён");

		storage.Setup(s => s.DeletePendingMessageAsync(botId, msgId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate($"del:{msgId:N}"),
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
			.First(d => d.StartsWith("pc:"));
		var pendingId = cancelData[3..];

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(cancelData), CancellationToken.None);

		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("отменено");
		pendingStore.TryTake(botId, pendingId, out _).ShouldBeFalse();
	}

	[Fact]
	public async Task DisplayPostTimeInBotTimeZoneAndShowPublishNowButton_WhenOffsetConfigured()
	{
		currentSettings = BotInboxSettingsDto.Default with
		{
			ActiveScheduleId = scheduleAId,
			TimeZoneOffsetMinutes = 180
		};
		var createdId = Guid.NewGuid();
		storage.Setup(s => s.CreateMessageAsync(
				scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(createdId);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Пост в UTC+3", 81),
			CancellationToken.None);

		var reply = sentMessages.ShouldHaveSingleItem();
		// Слот 12:00 UTC при смещении +180 мин должен показаться как 15:00 (UTC+3)
		reply.Text.ShouldContain("30.11.2026 15:00 (UTC+3)");
		var callbacks = reply.ReplyMarkup.ShouldBeOfType<InlineKeyboardMarkup>()
			.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
		callbacks.ShouldContain($"now:{createdId:N}");
		callbacks.ShouldContain($"del:{createdId:N}");
	}

	[Fact]
	public async Task EnqueueImmediateSendOrAlert_WhenPublishNowCallbackClicked()
	{
		var msgId = Guid.NewGuid();
		storage.Setup(s => s.PrepareMessageForImmediateSendAsync(
				botId, msgId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate($"now:{msgId:N}"),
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

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate($"now:{msgId:N}"),
			CancellationToken.None);

		answeredCallbacks.Last().ShowAlert.ShouldBe(true);
	}

	[Fact]
	public async Task SelectAndEnterCustomTimeZone_WhenTimeZoneCallbacksUsed()
	{
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("tz:180"), CancellationToken.None);

		currentSettings.TimeZoneOffsetMinutes.ShouldBe(180);
		answeredCallbacks.Last().Text.ShouldNotBeNull().ShouldContain("UTC+3");

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("tz:custom"), CancellationToken.None);
		stateStore.TryGet(botId, OwnerChatId, out var state).ShouldBeTrue();
		state!.Kind.ShouldBe(BotInputKind.TimeZoneOffset);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("+5", 82),
			CancellationToken.None);

		currentSettings.TimeZoneOffsetMinutes.ShouldBe(300);
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		sentMessages.Last().Text.ShouldContain("UTC+5");
	}

	[Fact]
	public async Task CancelAwaitingInput_WhenCancelCallbackOrCommandUsed()
	{
		stateStore.Set(botId, OwnerChatId, BotInputKind.TimeZoneOffset);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate("inp:cancel"), CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		editedMessages.ShouldHaveSingleItem().Text.ShouldContain("отменён");

		stateStore.Set(botId, OwnerChatId, BotInputKind.TimeZoneOffset);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("/cancel", 83),
			CancellationToken.None);

		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("отменён");
	}

	[Fact]
	public async Task ApplyTimeJitterAndLookBackOccupiedTimes_WhenSavingBotPost()
	{
		currentSettings = currentSettings with { ActiveScheduleId = scheduleAId };
		storage.Setup(s => s.GetActiveScheduleAsync(botId, scheduleAId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new BotInboxScheduleItem(scheduleAId, "Основной", "@main_channel", 15));

		DateTimeOffset? occupiedFrom = null;
		storage.Setup(s => s.GetOccupiedTimesAsync(scheduleAId, It.IsAny<DateTimeOffset>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, DateTimeOffset from, CancellationToken _) =>
			{
				occupiedFrom = from;
				return occupiedTimes;
			});

		DateTimeOffset? savedTime = null;
		storage.Setup(s => s.CreateMessageAsync(scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken>(
				(_, _, time, _, _) => savedTime = time)
			.ReturnsAsync(Guid.NewGuid());

		await sut.HandleUpdateAsync(botClient.Object, bot, CreatePrivateTextUpdate("Пост со сдвигом", 84),
			CancellationToken.None);

		occupiedFrom.ShouldBe(FixedNow.AddMinutes(-15));
		var baseSlot = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
		savedTime.ShouldNotBeNull();
		savedTime.Value.ShouldBeInRange(baseSlot.AddMinutes(-15), baseSlot.AddMinutes(15));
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
