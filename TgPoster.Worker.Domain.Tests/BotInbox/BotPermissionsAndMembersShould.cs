using Amazon.S3;
using Hangfire;
using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using BotRepostPoolAccess = Shared.Enums.BotRepostPoolAccess;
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

namespace TgPoster.Worker.Domain.Tests.BotInbox;

public sealed class BotPermissionsAndMembersShould
{
	private const long OwnerChatId = 777001;
	private const long MemberChatId = 888002;
	private static readonly DateTimeOffset FixedNow = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

	private readonly Guid botId = Guid.NewGuid();
	private readonly Guid scheduleAId = Guid.NewGuid();
	private readonly Guid scheduleBId = Guid.NewGuid();
	private readonly Guid memberId = Guid.NewGuid();
	private readonly BotPollingTarget bot;
	private readonly Mock<IBotInboxStorage> storage = new();
	private readonly Mock<ITelegramBotClient> botClient = new();
	private readonly Mock<IBackgroundJobClient> jobs = new();
	private readonly BotConversationStateStore stateStore;
	private readonly BotInboxUpdateHandler sut;

	private readonly List<SendMessageRequest> sentMessages = [];
	private readonly List<EditMessageTextRequest> editedMessages = [];
	private readonly List<AnswerCallbackQueryRequest> answeredCallbacks = [];

	private readonly Dictionary<long, BotInboxSettingsDto> settingsByChat = [];
	private readonly List<BotScheduleDetails> allSchedules;
	private BotChatAuthResult memberAuthResult = BotChatAuthResult.Unauthorized;

