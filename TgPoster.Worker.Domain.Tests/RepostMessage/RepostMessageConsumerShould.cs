using MassTransit;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.Enums;
using Shouldly;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;
using TgPoster.Worker.Domain.UseCases.RepostMessageConsumer;

namespace TgPoster.Worker.Domain.Tests.RepostMessage;

public class RepostMessageConsumerShould
{
	private const long DestinationChatId = 555;
	private const int SourceTelegramMessageId = 42;
	private const string SourceChannel = "@sourcechan";
	private readonly Guid destinationId = Guid.NewGuid();
	private readonly List<RepostLogEntry> loggedEntries = [];
	private readonly Guid messageId = Guid.NewGuid();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Guid settingsId = Guid.NewGuid();
	private readonly Mock<IRepostMessageConsumerStorage> storage;
	private readonly RepostMessageConsumer sut;
	private readonly Mock<ITelegramMessageService> tgMessages;

	public RepostMessageConsumerShould()
	{
		storage = new Mock<IRepostMessageConsumerStorage>();
		tgMessages = new Mock<ITelegramMessageService>();

		storage.Setup(s => s.CreateRepostLogsAsync(
				It.IsAny<IReadOnlyCollection<RepostLogEntry>>(), It.IsAny<CancellationToken>()))
			.Callback<IReadOnlyCollection<RepostLogEntry>, CancellationToken>((entries, _) =>
				loggedEntries.AddRange(entries))
			.Returns(Task.CompletedTask);

		storage.Setup(s => s.IncrementRepostCounterAsync(destinationId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(1);
		storage.Setup(s => s.GetTodayRepostCountAsync(destinationId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(0);

		SetupRepostData();
		SetupJoinedChats(DestinationChatId);
		SetupSourceChannel(TelegramOperationResult<TelegramChatInfo>.Success(ChatInfo(777)));
		SetupForward(TelegramOperationResult<int?>.Success(999));

		sut = new RepostMessageConsumer(
			storage.Object,
			tgMessages.Object,
			NullLogger<RepostMessageConsumer>.Instance);
	}

	[Fact]
	public async Task WriteSuccessLog_WhenForwardSucceeds()
	{
		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.RepostDestinationId.ShouldBe(destinationId);
		entry.Status.ShouldBe(RepostStatus.Success);
		entry.Reason.ShouldBe(RepostLogReason.None);
		entry.TelegramMessageId.ShouldBe(999);
		entry.Error.ShouldBeNull();
	}

	[Fact]
	public async Task PassDropFlagsToForwardMessage_WhenConfigured()
	{
		SetupRepostData(dropAuthor: true, dropMediaCaptions: true);

		await ConsumeAsync();

		tgMessages.Verify(x => x.ForwardMessagesAsync(
			sessionId,
			It.IsAny<TelegramPeer>(),
			It.IsAny<TelegramPeer>(),
			It.Is<IReadOnlyList<int>>(ids => ids.Count == 1 && ids[0] == SourceTelegramMessageId),
			true,
			true,
			It.IsAny<CancellationToken>(),
			It.IsAny<bool>()), Times.Once);
	}

	[Fact]
	public async Task PassDropAuthorOnly_WhenDropMediaCaptionsIsFalse()
	{
		SetupRepostData(dropAuthor: true, dropMediaCaptions: false);

		await ConsumeAsync();

		tgMessages.Verify(x => x.ForwardMessagesAsync(
			sessionId,
			It.IsAny<TelegramPeer>(),
			It.IsAny<TelegramPeer>(),
			It.Is<IReadOnlyList<int>>(ids => ids.Count == 1 && ids[0] == SourceTelegramMessageId),
			true,
			false,
			It.IsAny<CancellationToken>(),
			It.IsAny<bool>()), Times.Once);
	}

	[Fact]
	public async Task IgnoreDropMediaCaptions_WhenDropAuthorIsFalse()
	{
		SetupRepostData(dropAuthor: false, dropMediaCaptions: true);

		await ConsumeAsync();

		tgMessages.Verify(x => x.ForwardMessagesAsync(
			sessionId,
			It.IsAny<TelegramPeer>(),
			It.IsAny<TelegramPeer>(),
			It.Is<IReadOnlyList<int>>(ids => ids.Count == 1 && ids[0] == SourceTelegramMessageId),
			false,
			false,
			It.IsAny<CancellationToken>(),
			It.IsAny<bool>()), Times.Once);
	}

	[Fact]
	public async Task CheckMembershipByJoinedChats_InsteadOfPagedDialogs()
	{
		await ConsumeAsync();

		tgMessages.Verify(x => x.GetChatMembershipAsync(sessionId, It.IsAny<CancellationToken>(), true), Times.Once);
		tgMessages.Verify(x => x.GetAllDialogsAsync(
			It.IsAny<Guid>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
	}

	[Fact]
	public async Task WriteBannedLogAndRecordAccountBan_WhenAccountBanned()
	{
		SetupForward(TelegramOperationResult<int?>.Failed(
			TelegramOperationStatus.ChannelBanned, "CHANNEL_PRIVATE"));

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Failed);
		entry.Reason.ShouldBe(RepostLogReason.Banned);
		entry.Error.ShouldBe("CHANNEL_PRIVATE");
		storage.Verify(s => s.MarkAccountBannedAsync(
			sessionId, DestinationChatId, "CHANNEL_PRIVATE", It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.DisableForChatRestrictionAsync(
			It.IsAny<Guid>(), It.IsAny<bool?>(), It.IsAny<bool?>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task DisableWithoutTelegram_WhenAccountBanIsAlreadyRecorded()
	{
		SetupRepostData(isAccountBanned: true);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Failed);
		entry.Reason.ShouldBe(RepostLogReason.Banned);
		storage.Verify(s => s.DeactivateDestinationAsync(destinationId, It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.IncrementRepostCounterAsync(
			It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
		tgMessages.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task NeverStoreBannedStatusInDestination()
	{
		SetupForward(TelegramOperationResult<int?>.Failed(TelegramOperationStatus.ChannelBanned, "CHANNEL_PRIVATE"));

		await ConsumeAsync();

		storage.Verify(s => s.UpdateDestinationStatusAsync(
			It.IsAny<Guid>(), ChatStatus.Banned, It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task DisableAndRecordInDiscover_WhenChatForbidsWriting()
	{
		SetupForward(TelegramOperationResult<int?>.Failed(
			TelegramOperationStatus.NoWritePermission, "CHAT_WRITE_FORBIDDEN"));

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Failed);
		entry.Reason.ShouldBe(RepostLogReason.NoWritePermission);
		storage.Verify(s => s.DisableForChatRestrictionAsync(
			destinationId, false, null, It.IsAny<CancellationToken>()), Times.Once);
		VerifyAccountBanNotRecorded();
	}

	[Fact]
	public async Task DisableAndRecordInDiscover_WhenChatForbidsMedia()
	{
		SetupForward(TelegramOperationResult<int?>.Failed(
			TelegramOperationStatus.NoMediaPermission, "CHAT_SEND_MEDIA_FORBIDDEN"));

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Reason.ShouldBe(RepostLogReason.NoMediaPermission);
		storage.Verify(s => s.DisableForChatRestrictionAsync(
			destinationId, null, false, It.IsAny<CancellationToken>()), Times.Once);
		VerifyAccountBanNotRecorded();
	}

	[Fact]
	public async Task NotRecordAccountBan_WhenAccountIsNotMemberOfDestination()
	{
		SetupJoinedChats(DestinationChatId + 1);

		await ConsumeAsync();

		VerifyAccountBanNotRecorded();
	}

	[Fact]
	public async Task RecordAccountBanInsteadOfLeft_WhenChatIsForbiddenForAccount()
	{
		SetupMembership([], [DestinationChatId]);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Reason.ShouldBe(RepostLogReason.Banned);
		storage.Verify(s => s.MarkAccountBannedAsync(
			sessionId, DestinationChatId, "CHANNEL_FORBIDDEN", It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.UpdateDestinationStatusAsync(
			It.IsAny<Guid>(), ChatStatus.Left, It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
		VerifyNotForwarded();
	}

	[Fact]
	public async Task RecordAccountBanWithoutForward_WhenAccountIsRestrictedInChat()
	{
		SetupMembership([ChatInfo(DestinationChatId, isAccountRestricted: true)], []);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Reason.ShouldBe(RepostLogReason.Banned);
		storage.Verify(s => s.MarkAccountBannedAsync(
			sessionId, DestinationChatId, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.DisableForChatRestrictionAsync(
			It.IsAny<Guid>(), It.IsAny<bool?>(), It.IsAny<bool?>(), It.IsAny<CancellationToken>()), Times.Never);
		VerifyNotForwarded();
	}

	[Fact]
	public async Task WriteForwardFailedLog_WhenTelegramReturnsError()
	{
		SetupForward(TelegramOperationResult<int?>.Failed(
			TelegramOperationStatus.UnknownError, "BOOM"));

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Failed);
		entry.Reason.ShouldBe(RepostLogReason.ForwardFailed);
		entry.Error.ShouldBe("BOOM");
	}

	[Fact]
	public async Task WriteDialogsUnavailableLog_WhenJoinedChatsCannotBeLoaded()
	{
		tgMessages.Setup(x => x.GetChatMembershipAsync(
				sessionId, It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<TelegramJoinedChats>.Failed(
				TelegramOperationStatus.SessionNotFound, "сессия не найдена"));

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Failed);
		entry.Reason.ShouldBe(RepostLogReason.DialogsUnavailable);
	}

	[Fact]
	public async Task WriteSourceChannelNotResolvedLog_WhenSourceChannelIsNotFound()
	{
		SetupSourceChannel(TelegramOperationResult<TelegramChatInfo>.Failed(
			TelegramOperationStatus.UsernameNotFound));

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Failed);
		entry.Reason.ShouldBe(RepostLogReason.SourceChannelNotResolved);
	}

	[Fact]
	public async Task WriteDestinationNotAvailableLog_WhenAccountIsNotMemberOfDestination()
	{
		SetupJoinedChats(DestinationChatId + 1);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Failed);
		entry.Reason.ShouldBe(RepostLogReason.DestinationNotAvailable);
		tgMessages.Verify(x => x.ForwardMessageAsync(
			It.IsAny<Guid>(), It.IsAny<TelegramPeer>(), It.IsAny<TelegramPeer>(), It.IsAny<int>(),
			It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
	}

	[Fact]
	public async Task DisableDestinationAsLeft_WhenAccountIsNotMemberOfDestination()
	{
		SetupJoinedChats(DestinationChatId + 1);

		await ConsumeAsync();

		storage.Verify(s => s.UpdateDestinationStatusAsync(
			destinationId, ChatStatus.Left, false, It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.IncrementRepostCounterAsync(
			It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task NotChangeDestinationStatus_WhenJoinedChatsCannotBeLoaded()
	{
		tgMessages.Setup(x => x.GetChatMembershipAsync(
				sessionId, It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<TelegramJoinedChats>.Failed(
				TelegramOperationStatus.FloodWait, "FLOOD_WAIT_X"));

		await ConsumeAsync();

		storage.Verify(s => s.UpdateDestinationStatusAsync(
			It.IsAny<Guid>(), It.IsAny<ChatStatus>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()),
			Times.Never);
	}

	[Fact]
	public async Task WriteMessageNotPublishedLog_WhenSourceMessageHasNoTelegramId()
	{
		SetupRepostData(null);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Failed);
		entry.Reason.ShouldBe(RepostLogReason.MessageNotPublished);
	}

	[Fact]
	public async Task WriteSkippedLog_WhenDailyLimitIsReached()
	{
		SetupRepostData(maxRepostsPerDay: 3);
		storage.Setup(s => s.GetTodayRepostCountAsync(destinationId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(3);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Skipped);
		entry.Reason.ShouldBe(RepostLogReason.DailyLimit);
		entry.Error!.ShouldContain("3");
	}

	[Fact]
	public async Task WriteSkippedLog_WhenEveryNthSettingSkipsMessage()
	{
		SetupRepostData(repostEveryNth: 3);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Skipped);
		entry.Reason.ShouldBe(RepostLogReason.EveryNth);
	}

	[Fact]
	public async Task NotWriteAnyLog_WhenSettingsAreNotFound()
	{
		storage.Setup(s => s.GetRepostDataAsync(messageId, settingsId, It.IsAny<CancellationToken>()))
			.ReturnsAsync((RepostDataDto?)null);

		await ConsumeAsync();

		loggedEntries.ShouldBeEmpty();
	}

	[Fact]
	public async Task SkipDestination_WhenEffectiveModeIsMediaPoolOnly()
	{
		SetupRepostData(sourceMode: RepostSourceMode.MediaPoolOnly, sourceModeOverride: null);

		await ConsumeAsync();

		VerifyNotForwarded();
		loggedEntries.ShouldBeEmpty();
	}

	[Fact]
	public async Task SendToDestination_WhenCampaignIsMediaPoolOnlyButDestinationOverrideIsMixed()
	{
		SetupRepostData(sourceMode: RepostSourceMode.MediaPoolOnly, sourceModeOverride: RepostSourceMode.Mixed);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Success);
		tgMessages.Verify(x => x.ForwardMessagesAsync(
			sessionId,
			It.IsAny<TelegramPeer>(),
			It.IsAny<TelegramPeer>(),
			It.IsAny<IReadOnlyList<int>>(),
			false,
			false,
			It.IsAny<CancellationToken>(),
			It.IsAny<bool>()), Times.Once);
	}

	[Fact]
	public async Task SkipWithSessionDailyLimit_WhenTodaySessionCountReachedMax()
	{
		SetupRepostData(maxSessionPostsPerDay: 5, todaySessionRepostCount: 5);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Skipped);
		entry.Reason.ShouldBe(RepostLogReason.SessionDailyLimit);
		VerifyNotForwarded();
	}

	[Fact]
	public async Task KeepTranslation_WhenRepostingWithoutScheduleSignature()
	{
		SetupRepostData(dropAuthor: true, removeSignature: true, textMessage: "Hello",
			scheduleSignature: "Канал", translatedText: "Привет");
		tgMessages.Setup(x => x.SendChannelPostAsNativeAsync(sessionId, It.IsAny<TelegramPeer>(),
				It.IsAny<TelegramPeer>(), It.IsAny<IReadOnlyList<int>>(), "Hello\n\n• • •\n\nПривет",
				It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<int?>.Success(1001));

		await ConsumeAsync();

		loggedEntries.ShouldHaveSingleItem().Status.ShouldBe(RepostStatus.Success);
	}

	[Fact]
	public async Task SendNativelyWithoutSignatureAndLinks_WhenDropAuthorAndCleanFlagsEnabled()
	{
		SetupRepostData(
			dropAuthor: true,
			removeSignature: true,
			removeLinks: true,
			textMessage: "Привет https://t.me/spam @user",
			scheduleSignature: "\nПодпись канала");
		tgMessages.Setup(x => x.SendChannelPostAsNativeAsync(
				sessionId,
				It.IsAny<TelegramPeer>(),
				It.IsAny<TelegramPeer>(),
				It.IsAny<IReadOnlyList<int>>(),
				It.IsAny<string?>(),
				It.IsAny<CancellationToken>(),
				It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<int?>.Success(1001));

		await ConsumeAsync();

		VerifyNotForwarded();
		tgMessages.Verify(x => x.SendChannelPostAsNativeAsync(
			sessionId,
			It.IsAny<TelegramPeer>(),
			It.IsAny<TelegramPeer>(),
			It.Is<IReadOnlyList<int>>(ids => ids.Count == 0),
			"Привет",
			It.IsAny<CancellationToken>(),
			It.IsAny<bool>()), Times.Once);
		loggedEntries.ShouldHaveSingleItem().Status.ShouldBe(RepostStatus.Success);
	}

	[Fact]
	public async Task SkipWithEmptyAfterFilters_WhenTextOnlyPostBecomesEmptyAfterCleaning()
	{
		SetupRepostData(
			dropAuthor: true,
			removeSignature: true,
			removeLinks: true,
			textMessage: "https://t.me/onlylink",
			scheduleSignature: "\nПодпись",
			hasMediaFiles: false);

		await ConsumeAsync();

		var entry = loggedEntries.ShouldHaveSingleItem();
		entry.Status.ShouldBe(RepostStatus.Skipped);
		entry.Reason.ShouldBe(RepostLogReason.EmptyAfterFilters);
		VerifyNotForwarded();
		tgMessages.Verify(x => x.SendChannelPostAsNativeAsync(
			It.IsAny<Guid>(),
			It.IsAny<TelegramPeer>(),
			It.IsAny<TelegramPeer>(),
			It.IsAny<IReadOnlyList<int>>(),
			It.IsAny<string?>(),
			It.IsAny<CancellationToken>(),
			It.IsAny<bool>()), Times.Never);
	}

	private Task ConsumeAsync()
	{
		var context = new Mock<ConsumeContext<RepostMessageCommand>>();
		context.SetupGet(x => x.Message).Returns(new RepostMessageCommand
		{
			MessageId = messageId,
			ScheduleId = Guid.NewGuid(),
			RepostSettingsId = settingsId
		});
		context.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);

		return sut.Consume(context.Object);
	}

	private void VerifyAccountBanNotRecorded() =>
		storage.Verify(s => s.MarkAccountBannedAsync(
			It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);

	private void SetupRepostData(
		int? telegramMessageId = SourceTelegramMessageId,
		int repostEveryNth = 1,
		int? maxRepostsPerDay = null,
		bool isAccountBanned = false,
		bool dropAuthor = false,
		bool dropMediaCaptions = false,
		bool removeSignature = false,
		bool removeLinks = false,
		RepostSourceMode sourceMode = RepostSourceMode.ScheduleOnly,
		RepostSourceMode? sourceModeOverride = null,
		int? maxSessionPostsPerDay = null,
		int todaySessionRepostCount = 0,
		string? textMessage = null,
		string? scheduleSignature = null,
		bool hasMediaFiles = false,
		string? translatedText = null
	) =>
		storage.Setup(s => s.GetRepostDataAsync(messageId, settingsId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostDataDto
			{
				TelegramMessageId = telegramMessageId,
				TelegramSessionId = sessionId,
				SourceChannelIdentifier = SourceChannel,
				SourceMode = sourceMode,
				MaxSessionPostsPerDay = maxSessionPostsPerDay,
				TodaySessionRepostCount = todaySessionRepostCount,
				TextMessage = textMessage,
				TranslatedText = translatedText,
				TranslationSeparator = "• • •",
				ScheduleSignature = scheduleSignature,
				HasMediaFiles = hasMediaFiles,
				Destinations =
				[
					new RepostDestinationDataDto
					{
						Id = destinationId,
						ChatIdentifier = DestinationChatId,
						RepostEveryNth = repostEveryNth,
						MaxRepostsPerDay = maxRepostsPerDay,
						DropAuthor = dropAuthor,
						DropMediaCaptions = dropMediaCaptions,
						RemoveSignature = removeSignature,
						RemoveLinks = removeLinks,
						SourceModeOverride = sourceModeOverride,
						IsAccountBanned = isAccountBanned
					}
				]
			});

	private void SetupJoinedChats(long chatId) => SetupMembership([ChatInfo(chatId)], []);

	private void SetupMembership(TelegramChatInfo[] chats, long[] forbiddenChatIds) =>
		tgMessages.Setup(x => x.GetChatMembershipAsync(
				sessionId, It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<TelegramJoinedChats>.Success(new TelegramJoinedChats
			{
				Chats = chats.ToDictionary(c => c.Id),
				ForbiddenChatIds = forbiddenChatIds.ToHashSet()
			}));

	private void SetupSourceChannel(TelegramOperationResult<TelegramChatInfo> result) =>
		tgMessages.Setup(x => x.ResolveChannelAsync(
				sessionId, "sourcechan", It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.ReturnsAsync(result);

	private void SetupForward(TelegramOperationResult<int?> result) =>
		tgMessages.Setup(x => x.ForwardMessagesAsync(
				sessionId, It.IsAny<TelegramPeer>(), It.IsAny<TelegramPeer>(), It.IsAny<IReadOnlyList<int>>(),
				It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()))
			.ReturnsAsync(result);

	private void VerifyNotForwarded() =>
		tgMessages.Verify(x => x.ForwardMessagesAsync(
			It.IsAny<Guid>(), It.IsAny<TelegramPeer>(), It.IsAny<TelegramPeer>(), It.IsAny<IReadOnlyList<int>>(),
			It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);

	private static TelegramChatInfo ChatInfo(long id, bool isAccountRestricted = false) => new()
	{
		Id = id,
		AccessHash = 1,
		Title = $"chat-{id}",
		IsAccountRestricted = isAccountRestricted,
		Peer = TelegramPeer.Channel(id, 1)
	};
}
