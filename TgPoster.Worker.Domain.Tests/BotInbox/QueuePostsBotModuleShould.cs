using Amazon.S3;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Logging.Abstractions;
using MassTransit;
using Moq;
using Shared.Services;
using Shouldly;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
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

public sealed class QueuePostsBotModuleShould
{
	private const long OwnerChatId = 999001;
	private static readonly DateTimeOffset FixedNow = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

	private readonly Guid botId = Guid.NewGuid();
	private readonly Guid scheduleId = Guid.NewGuid();
	private readonly BotPollingTarget bot;
	private readonly Mock<IBotInboxStorage> storage = new();
	private readonly Mock<ITelegramBotClient> botClient = new();
	private readonly Mock<IBackgroundJobClient> jobs = new();
	private readonly BotConversationStateStore stateStore;
	private readonly BotInboxUpdateHandler sut;

	private readonly List<SendMessageRequest> sentMessages = [];
	private readonly List<EditMessageTextRequest> editedMessages = [];
	private readonly List<EditMessageReplyMarkupRequest> clearedMarkups = [];
	private readonly List<AnswerCallbackQueryRequest> answeredCallbacks = [];
	private readonly List<SendPhotoRequest> sentPhotos = [];
	private readonly List<SendVideoRequest> sentVideos = [];
	private readonly List<SendMediaGroupRequest> sentMediaGroups = [];
	private readonly List<DeleteMessageRequest> deletedMessages = [];

	private BotScheduleDetails scheduleDetails;
	private BotScheduleQueueStats queueStats;
	private Dictionary<DayOfWeek, List<TimeOnly>> scheduleTimes;
	private List<DateTimeOffset> occupiedTimes = [];
	private readonly List<StoredPost> posts = [];