	public BotPermissionsAndMembersShould()
	{
		bot = new BotPollingTarget(botId, "encrypted", OwnerChatId, "WorkBot", "work_test_bot");
		var fakeTime = new FakeTimeProvider(FixedNow);
		var timePostingService = new TimePostingService();
		var pendingStore = new PendingBotPostStore(fakeTime);
		stateStore = new BotConversationStateStore(fakeTime);
		var feedStore = new BotFeedMessageStore(fakeTime);

		allSchedules =
		[
			new(scheduleAId, "Канал A", "@channel_a", true, null, false),
			new(scheduleBId, "Канал B", "@channel_b", true, null, false)
		];

		storage.Setup(s => s.GetAllBotSchedulesAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => [.. allSchedules]);
		storage.Setup(s => s.GetActiveSchedulesAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => allSchedules
				.Where(x => x.IsActive)
				.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName, x.TimeJitterMinutes, x.TimeZoneId))
				.ToList());
		storage.Setup(s => s.GetActiveScheduleAsync(botId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, CancellationToken _) => allSchedules
				.Where(x => x.Id == id && x.IsActive)
				.Select(x => new BotInboxScheduleItem(x.Id, x.Name, x.ChannelName, x.TimeJitterMinutes, x.TimeZoneId))
				.FirstOrDefault());
		storage.Setup(s => s.GetScheduleDetailsAsync(botId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, CancellationToken _) => allSchedules.FirstOrDefault(x => x.Id == id));
		storage.Setup(s => s.GetBotQueueStatsAsync(botId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new Dictionary<Guid, BotScheduleQueueStats>
			{
				[scheduleAId] = new(scheduleAId, 2, FixedNow.AddHours(1), FixedNow.AddHours(4), 0, 0),
				[scheduleBId] = new(scheduleBId, 5, FixedNow.AddHours(1), FixedNow.AddDays(1), 0, 0)
			});
		storage.Setup(s => s.GetScheduleQueueStatsAsync(botId, It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, DateTimeOffset _, CancellationToken _) =>
				new BotScheduleQueueStats(id, 2, FixedNow.AddHours(1), FixedNow.AddHours(4), 0, 0));
		storage.Setup(s => s.GetSettingsAsync(botId, It.IsAny<long>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, long chatId, CancellationToken _) =>
				settingsByChat.GetValueOrDefault(chatId, BotInboxSettingsDto.Default));
		storage.Setup(s => s.SaveSettingsAsync(botId, It.IsAny<long>(), It.IsAny<BotInboxSettingsDto>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, long chatId, BotInboxSettingsDto dto, CancellationToken _) =>
			{
				settingsByChat[chatId] = dto;
				return dto;
			});
		storage.Setup(s => s.GetScheduleTimeAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new Dictionary<DayOfWeek, List<TimeOnly>>
			{
				[DayOfWeek.Friday] = [new TimeOnly(12, 0), new TimeOnly(16, 0)],
				[DayOfWeek.Saturday] = [new TimeOnly(12, 0)]
			});
		storage.Setup(s => s.GetOccupiedTimesAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync([]);
		storage.Setup(s => s.GetBotRepostCampaignsAsync(botId, It.IsAny<CancellationToken>()))
			.ReturnsAsync([]);
		storage.Setup(s => s.ResolveChatActorAsync(
				botId, MemberChatId, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => memberAuthResult);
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

		botClient.Setup(c => c.SendRequest(It.IsAny<SendMessageRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => sentMessages.Add((SendMessageRequest)req))
			.ReturnsAsync((IRequest<Message> req, CancellationToken _) => new Message
			{
				Id = 500 + sentMessages.Count,
				Chat = new Chat { Id = ((SendMessageRequest)req).ChatId.Identifier ?? OwnerChatId, Type = ChatType.Private },
				Text = ((SendMessageRequest)req).Text
			});
		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageTextRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => editedMessages.Add((EditMessageTextRequest)req))
			.ReturnsAsync(new Message { Id = 501 });
		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageReplyMarkupRequest>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new Message { Id = 501 });
		botClient.Setup(c => c.SendRequest(It.IsAny<AnswerCallbackQueryRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<bool>, CancellationToken>((req, _) => answeredCallbacks.Add((AnswerCallbackQueryRequest)req))
			.ReturnsAsync(true);

		var ui = new BotUiClient(NullLogger<BotUiClient>.Instance);
		var homeModule = new HomeBotModule(storage.Object, ui, fakeTime);
		var repostPoolModule = new RepostPoolBotModule(
			storage.Object, stateStore, ui, new Mock<IAmazonS3>().Object,
			new S3Options { AccessKey = "t", SecretKey = "t", ServiceUrl = "http://127.0.0.1:9000", BucketName = "t" },
			NullLogger<RepostPoolBotModule>.Instance);
		var inboxModule = new InboxBotModule(
			storage.Object, timePostingService, pendingStore, ui, fakeTime, new Mock<IPublishEndpoint>().Object,
			repostPoolModule, NullLogger<InboxBotModule>.Instance);
		var postActionsModule = new PostActionsBotModule(
			storage.Object, pendingStore, inboxModule, jobs.Object, ui, fakeTime);
		var channelModule = new ChannelBotModule(storage.Object, ui, fakeTime);
		var gridModule = new ScheduleGridBotModule(storage.Object, stateStore, ui, fakeTime);
		var queueModule = new ScheduleQueueBotModule(storage.Object, timePostingService, ui, fakeTime);
		var signatureModule = new ScheduleSignatureBotModule(storage.Object, stateStore, ui);
		var reactionsModule = new ScheduleReactionsBotModule(storage.Object, ui);
		var postsModule = new QueuePostsBotModule(
			storage.Object, inboxModule, stateStore, feedStore, jobs.Object, ui, fakeTime);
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
			[homeModule, inboxModule, postActionsModule, channelModule, gridModule, queueModule, signatureModule, reactionsModule, postsModule, repostPoolModule, membersModule],
			[
				new DayTimesInputHandler(gridModule),
				new JitterInputHandler(gridModule),
				new TimeZoneInputHandler(gridModule),
				signatureModule,
				repostPoolModule,
				new PostTextInputHandler(postsModule),
				new PostTimeInputHandler(postsModule),
				new MemberInviteNameInputHandler(membersModule),
				new MemberTelegramIdInputHandler(membersModule),
				new MemberRenameInputHandler(membersModule)
			],
			[new PostMediaInputHandler(postsModule), repostPoolModule]);
	}

	[Fact]
	public async Task RedeemInviteAndNotifyOwner_WhenGuestStartsBotWithValidToken()
	{
		var actor = new BotActor(
			MemberChatId,
			false,
			memberId,
			BotRepostPoolAccess.None,
			new Dictionary<Guid, BotSchedulePermissions> { [scheduleAId] = BotSchedulePermissions.Viewer });

		storage.Setup(s => s.RedeemInviteAsync(
				botId, "tok123", MemberChatId, "anya", "Аня", FixedNow, It.IsAny<CancellationToken>()))
			.ReturnsAsync(BotInviteRedeemResult.Success(actor, "Аня редактор"));

		var update = new Update
		{
			Message = new Message
			{
				Id = 1,
				Chat = new Chat { Id = MemberChatId, Type = ChatType.Private },
				From = new User { Id = MemberChatId, FirstName = "Аня", Username = "anya" },
				Text = "/start inv_tok123"
			}
		};

		await sut.HandleUpdateAsync(botClient.Object, bot, update, CancellationToken.None);

		sentMessages.ShouldContain(m => m.ChatId.Identifier == MemberChatId && m.Text.Contains("Добро пожаловать"));
		sentMessages.ShouldContain(m => m.ChatId.Identifier == MemberChatId && m.Text.Contains("Канал A") && !m.Text.Contains("Канал B"));
		sentMessages.ShouldContain(m => m.ChatId.Identifier == OwnerChatId && m.Text.Contains("Аня редактор"));
	}

	[Fact]
	public async Task NotifySuspensionAndClearInputState_WhenMemberIsSuspended()
	{
		memberAuthResult = BotChatAuthResult.Suspended;
		stateStore.Set(botId, MemberChatId, QueuePostsBotModule.TextInputKey, scheduleAId);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate(MemberChatId, "/menu", 2), CancellationToken.None);
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(MemberChatId, BotNavigation.HomeOpen), CancellationToken.None);

		stateStore.TryGet(botId, MemberChatId, out _).ShouldBeFalse();
		sentMessages.ShouldHaveSingleItem().Text.ShouldContain("приостановлен");
		answeredCallbacks.ShouldHaveSingleItem().ShowAlert.ShouldBe(true);
	}

	[Fact]
	public async Task EnforceViewOnlyAndSingleScheduleIsolation_ForViewerMember()
	{
		SetMemberPermissions(new Dictionary<Guid, BotSchedulePermissions>
		{
			[scheduleAId] = BotSchedulePermissions.Viewer
		});

		// Попытка прислать пост без CanAddPosts отклоняется
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate(MemberChatId, "Новый пост", 10), CancellationToken.None);
		sentMessages.Last().Text.ShouldContain("нет прав на добавление постов");
		storage.Verify(s => s.CreateMessageAsync(
			It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
			It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);

		// Попытка открыть невыданное расписание B по прямому callback отклоняется
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(MemberChatId, BotNavigation.ChannelOpen(scheduleBId)), CancellationToken.None);
		answeredCallbacks.Last().ShowAlert.ShouldBe(true);
		answeredCallbacks.Last().Text!.ShouldContain("Нет доступа");

		// Просмотр сетки расписания A разрешён, но без кнопок редактирования, и попытка изменить дни отклоняется
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(MemberChatId, BotNavigation.GridOpen(scheduleAId)), CancellationToken.None);
		var gridButtons = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup);
		gridButtons.ShouldNotContain(b => b.Text.Contains("Настроить дни"));

		var editDaysCb = BotCallbackCodec.Build(BotNavigation.GridRoute, "days", BotCallbackCodec.EncodeGuid(scheduleAId));
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(MemberChatId, editDaysCb), CancellationToken.None);
		answeredCallbacks.Last().ShowAlert.ShouldBe(true);
		answeredCallbacks.Last().Text!.ShouldContain("Недостаточно прав");
	}

	[Fact]
	public async Task SavePostAsUnverifiedModerationAndHidePublishNow_WhenRequireModerationEnabled()
	{
		SetMemberPermissions(new Dictionary<Guid, BotSchedulePermissions>
		{
			[scheduleAId] = BotSchedulePermissions.Contributor
		});
		settingsByChat[MemberChatId] = BotInboxSettingsDto.Default with { ActiveScheduleId = scheduleAId };

		bool? savedVerified = null;
		var createdMsgId = Guid.NewGuid();
		storage.Setup(s => s.CreateMessageAsync(
				scheduleAId, It.IsAny<string?>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.Callback<Guid, string?, DateTimeOffset, IReadOnlyList<BotInboxMediaItem>, CancellationToken, bool>(
				(_, _, _, _, _, verified) => savedVerified = verified)
			.ReturnsAsync(createdMsgId);

		await sut.HandleUpdateAsync(botClient.Object, bot, CreateTextUpdate(MemberChatId, "Пост от автора", 20), CancellationToken.None);

		savedVerified.ShouldBe(false);
		var reply = sentMessages.Last();
		reply.Text.ShouldContain("на модерацию");
		var callbacks = AllButtons(reply.ReplyMarkup as InlineKeyboardMarkup).Select(b => b.CallbackData).ToList();
		callbacks.ShouldNotContain(d => d!.StartsWith("po:now:"));
		callbacks.ShouldNotContain(d => d!.StartsWith("po:del:"));
	}

	[Fact]
	public async Task AllowEditingTextButForbidEditingPostTimeAndScheduleGrid_WhenCustomFlagsSet()
	{
		var customPerms = new BotSchedulePermissions
		{
			CanEditPostContent = true,
			CanEditPostTime = false,
			CanManageScheduleGrid = false
		};
		SetMemberPermissions(new Dictionary<Guid, BotSchedulePermissions> { [scheduleAId] = customPerms });

		var msgId = Guid.NewGuid();
		storage.Setup(s => s.GetPostDetailsAsync(botId, msgId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new BotPostDetails(
				msgId, scheduleAId, "Канал A", "@channel_a", true, "Europe/Moscow", 0, null, false,
				FixedNow.AddHours(2), "Текст", BotPostState.Planned, null, []));

		// Открываем карточку поста: кнопка «Изменить текст» есть, «Изменить время» и «Удалить» скрыты
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(MemberChatId, BotNavigation.PostCard(msgId)), CancellationToken.None);
		var cardButtons = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup);
		cardButtons.ShouldContain(b => b.Text.Contains("Изменить текст"));
		cardButtons.ShouldNotContain(b => b.Text.Contains("Изменить время"));
		cardButtons.ShouldNotContain(b => b.Text.Contains("Удалить"));

		// Прямой callback на смену времени поста и пересчёт очереди отклоняются
		var editTimeCb = BotCallbackCodec.Build(BotNavigation.PostsRoute, "ed", BotCallbackCodec.EncodeGuid(msgId), "p", "0");
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(MemberChatId, editTimeCb), CancellationToken.None);
		answeredCallbacks.Last().ShowAlert.ShouldBe(true);
		answeredCallbacks.Last().Text!.ShouldContain("Недостаточно прав");

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(MemberChatId, BotNavigation.QueueRecalc(scheduleAId)), CancellationToken.None);
		answeredCallbacks.Last().ShowAlert.ShouldBe(true);
		answeredCallbacks.Last().Text!.ShouldContain("Недостаточно прав");
	}

	[Fact]
	public async Task AllowOwnerToManageMembersAndForbidMembersRouteForNonOwner()
	{
		SetMemberPermissions(new Dictionary<Guid, BotSchedulePermissions>
		{
			[scheduleAId] = BotSchedulePermissions.Manager
		});

		// Не-владелец не может открыть управление участниками
		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(MemberChatId, BotNavigation.MembersList()), CancellationToken.None);
		answeredCallbacks.Last().ShowAlert.ShouldBe(true);
		answeredCallbacks.Last().Text!.ShouldContain("только владельцу");

		// Владелец открывает экран настройки прав конкретного расписания участника и переключает флаг
		var msId = Guid.NewGuid();
		var currentView = new BotMemberScheduleView(msId, memberId, "Аня", scheduleAId, "Канал A", "@channel_a", BotSchedulePermissions.Viewer);
		BotSchedulePermissions? savedPerms = null;

		storage.Setup(s => s.GetBotMemberScheduleAsync(botId, msId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => savedPerms is null ? currentView : currentView with { Permissions = savedPerms });
		storage.Setup(s => s.UpdateBotMemberSchedulePermissionsAsync(botId, msId, It.IsAny<BotSchedulePermissions>(), It.IsAny<CancellationToken>()))
			.Callback<Guid, Guid, BotSchedulePermissions, CancellationToken>((_, _, p, _) => savedPerms = p)
			.ReturnsAsync(true);

		await sut.HandleUpdateAsync(botClient.Object, bot,
			CreateCallbackUpdate(OwnerChatId, BotNavigation.MemberScheduleEdit(msId)), CancellationToken.None);

		var permButtons = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup);
		permButtons.ShouldNotBeEmpty();
		foreach (var btn in permButtons)
		{
			System.Text.Encoding.UTF8.GetByteCount(btn.CallbackData!).ShouldBeLessThanOrEqualTo(BotCallbackCodec.MaxBytes);
		}

		// Кликаем по пресету Editor (индекс 3)
		var editorCb = BotCallbackCodec.Build(BotNavigation.MembersRoute, "mp", BotCallbackCodec.EncodeGuid(msId), "3");
		await sut.HandleUpdateAsync(botClient.Object, bot, CreateCallbackUpdate(OwnerChatId, editorCb), CancellationToken.None);

		savedPerms.ShouldBe(BotSchedulePermissions.Editor);
	}

	private void SetMemberPermissions(IReadOnlyDictionary<Guid, BotSchedulePermissions> map)
	{
		memberAuthResult = BotChatAuthResult.Active(
			new BotActor(MemberChatId, false, memberId, BotRepostPoolAccess.None, map));
	}

	private static Update CreateTextUpdate(long chatId, string text, int messageId) => new()
	{
		Message = new Message
		{
			Id = messageId,
			Chat = new Chat { Id = chatId, Type = ChatType.Private },
			From = new User { Id = chatId, FirstName = "User" },
			Text = text
		}
	};

	private static Update CreateCallbackUpdate(long chatId, string data) => new()
	{
		CallbackQuery = new CallbackQuery
		{
			Id = $"cb-{Guid.NewGuid():N}",
			From = new User { Id = chatId, FirstName = "User" },
			Message = new Message
			{
				Id = 900,
				Chat = new Chat { Id = chatId, Type = ChatType.Private }
			},
			Data = data
		}
	};

	private static List<InlineKeyboardButton> AllButtons(InlineKeyboardMarkup? markup) =>
		markup?.InlineKeyboard.SelectMany(r => r).ToList() ?? [];

	private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}
}