	public QueuePostsBotModuleShould()
	{
		bot = new BotPollingTarget(botId, "encrypted", OwnerChatId, "queue_posts_bot");
		scheduleDetails = new BotScheduleDetails(
			scheduleId,
			"Основной",
			"@main_ch",
			true,
			"<b>Подпись</b>",
			true,
			0,
			"Europe/Moscow");
		queueStats = new BotScheduleQueueStats(scheduleId, 2, FixedNow.AddHours(2), FixedNow.AddDays(1), 1, 1);
		scheduleTimes = new Dictionary<DayOfWeek, List<TimeOnly>>
		{
			[DayOfWeek.Sunday] = [new TimeOnly(15, 0), new TimeOnly(18, 0)],
			[DayOfWeek.Monday] = [new TimeOnly(10, 0), new TimeOnly(14, 0)]
		};

		var fakeTime = new FakeTimeProvider(FixedNow);
		var timePostingService = new TimePostingService();
		var pendingStore = new PendingBotPostStore(fakeTime);
		stateStore = new BotConversationStateStore(fakeTime);
		var feedStore = new BotFeedMessageStore(fakeTime);

		SetupStorage();
		SetupBotClient();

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
			storage.Object, timePostingService, pendingStore, ui, fakeTime, new Mock<IPublishEndpoint>().Object,
			repostPoolModule,
			NullLogger<InboxBotModule>.Instance);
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
			[
				homeModule,
				inboxModule,
				postActionsModule,
				channelModule,
				gridModule,
				queueModule,
				signatureModule,
				reactionsModule,
				postsModule,
				repostPoolModule,
				membersModule
			],
			[
				new DayTimesInputHandler(gridModule),
				new JitterInputHandler(gridModule),
				new TimeZoneInputHandler(gridModule),
				signatureModule,
				new PostTextInputHandler(postsModule),
				new PostTimeInputHandler(postsModule),
				repostPoolModule,
				new MemberInviteNameInputHandler(membersModule),
				new MemberTelegramIdInputHandler(membersModule),
				new MemberRenameInputHandler(membersModule)
			],
			[
				new PostMediaInputHandler(postsModule),
				repostPoolModule
			]);
	}

	[Fact]
	public async Task OpenQueuePostsList_SwitchTabsAndPaginate()
	{
		for (var i = 1; i <= 7; i++)
		{
			posts.Add(new StoredPost(
				Guid.NewGuid(),
				FixedNow.AddHours(i),
				$"Пост #{i}",
				BotPostState.Planned,
				null,
				[]));
		}

		posts.Add(new StoredPost(
			Guid.NewGuid(),
			FixedNow.AddHours(10),
			"Пост на модерации",
			BotPostState.AwaitingApproval,
			null,
			[]));
		posts.Add(new StoredPost(
			Guid.NewGuid(),
			FixedNow.AddHours(-1),
			"Упавший пост",
			BotPostState.Error,
			"403 Forbidden",
			[]));
		queueStats = new BotScheduleQueueStats(scheduleId, 7, FixedNow.AddHours(1), FixedNow.AddHours(7), 1, 1);

		await SendCallback(BotNavigation.QueueOpen(scheduleId), messageId: 10);

		var queueButtons = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup);
		var openPostsBtn = queueButtons.First(b => b.Text.StartsWith("👀 Посты"));
		openPostsBtn.CallbackData.ShouldBe(BotNavigation.PostsList(scheduleId, "p", 0));

		await SendCallback(openPostsBtn.CallbackData!, messageId: 10);

		var page0Edit = editedMessages.Last();
		page0Edit.Text.ShouldContain("Очередь постов");
		page0Edit.Text.ShouldContain("Показано 1–6 из 7");
		page0Edit.Text.ShouldContain("Пост #1");
		page0Edit.Text.ShouldNotContain("Пост #7");

		var page0Buttons = AllButtons(page0Edit.ReplyMarkup as InlineKeyboardMarkup);
		page0Buttons.ShouldContain(b => b.Text.Contains("Мод. (1)"));
		page0Buttons.ShouldContain(b => b.Text.Contains("Ошибки (1)"));
		page0Buttons.ShouldContain(b => b.Text == "▶️");

		await SendCallback(BotNavigation.PostsList(scheduleId, "p", 1), messageId: 10);

		var page1Edit = editedMessages.Last();
		page1Edit.Text.ShouldContain("Показано 7–7 из 7");
		page1Edit.Text.ShouldContain("Пост #7");

		await SendCallback(BotNavigation.PostsList(scheduleId, "m", 0), messageId: 10);
		editedMessages.Last().Text.ShouldContain("На модерации");
		editedMessages.Last().Text.ShouldContain("Пост на модерации");

		await SendCallback(BotNavigation.PostsList(scheduleId, "e", 0), messageId: 10);
		editedMessages.Last().Text.ShouldContain("Посты с ошибкой");
		editedMessages.Last().Text.ShouldContain("403 Forbidden");
	}

	[Fact]
	public async Task OpenTextPost_EditInPlace_AndEditTextWithHtmlAndValidation()
	{
		var postId = Guid.NewGuid();
		posts.Add(new StoredPost(
			postId,
			FixedNow.AddHours(4),
			"Исходный текст",
			BotPostState.Planned,
			null,
			[]));

		await SendCallback(BotNavigation.PostView(postId, "p", 0), messageId: 20);

		sentPhotos.ShouldBeEmpty();
		sentMediaGroups.ShouldBeEmpty();
		editedMessages.Count.ShouldBe(1);
		editedMessages[0].Text.ShouldContain("Исходный текст");
		var buttons = AllButtons(editedMessages[0].ReplyMarkup as InlineKeyboardMarkup);
		buttons.ShouldContain(b => b.Text == "✏️ Изменить текст");
		buttons.ShouldNotContain(b => b.Text == "🧹 Очистить текст");
		buttons.ShouldNotContain(b => b.Text == "🗑 Убрать медиа");

		var editTextCb = buttons.First(b => b.Text == "✏️ Изменить текст").CallbackData!;
		await SendCallback(editTextCb, messageId: 20);

		sentMessages.Last().Text.ShouldContain("Отправьте новый текст поста");

		// Пустой текст (или фото вместо текста) — должен переспросить без сброса состояния
		await SendTextMessage("   ");
		sentMessages.Last().Text.ShouldContain("ожидается текстовый ввод");
		clearedMarkups.Count.ShouldBe(1);

		// Валидный текст с сущностью Bold
		await SendTextMessage("Обновлённый текст",
			[new MessageEntity { Type = MessageEntityType.Bold, Offset = 0, Length = 11 }]);

		posts[0].TextMessage.ShouldBe("<b>Обновлённый</b> текст");
		sentMessages.Last().Text.ShouldContain("Текст поста обновлён");
	}

	[Fact]
	public async Task OpenPostWithSinglePhotoAndAlbum_SendMediaPreviewBeforeCard()
	{
		var singlePhotoId = Guid.NewGuid();
		posts.Add(new StoredPost(
			singlePhotoId,
			FixedNow.AddHours(2),
			"Один кадр",
			BotPostState.Planned,
			null,
			[new BotPostMediaView("photo-file-1", "image/jpeg", false)]));

		var albumId = Guid.NewGuid();
		posts.Add(new StoredPost(
			albumId,
			FixedNow.AddHours(3),
			"Альбом",
			BotPostState.Planned,
			null,
			[
				new BotPostMediaView("photo-file-2", "image/jpeg", false),
				new BotPostMediaView("video-file-1", "video/mp4", true)
			]));

		await SendCallback(BotNavigation.PostView(singlePhotoId, "p", 0), messageId: 30);

		sentPhotos.Count.ShouldBe(1);
		sentPhotos[0].Photo.ShouldBeOfType<InputFileId>().Id.ShouldBe("photo-file-1");
		sentMessages.Last().Text.ShouldContain("Один кадр");
		AllButtons(sentMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.ShouldContain(b => b.Text == "🧹 Очистить текст");
		AllButtons(sentMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.ShouldContain(b => b.Text == "🗑 Убрать медиа");

		await SendCallback(BotNavigation.PostView(albumId, "p", 0), messageId: 31);

		sentMediaGroups.Count.ShouldBe(1);
		sentMediaGroups[0].Media.Count().ShouldBe(2);
		sentMessages.Last().Text.ShouldContain("Альбом");
		sentMessages.Last().Text.ShouldContain("🖼 1 фото, 🎬 1 видео");
	}

	[Fact]
	public async Task ClearTextAndClearMedia_RequireConfirmAndKeepPostNonEmpty()
	{
		var postId = Guid.NewGuid();
		posts.Add(new StoredPost(
			postId,
			FixedNow.AddHours(3),
			"Текст поста",
			BotPostState.Planned,
			null,
			[new BotPostMediaView("photo-1", "image/jpeg", false)]));

		await SendCallback(BotNavigation.PostCard(postId, "p", 0), messageId: 40);
		var buttons = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup);

		await SendCallback(buttons.First(b => b.Text == "🧹 Очистить текст").CallbackData!, messageId: 40);
		editedMessages.Last().Text.ShouldContain("Подтверждение");

		var confirmClearText = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text.Contains("очистить текст")).CallbackData!;
		await SendCallback(confirmClearText, messageId: 40);

		posts[0].TextMessage.ShouldBeNull();
		editedMessages.Last().Text.ShouldContain("(текст отсутствует)");

		// Теперь текста нет — кнопка удаления медиа должна исчезнуть
		AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.ShouldNotContain(b => b.Text == "🗑 Убрать медиа");
	}

	[Fact]
	public async Task EditPostTime_ValidatesInputAndReturnsErrorPostToQueue()
	{
		var postId = Guid.NewGuid();
		posts.Add(new StoredPost(
			postId,
			FixedNow.AddHours(-2),
			"Упавший пост",
			BotPostState.Error,
			"Ошибка сети",
			[]));

		await SendCallback(BotNavigation.PostCard(postId, "e", 0), messageId: 50);
		var editTimeCb = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "🕒 Изменить время").CallbackData!;
		await SendCallback(editTimeCb, messageId: 50);

		// Некорректная строка — ошибка и повторный запрос
		await SendTextMessage("не время");
		sentMessages.Last().Text.ShouldContain("Не удалось распознать дату и время");

		// Валидное время: +2ч от FixedNow (12:00 UTC) => 14:00 UTC
		await SendTextMessage("+2ч");

		posts[0].TimePosting.ShouldBe(FixedNow.AddHours(2));
		posts[0].State.ShouldBe(BotPostState.Planned);
		posts[0].SendError.ShouldBeNull();
		sentMessages.Last().Text.ShouldContain("Пост возвращён в очередь");
	}

	[Fact]
	public async Task ReplacePostMedia_AcceptsSingleForwardedPhotoAndAlbum_RejectsText()
	{
		var postId = Guid.NewGuid();
		posts.Add(new StoredPost(
			postId,
			FixedNow.AddHours(5),
			"Пост с текстом",
			BotPostState.Planned,
			null,
			[]));

		await SendCallback(BotNavigation.PostCard(postId, "p", 0), messageId: 60);
		var editMediaCb = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "🖼 Заменить медиа").CallbackData!;
		await SendCallback(editMediaCb, messageId: 60);

		// Текст вместо медиа — ошибка, режим ожидания медиа сохраняется
		await SendTextMessage("случайный текст");
		sentMessages.Last().Text.ShouldContain("Отправьте фото, видео или медиа-альбом");

		// Пересланный альбом из 2 фото
		await sut.HandlePostGroupAsync(
			botClient.Object,
			bot,
			[
				new Message
				{
					Id = 201,
					Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
					ForwardOrigin = new MessageOriginHiddenUser { SenderUserName = "Author", Date = DateTime.UtcNow },
					MediaGroupId = "album-1",
					Photo = [new PhotoSize { FileId = "new-photo-1", FileSize = 100 }]
				},
				new Message
				{
					Id = 202,
					Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
					ForwardOrigin = new MessageOriginHiddenUser { SenderUserName = "Author", Date = DateTime.UtcNow },
					MediaGroupId = "album-1",
					Video = new Video { FileId = "new-video-1", MimeType = "video/mp4", Duration = 15 }
				}
			],
			CancellationToken.None);

		posts[0].Media.Select(m => m.TgFileId).ShouldBe(["new-photo-1", "new-video-1"]);
		sentMessages.Last().Text.ShouldContain("Медиафайлы поста обновлены (2 шт.)");

		// Повторная отправка текста после завершения редактирования медиа идёт уже как новый пост, а не в старый state
		stateStore.TryGet(botId, OwnerChatId, out _).ShouldBeFalse();
	}

	[Fact]
	public async Task ApproveModerationPost_ReschedulesOverduePostToNearestSlot()
	{
		var postId = Guid.NewGuid();
		posts.Add(new StoredPost(
			postId,
			FixedNow.AddMinutes(-30),
			"Модерация",
			BotPostState.AwaitingApproval,
			null,
			[]));

		await SendCallback(BotNavigation.PostCard(postId, "m", 0), messageId: 70);
		var approveCb = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "✅ Одобрить").CallbackData!;

		await SendCallback(approveCb, messageId: 70);

		// FixedNow = 2026-12-06 12:00 UTC (воскресенье), ближайший слот 15:00 UTC
		posts[0].State.ShouldBe(BotPostState.Planned);
		posts[0].TimePosting.ShouldBe(new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero));
		editedMessages.Last().Text.ShouldContain("Пост одобрен и перенесён");
		answeredCallbacks.Last().Text.ShouldBe("Пост одобрен");
	}

	[Fact]
	public async Task RetryErrorPost_ToNearestSlotAndImmediatelyWithHangfire()
	{
		var slotPostId = Guid.NewGuid();
		var nowPostId = Guid.NewGuid();
		posts.Add(new StoredPost(slotPostId, FixedNow.AddHours(-2), "Ошибка 1", BotPostState.Error, "timeout", []));
		posts.Add(new StoredPost(nowPostId, FixedNow.AddHours(-1), "Ошибка 2", BotPostState.Error, "timeout", []));

		await SendCallback(BotNavigation.PostCard(slotPostId, "e", 0), messageId: 80);
		var retrySlotCb = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "🔁 В ближайший слот").CallbackData!;
		await SendCallback(retrySlotCb, messageId: 80);

		posts[0].State.ShouldBe(BotPostState.Planned);
		posts[0].TimePosting.ShouldBe(new DateTimeOffset(2026, 12, 6, 15, 0, 0, TimeSpan.Zero));
		posts[0].SendError.ShouldBeNull();

		await SendCallback(BotNavigation.PostCard(nowPostId, "e", 0), messageId: 81);
		var retryNowCb = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "⚡ Отправить сейчас").CallbackData!;
		await SendCallback(retryNowCb, messageId: 81);

		posts[1].State.ShouldBe(BotPostState.InHandle);
		posts[1].SendError.ShouldBeNull();
		editedMessages.Last().Text.ShouldContain("отправляется повторно");
		jobs.Verify(
			j => j.Create(
				It.Is<Job>(job => job.Type == typeof(SenderWorker)
				                  && job.Method.Name == nameof(SenderWorker.SendMessageAsync)
				                  && (Guid)job.Args[0]! == nowPostId),
				It.IsAny<EnqueuedState>()),
			Times.Once);
	}

	[Fact]
	public async Task DeletePostWithConfirm_DeletesAndReturnsToPostsList()
	{
		var postId = Guid.NewGuid();
		posts.Add(new StoredPost(postId, FixedNow.AddHours(3), "Удаляемый", BotPostState.Planned, null, []));

		await SendCallback(BotNavigation.PostCard(postId, "p", 0), messageId: 90);
		var deleteAskCb = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "🗑 Удалить").CallbackData!;
		await SendCallback(deleteAskCb, messageId: 90);

		editedMessages.Last().Text.ShouldContain("Подтверждение удаления");
		var deleteOkCb = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "🗑 Да, удалить").CallbackData!;
		await SendCallback(deleteOkCb, messageId: 90);

		posts.ShouldBeEmpty();
		editedMessages.Last().Text.ShouldContain("Очередь постов");
		answeredCallbacks.Last().Text.ShouldBe("Пост удалён");
	}

	[Fact]
	public async Task FallbackToPlainHtml_WhenTelegramRejectsInvalidPostHtml()
	{
		var postId = Guid.NewGuid();
		posts.Add(new StoredPost(postId, FixedNow.AddHours(3), "<b>битый тег", BotPostState.Planned, null, []));

		var firstCall = true;
		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageTextRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) =>
			{
				var edit = (EditMessageTextRequest)req;
				if (firstCall && edit.Text.Contains("<b>битый тег", StringComparison.Ordinal))
				{
					firstCall = false;
					throw new ApiRequestException("Bad Request: can't parse entities", 400);
				}

				editedMessages.Add(edit);
			})
			.ReturnsAsync(new Message { Id = 100 });

		await SendCallback(BotNavigation.PostView(postId, "p", 0), messageId: 95);

		editedMessages.Count.ShouldBe(1);
		editedMessages[0].Text.ShouldContain("битый тег");
		editedMessages[0].Text.ShouldNotContain("<b>битый тег");
	}

	[Fact]
	public async Task OpenMediaFeedFromQueueAndList_NavigateCarouselAndDeletePreviousMessages()
	{
		var post1Id = Guid.NewGuid();
		var post2Id = Guid.NewGuid();
		var post3Id = Guid.NewGuid();
		posts.Add(new StoredPost(
			post1Id,
			FixedNow.AddHours(1),
			"Пост с фото",
			BotPostState.Planned,
			null,
			[new BotPostMediaView("photo-feed-1", "image/jpeg", false)]));
		posts.Add(new StoredPost(
			post2Id,
			FixedNow.AddHours(2),
			"Пост с альбомом",
			BotPostState.Planned,
			null,
			[
				new BotPostMediaView("album-photo-1", "image/jpeg", false),
				new BotPostMediaView("album-video-1", "video/mp4", true)
			]));
		posts.Add(new StoredPost(
			post3Id,
			FixedNow.AddHours(3),
			"Только текст",
			BotPostState.Planned,
			null,
			[]));

		await SendCallback(BotNavigation.QueueOpen(scheduleId), messageId: 10);
		var queueButtons = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup);
		var openFeedBtn = queueButtons.First(b => b.Text == "🖼 Лента с медиа");

		await SendCallback(openFeedBtn.CallbackData!, messageId: 10);

		sentPhotos.Count.ShouldBe(1);
		var photo1Req = sentPhotos[0];
		photo1Req.Caption.ShouldNotBeNull();
		photo1Req.Caption.ShouldContain("Пост 1/3");
		photo1Req.Caption.ShouldContain("Пост с фото");
		var feed1Buttons = AllButtons(photo1Req.ReplyMarkup as InlineKeyboardMarkup);
		feed1Buttons.ShouldNotContain(b => b.Text == "👁 Показать медиа");
		feed1Buttons.ShouldContain(b => b.Text == "1/3");
		feed1Buttons.ShouldContain(b => b.Text == "📋 Списком");
		deletedMessages.Select(d => d.MessageId).ShouldContain(10);

		var nextBtn1 = feed1Buttons.First(b => b.Text == "▶️");
		await SendCallback(nextBtn1.CallbackData!, messageId: 601);

		sentMediaGroups.Count.ShouldBe(1);
		sentMediaGroups[0].Media.Count().ShouldBe(2);
		var feed2Msg = sentMessages.Last();
		feed2Msg.Text.ShouldContain("Пост 2/3");
		feed2Msg.Text.ShouldContain("Пост с альбомом");
		deletedMessages.Select(d => d.MessageId).ShouldContain(601);

		var feed2Buttons = AllButtons(feed2Msg.ReplyMarkup as InlineKeyboardMarkup);
		var nextBtn2 = feed2Buttons.First(b => b.Text == "▶️");
		await SendCallback(nextBtn2.CallbackData!, messageId: 501);

		var feed3Msg = sentMessages.Last();
		feed3Msg.Text.ShouldContain("Пост 3/3");
		feed3Msg.Text.ShouldContain("Только текст");
		deletedMessages.Select(d => d.MessageId).ShouldContain(800);
		deletedMessages.Select(d => d.MessageId).ShouldContain(801);
		deletedMessages.Select(d => d.MessageId).ShouldContain(501);

		var toListBtn = AllButtons(feed3Msg.ReplyMarkup as InlineKeyboardMarkup).First(b => b.Text == "📋 Списком");
		await SendCallback(toListBtn.CallbackData!, messageId: 502);

		editedMessages.Last().Text.ShouldContain("Очередь постов");
		var listButtons = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup);
		var fromListToFeedBtn = listButtons.First(b => b.Text == "🖼 С медиа");
		fromListToFeedBtn.CallbackData.ShouldBe(BotNavigation.PostsFeed(scheduleId, "p", 0));
	}

	[Fact]
	public async Task MediaFeed_SinglePhotoWithLongText_SendsMediaAndSeparateCard_AndDeletesBothOnNext()
	{
		var longText = new string('А', 1200);
		var post1Id = Guid.NewGuid();
		var post2Id = Guid.NewGuid();
		posts.Add(new StoredPost(
			post1Id,
			FixedNow.AddHours(1),
			longText,
			BotPostState.Planned,
			null,
			[new BotPostMediaView("long-photo-1", "image/jpeg", false)]));
		posts.Add(new StoredPost(
			post2Id,
			FixedNow.AddHours(2),
			"Короткий второй",
			BotPostState.Planned,
			null,
			[]));

		await SendCallback(BotNavigation.PostsFeed(scheduleId, "p", 0), messageId: 15);

		sentPhotos.Count.ShouldBe(1);
		sentPhotos[0].Caption.ShouldBeNull();
		var cardMsg = sentMessages.Last();
		cardMsg.Text.ShouldContain("Пост 1/2");
		cardMsg.Text.ShouldContain(longText);

		var nextBtn = AllButtons(cardMsg.ReplyMarkup as InlineKeyboardMarkup).First(b => b.Text == "▶️");
		await SendCallback(nextBtn.CallbackData!, messageId: 501);

		deletedMessages.Select(d => d.MessageId).ShouldContain(601);
		deletedMessages.Select(d => d.MessageId).ShouldContain(501);
		sentMessages.Last().Text.ShouldContain("Пост 2/2");
	}

	[Fact]
	public async Task MediaFeed_DeleteApproveAndSendNow_StayInFeedAndAdvance()
	{
		var post1Id = Guid.NewGuid();
		var post2Id = Guid.NewGuid();
		var mod1Id = Guid.NewGuid();
		var mod2Id = Guid.NewGuid();
		posts.Add(new StoredPost(post1Id, FixedNow.AddHours(1), "План 1", BotPostState.Planned, null, []));
		posts.Add(new StoredPost(post2Id, FixedNow.AddHours(2), "План 2", BotPostState.Planned, null, []));
		posts.Add(new StoredPost(mod1Id, FixedNow.AddHours(3), "Модерация 1", BotPostState.AwaitingApproval, null, []));
		posts.Add(new StoredPost(mod2Id, FixedNow.AddHours(4), "Модерация 2", BotPostState.AwaitingApproval, null, []));

		await SendCallback(BotNavigation.PostsFeed(scheduleId, "p", 0), messageId: 20);
		var deleteAskCb = AllButtons(sentMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "🗑 Удалить").CallbackData!;
		await SendCallback(deleteAskCb, messageId: 501);

		var deleteOkCb = AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "🗑 Да, удалить").CallbackData!;
		await SendCallback(deleteOkCb, messageId: 501);

		posts.Count.ShouldBe(3);
		sentMessages.Last().Text.ShouldContain("Пост 1/1");
		sentMessages.Last().Text.ShouldContain("План 2");

		var sendNowCb = AllButtons(sentMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "⚡ Опубликовать сейчас").CallbackData!;
		await SendCallback(sendNowCb, messageId: 502);

		editedMessages.Last().Text.ShouldContain("Пост отправляется в канал");
		AllButtons(editedMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.ShouldContain(b => b.Text == "▶️ Следующий пост");

		await SendCallback(BotNavigation.PostsFeed(scheduleId, "m", 0), messageId: 502);
		var approveCb = AllButtons(sentMessages.Last().ReplyMarkup as InlineKeyboardMarkup)
			.First(b => b.Text == "✅ Одобрить").CallbackData!;
		await SendCallback(approveCb, messageId: 503);

		sentMessages.Last().Text.ShouldContain("Пост одобрен");
		sentMessages.Last().Text.ShouldContain("Модерация 2");
	}

	[Fact]
	public async Task MediaFeed_LeaveToQueueFromMediaMessage_ReplacesMessageAndDeletesOldMedia()
	{
		var postId = Guid.NewGuid();
		posts.Add(new StoredPost(
			postId,
			FixedNow.AddHours(1),
			"Пост с альбомом",
			BotPostState.Planned,
			null,
			[
				new BotPostMediaView("p1", "image/jpeg", false),
				new BotPostMediaView("p2", "image/jpeg", false)
			]));

		await SendCallback(BotNavigation.PostsFeed(scheduleId, "p", 0), messageId: 30);
		var cardMsgId = 500 + sentMessages.Count;

		// Имитируем клик по кнопке с фото-сообщения (без text) — EditMessageText вернёт ошибку Telegram
		posts[0] = posts[0] with
		{
			Media = [new BotPostMediaView("single-p", "image/jpeg", false)],
			TextMessage = "Короткий текст"
		};
		await SendCallback(BotNavigation.PostsFeed(scheduleId, "p", 0), messageId: cardMsgId);

		var photoCardId = 600 + sentPhotos.Count;
		botClient.Setup(c => c.SendRequest(It.IsAny<EditMessageTextRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) =>
			{
				var edit = (EditMessageTextRequest)req;
				if (edit.MessageId == photoCardId)
				{
					throw new ApiRequestException("Bad Request: there is no text in the message to edit", 400);
				}

				editedMessages.Add(edit);
			})
			.ReturnsAsync(new Message { Id = 100 });

		await SendCallback(BotNavigation.QueueOpen(scheduleId), messageId: photoCardId);

		sentMessages.Last().Text.ShouldContain("Очередь —");
		deletedMessages.Select(d => d.MessageId).ShouldContain(photoCardId);
	}

	private void SetupStorage()
	{
		storage.Setup(s => s.GetScheduleDetailsAsync(botId, scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => scheduleDetails);
		storage.Setup(s => s.GetScheduleQueueStatsAsync(botId, scheduleId, It.IsAny<DateTimeOffset>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => queueStats);
		storage.Setup(s => s.GetScheduleTimeAsync(scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => scheduleTimes);
		storage.Setup(s => s.GetOccupiedTimesAsync(scheduleId, It.IsAny<DateTimeOffset>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => occupiedTimes);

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

		storage.Setup(s => s.GetSchedulePostsPageAsync(
				botId,
				scheduleId,
				It.IsAny<BotPostListCategory>(),
				It.IsAny<DateTimeOffset>(),
				It.IsAny<int>(),
				It.IsAny<int>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid _, BotPostListCategory cat, DateTimeOffset now, int page, int pageSize,
				CancellationToken _) =>
			{
				var filtered = cat switch
				{
					BotPostListCategory.Planned => posts
						.Where(p => p.State is BotPostState.Planned or BotPostState.InHandle && p.TimePosting > now)
						.OrderBy(p => p.TimePosting)
						.ToList(),
					BotPostListCategory.Moderation => posts
						.Where(p => p.State == BotPostState.AwaitingApproval && p.TimePosting > now)
						.OrderBy(p => p.TimePosting)
						.ToList(),
					BotPostListCategory.Error => posts
						.Where(p => p.State == BotPostState.Error)
						.OrderByDescending(p => p.TimePosting)
						.ToList(),
					_ => []
				};

				if (filtered.Count == 0)
				{
					return new BotPostListPage([], 0, 0, pageSize);
				}

				var totalPages = (filtered.Count + pageSize - 1) / pageSize;
				var clamped = Math.Clamp(page, 0, totalPages - 1);
				var items = filtered
					.Skip(clamped * pageSize)
					.Take(pageSize)
					.Select(p => new BotPostListItem(
						p.Id,
						p.TimePosting,
						p.TextMessage,
						p.Media.Count(m => !m.IsVideo),
						p.Media.Count(m => m.IsVideo),
						p.SendError,
						p.State == BotPostState.InHandle))
					.ToList();

				return new BotPostListPage(items, filtered.Count, clamped, pageSize);
			});

		storage.Setup(s => s.GetPostDetailsAsync(botId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, CancellationToken _) =>
			{
				var post = posts.FirstOrDefault(p => p.Id == id);
				return post is null
					? null
					: new BotPostDetails(
						post.Id,
						scheduleId,
						scheduleDetails.Name,
						scheduleDetails.ChannelName,
						scheduleDetails.IsActive,
						scheduleDetails.TimeZoneId,
						scheduleDetails.TimeJitterMinutes,
						scheduleDetails.SignatureFooter,
						scheduleDetails.SignatureEnabled,
						post.TimePosting,
						post.TextMessage,
						post.State,
						post.SendError,
						post.Media);
			});

		storage.Setup(s => s.UpdatePostTextAsync(botId, It.IsAny<Guid>(), It.IsAny<string?>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, string? text, CancellationToken _) =>
			{
				var idx = posts.FindIndex(p => p.Id == id);
				if (idx < 0)
				{
					return false;
				}

				var normalized = string.IsNullOrWhiteSpace(text) ? null : text;
				if (normalized is null && posts[idx].Media.Count == 0)
				{
					return false;
				}

				posts[idx] = posts[idx] with { TextMessage = normalized };
				return true;
			});

		storage.Setup(s => s.UpdatePostTimeAsync(botId, It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, DateTimeOffset time, CancellationToken _) =>
			{
				var idx = posts.FindIndex(p => p.Id == id);
				if (idx < 0)
				{
					return false;
				}

				var current = posts[idx];
				var nextState = current.State is BotPostState.Error or BotPostState.InHandle
					? BotPostState.Planned
					: current.State;
				posts[idx] = current with { TimePosting = time, State = nextState, SendError = null };
				return true;
			});

		storage.Setup(s => s.ReplacePostMediaAsync(
				botId,
				It.IsAny<Guid>(),
				It.IsAny<IReadOnlyList<BotInboxMediaItem>>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, IReadOnlyList<BotInboxMediaItem> media, CancellationToken _) =>
			{
				var idx = posts.FindIndex(p => p.Id == id);
				if (idx < 0 || (media.Count == 0 && string.IsNullOrWhiteSpace(posts[idx].TextMessage)))
				{
					return false;
				}

				posts[idx] = posts[idx] with
				{
					Media = media.Select(m => new BotPostMediaView(m.TgFileId, m.MimeType, m.IsVideo)).ToList()
				};
				return true;
			});

		storage.Setup(s => s.ApprovePostAsync(botId, It.IsAny<Guid>(), It.IsAny<DateTimeOffset?>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, DateTimeOffset? newTime, CancellationToken _) =>
			{
				var idx = posts.FindIndex(p => p.Id == id && p.State == BotPostState.AwaitingApproval);
				if (idx < 0)
				{
					return false;
				}

				posts[idx] = posts[idx] with
				{
					State = BotPostState.Planned,
					TimePosting = newTime ?? posts[idx].TimePosting
				};
				return true;
			});

		storage.Setup(s => s.RetryPostAsync(
				botId,
				It.IsAny<Guid>(),
				It.IsAny<DateTimeOffset>(),
				It.IsAny<bool>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, DateTimeOffset time, bool immediate, CancellationToken _) =>
			{
				var idx = posts.FindIndex(p => p.Id == id && p.State == BotPostState.Error);
				if (idx < 0)
				{
					return false;
				}

				posts[idx] = posts[idx] with
				{
					State = immediate ? BotPostState.InHandle : BotPostState.Planned,
					TimePosting = time,
					SendError = null
				};
				return true;
			});

		storage.Setup(s => s.PrepareMessageForImmediateSendAsync(
				botId,
				It.IsAny<Guid>(),
				It.IsAny<DateTimeOffset>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, DateTimeOffset sendAt, CancellationToken _) =>
			{
				var idx = posts.FindIndex(p => p.Id == id && p.State == BotPostState.Planned);
				if (idx < 0 || !scheduleDetails.IsActive)
				{
					return false;
				}

				posts[idx] = posts[idx] with { State = BotPostState.InHandle, TimePosting = sendAt };
				return true;
			});

		storage.Setup(s => s.DeleteEditableMessageAsync(botId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, Guid id, CancellationToken _) =>
			{
				var idx = posts.FindIndex(p => p.Id == id);
				if (idx < 0)
				{
					return false;
				}

				posts.RemoveAt(idx);
				return true;
			});
	}

	private void SetupBotClient()
	{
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
			.Callback<IRequest<Message>, CancellationToken>((req, _) =>
				clearedMarkups.Add((EditMessageReplyMarkupRequest)req))
			.ReturnsAsync(new Message { Id = 501 });
		botClient.Setup(c => c.SendRequest(It.IsAny<AnswerCallbackQueryRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<bool>, CancellationToken>((req, _) =>
				answeredCallbacks.Add((AnswerCallbackQueryRequest)req))
			.ReturnsAsync(true);
		botClient.Setup(c => c.SendRequest(It.IsAny<SendPhotoRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => sentPhotos.Add((SendPhotoRequest)req))
			.ReturnsAsync(() => new Message { Id = 600 + sentPhotos.Count });
		botClient.Setup(c => c.SendRequest(It.IsAny<SendVideoRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message>, CancellationToken>((req, _) => sentVideos.Add((SendVideoRequest)req))
			.ReturnsAsync(() => new Message { Id = 700 + sentVideos.Count });
		botClient.Setup(c => c.SendRequest(It.IsAny<SendMediaGroupRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<Message[]>, CancellationToken>((req, _) =>
				sentMediaGroups.Add((SendMediaGroupRequest)req))
			.ReturnsAsync((IRequest<Message[]> req, CancellationToken _) =>
			{
				var group = (SendMediaGroupRequest)req;
				var baseId = 800 + (sentMediaGroups.Count - 1) * 10;
				return group.Media.Select((_, idx) => new Message { Id = baseId + idx }).ToArray();
			});
		botClient.Setup(c => c.SendRequest(It.IsAny<DeleteMessageRequest>(), It.IsAny<CancellationToken>()))
			.Callback<IRequest<bool>, CancellationToken>((req, _) => deletedMessages.Add((DeleteMessageRequest)req))
			.ReturnsAsync(true);
	}

	private Task SendCallback(string data, int messageId) =>
		sut.HandleUpdateAsync(
			botClient.Object,
			bot,
			new Update
			{
				CallbackQuery = new CallbackQuery
				{
					Id = Guid.NewGuid().ToString("N"),
					Data = data,
					Message = new Message
					{
						Id = messageId,
						Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private }
					}
				}
			},
			CancellationToken.None);

	private Task SendTextMessage(string text, MessageEntity[]? entities = null) =>
		sut.HandleUpdateAsync(
			botClient.Object,
			bot,
			new Update
			{
				Message = new Message
				{
					Id = 900,
					Chat = new Chat { Id = OwnerChatId, Type = ChatType.Private },
					Text = text,
					Entities = entities
				}
			},
			CancellationToken.None);

	private static List<InlineKeyboardButton> AllButtons(InlineKeyboardMarkup? markup) =>
		markup?.InlineKeyboard.SelectMany(r => r).ToList() ?? [];

	private sealed record StoredPost(
		Guid Id,
		DateTimeOffset TimePosting,
		string? TextMessage,
		BotPostState State,
		string? SendError,
		IReadOnlyList<BotPostMediaView> Media
	);

	private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}
}
