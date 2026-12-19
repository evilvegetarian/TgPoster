using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.Enums;
using Shouldly;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;
using TgPoster.Worker.Domain.ConfigModels;
using TgPoster.Worker.Domain.UseCases.RepostPool;

namespace TgPoster.Worker.Domain.Tests.RepostPool;

public sealed class RepostPoolWorkerShould
{
	private const long ChatId = -100555;
	private static readonly DateTimeOffset NoonUtc = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

	private readonly Guid destinationId = Guid.NewGuid();
	private readonly Guid fileId = Guid.NewGuid();
	private readonly Guid itemId = Guid.NewGuid();
	private readonly Mock<IAmazonS3> s3 = new();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Guid settingsId = Guid.NewGuid();
	private readonly Mock<IRepostPoolStorage> storage = new();
	private readonly RepostPoolWorker sut;
	private readonly Mock<ITelegramMessageService> tgMessages = new();

	public RepostPoolWorkerShould()
	{
		s3.Setup(x => x.GetObjectAsync("bucket", "repost-media/file-1", It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => new GetObjectResponse
			{
				ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes("media-bytes"))
			});

		tgMessages.Setup(x => x.GetChatMembershipAsync(sessionId, It.IsAny<CancellationToken>(), true))
			.ReturnsAsync(TelegramOperationResult<TelegramJoinedChats>.Success(new TelegramJoinedChats
			{
				Chats = new Dictionary<long, TelegramChatInfo>
				{
					[ChatId] = new()
					{
						Id = ChatId,
						AccessHash = 1,
						Title = "Target",
						Peer = TelegramPeer.Channel(ChatId, 1)
					}
				},
				ForbiddenChatIds = new HashSet<long>()
			}));

		sut = new RepostPoolWorker(
			storage.Object,
			tgMessages.Object,
			s3.Object,
			new S3Options
			{
				AccessKey = "test",
				SecretKey = "test",
				ServiceUrl = "http://127.0.0.1:9000",
				BucketName = "bucket"
			},
			new FakeTimeProvider(NoonUtc),
			NullLogger<RepostPoolWorker>.Instance,
			Mock.Of<IHostApplicationLifetime>());
	}

	[Theory]
	[InlineData(6, 9, 22, "UTC", false)]
	[InlineData(12, 9, 22, "UTC", true)]
	[InlineData(20, 9, 22, "Asia/Yekaterinburg", false)]
	[InlineData(23, 22, 4, "UTC", true)]
	[InlineData(3, 22, 4, "UTC", true)]
	[InlineData(10, 22, 4, "UTC", false)]
	public void EvaluateActiveHours_WithTimeZoneAndOvernightWindow(
		int utcHour,
		int startHour,
		int endHour,
		string timeZoneId,
		bool expected
	)
	{
		var now = new DateTimeOffset(2026, 12, 20, utcHour, 0, 0, TimeSpan.Zero);

		var actual = RepostPoolWorker.IsWithinActiveHours(
			now,
			new TimeOnly(startHour, 0),
			new TimeOnly(endHour, 0),
			timeZoneId);

		actual.ShouldBe(expected);
	}

	[Fact]
	public async Task DoNothing_WhenOutsideActiveHours()
	{
		var campaign = BuildCampaign(
			activeStart: new TimeOnly(15, 0),
			activeEnd: new TimeOnly(22, 0),
			cachedSavedMessageId: 42);

		await sut.ProcessCampaignAsync(campaign, NoonUtc, CancellationToken.None);

		tgMessages.Verify(x => x.GetChatMembershipAsync(
			It.IsAny<Guid>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
		storage.Verify(s => s.UpdateNextPoolSendAtAsync(
			It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task BackoffBy30Minutes_WhenSessionDailyLimitReached()
	{
		var campaign = BuildCampaign(maxSessionPostsPerDay: 5, sessionPostsToday: 5, cachedSavedMessageId: 42);

		await sut.ProcessCampaignAsync(campaign, NoonUtc, CancellationToken.None);

		tgMessages.Verify(x => x.GetChatMembershipAsync(
			It.IsAny<Guid>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
		storage.Verify(s => s.UpdateNextPoolSendAtAsync(
			settingsId, NoonUtc.AddMinutes(30), It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public void PickNeverSentItemFirst_AndOldestWhenAllWereSent()
	{
		var itemA = new RepostPoolPromoItemDto { Id = Guid.NewGuid(), CaptionVariants = ["A"] };
		var itemB = new RepostPoolPromoItemDto { Id = Guid.NewGuid(), CaptionVariants = ["B"] };
		var itemC = new RepostPoolPromoItemDto { Id = Guid.NewGuid(), CaptionVariants = ["C"] };

		var lastSent = new Dictionary<(Guid, Guid), DateTime>
		{
			[(destinationId, itemA.Id)] = new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc),
			[(destinationId, itemB.Id)] = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)
		};

		var firstPick = RepostPoolWorker.PickPromoItem(
			RepostPoolRepeatMode.CycleLeastRecent, 7, NoonUtc.UtcDateTime,
			lastSent, destinationId, [itemA, itemB, itemC], new HashSet<Guid>());
		firstPick!.Id.ShouldBe(itemC.Id);

		lastSent[(destinationId, itemC.Id)] = new(2026, 12, 20, 11, 0, 0, DateTimeKind.Utc);
		var secondPick = RepostPoolWorker.PickPromoItem(
			RepostPoolRepeatMode.CycleLeastRecent, 7, NoonUtc.UtcDateTime,
			lastSent, destinationId, [itemA, itemB, itemC], new HashSet<Guid>());
		secondPick!.Id.ShouldBe(itemA.Id);
	}

	[Fact]
	public async Task SkipTelegramCall_WhenOncePerChatAndAllItemsAlreadySentToAllChats()
	{
		var campaign = BuildCampaign(
			cachedSavedMessageId: 777,
			poolRepeatMode: RepostPoolRepeatMode.OncePerChat);
		campaign.LastSentByPair[(destinationId, itemId)] = NoonUtc.UtcDateTime.AddHours(-1);

		await sut.ProcessCampaignAsync(campaign, NoonUtc, CancellationToken.None);

		tgMessages.Verify(x => x.GetChatMembershipAsync(
			It.IsAny<Guid>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
		storage.Verify(s => s.CreateLogAsync(
			It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<RepostStatus>(), It.IsAny<RepostLogReason>(),
			It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task MarkItemExhausted_WhenOnceGlobalItemIsSentSuccessfully()
	{
		var campaign = BuildCampaign(
			cachedSavedMessageId: 777,
			poolRepeatMode: RepostPoolRepeatMode.OnceGlobal);
		tgMessages.Setup(x => x.SendNativeFromSavedMessagesAsync(
				sessionId,
				It.IsAny<TelegramPeer>(),
				It.IsAny<string?>(),
				It.Is<IReadOnlyList<int>>(ids => ids.Count == 1 && ids[0] == 777),
				It.IsAny<CancellationToken>(),
				It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<int?>.Success(888));

		await sut.ProcessCampaignAsync(campaign, NoonUtc, CancellationToken.None);

		storage.Verify(s => s.CreateLogAsync(
			itemId, destinationId, RepostStatus.Success, RepostLogReason.None, 888, null,
			It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.MarkPromoItemExhaustedAsync(itemId, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ExhaustAlreadySentItemWithoutTelegram_WhenOnceGlobalMode()
	{
		var campaign = BuildCampaign(
			cachedSavedMessageId: 777,
			poolRepeatMode: RepostPoolRepeatMode.OnceGlobal,
			hasSentSinceReset: true);

		await sut.ProcessCampaignAsync(campaign, NoonUtc, CancellationToken.None);

		storage.Verify(s => s.MarkPromoItemExhaustedAsync(itemId, It.IsAny<CancellationToken>()), Times.Once);
		tgMessages.Verify(x => x.GetChatMembershipAsync(
			It.IsAny<Guid>(), It.IsAny<CancellationToken>(), It.IsAny<bool>()), Times.Never);
	}

	[Fact]
	public void RespectCooldownDays_WhenSelectingPromoItem()
	{
		var itemA = new RepostPoolPromoItemDto { Id = Guid.NewGuid(), CaptionVariants = ["A"] };
		var lastSent = new Dictionary<(Guid, Guid), DateTime>
		{
			[(destinationId, itemA.Id)] = NoonUtc.UtcDateTime.AddDays(-6)
		};

		var tooSoon = RepostPoolWorker.PickPromoItem(
			RepostPoolRepeatMode.CooldownDays, 7, NoonUtc.UtcDateTime,
			lastSent, destinationId, [itemA], new HashSet<Guid>());
		tooSoon.ShouldBeNull();

		lastSent[(destinationId, itemA.Id)] = NoonUtc.UtcDateTime.AddDays(-8);
		var ready = RepostPoolWorker.PickPromoItem(
			RepostPoolRepeatMode.CooldownDays, 7, NoonUtc.UtcDateTime,
			lastSent, destinationId, [itemA], new HashSet<Guid>());
		ready!.Id.ShouldBe(itemA.Id);
	}

	[Fact]
	public async Task SendUsingSavedMessagesCache_WithoutReadingS3()
	{
		var campaign = BuildCampaign(cachedSavedMessageId: 777);
		tgMessages.Setup(x => x.SendNativeFromSavedMessagesAsync(
				sessionId,
				It.IsAny<TelegramPeer>(),
				It.IsAny<string?>(),
				It.Is<IReadOnlyList<int>>(ids => ids.Count == 1 && ids[0] == 777),
				It.IsAny<CancellationToken>(),
				It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<int?>.Success(888));

		await sut.ProcessCampaignAsync(campaign, NoonUtc, CancellationToken.None);

		s3.Verify(x => x.GetObjectAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
			Times.Never);
		storage.Verify(s => s.CreateLogAsync(
			itemId, destinationId, RepostStatus.Success, RepostLogReason.None, 888, null,
			It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ReuploadToSavedMessagesAndRetry_WhenSavedMediaMissing()
	{
		var campaign = BuildCampaign(cachedSavedMessageId: 111);
		tgMessages.Setup(x => x.SendNativeFromSavedMessagesAsync(
				sessionId,
				It.IsAny<TelegramPeer>(),
				It.IsAny<string?>(),
				It.Is<IReadOnlyList<int>>(ids => ids.Count == 1 && ids[0] == 111),
				It.IsAny<CancellationToken>(),
				It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<int?>.Failed(
				TelegramOperationStatus.AccessDenied, "SAVED_MEDIA_MISSING"));
		tgMessages.Setup(x => x.CacheMediaInSavedMessagesAsync(
				sessionId,
				It.IsAny<Stream>(),
				"photo.jpg",
				"image/jpeg",
				false,
				It.IsAny<CancellationToken>(),
				It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<int?>.Success(222));
		tgMessages.Setup(x => x.SendNativeFromSavedMessagesAsync(
				sessionId,
				It.IsAny<TelegramPeer>(),
				It.IsAny<string?>(),
				It.Is<IReadOnlyList<int>>(ids => ids.Count == 1 && ids[0] == 222),
				It.IsAny<CancellationToken>(),
				It.IsAny<bool>()))
			.ReturnsAsync(TelegramOperationResult<int?>.Success(999));

		await sut.ProcessCampaignAsync(campaign, NoonUtc, CancellationToken.None);

		storage.Verify(s => s.RemoveMediaCacheAsync(
			It.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(fileId)),
			sessionId,
			It.IsAny<CancellationToken>()), Times.Once);
		s3.Verify(x => x.GetObjectAsync("bucket", "repost-media/file-1", It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.UpsertMediaCacheAsync(fileId, sessionId, 222, It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.CreateLogAsync(
			itemId, destinationId, RepostStatus.Success, RepostLogReason.None, 999, null,
			It.IsAny<CancellationToken>()), Times.Once);
	}

	private RepostPoolCampaignDto BuildCampaign(
		TimeOnly? activeStart = null,
		TimeOnly? activeEnd = null,
		int? maxSessionPostsPerDay = null,
		int sessionPostsToday = 0,
		int? cachedSavedMessageId = null,
		RepostPoolRepeatMode poolRepeatMode = RepostPoolRepeatMode.CycleLeastRecent,
		int poolRepeatCooldownDays = 7,
		bool hasSentSinceReset = false
	) => new()
	{
		RepostSettingsId = settingsId,
		TelegramSessionId = sessionId,
		PoolIntervalMinMinutes = 15,
		PoolIntervalMaxMinutes = 15,
		PoolRepeatMode = poolRepeatMode,
		PoolRepeatCooldownDays = poolRepeatCooldownDays,
		ActiveHoursStart = activeStart ?? new TimeOnly(9, 0),
		ActiveHoursEnd = activeEnd ?? new TimeOnly(22, 0),
		TimeZoneId = "UTC",
		MaxSessionPostsPerDay = maxSessionPostsPerDay,
		SessionPostsToday = sessionPostsToday,
		Destinations =
		[
			new RepostPoolDestinationDto
			{
				Id = destinationId,
				ChatId = ChatId
			}
		],
		PromoItems =
		[
			new RepostPoolPromoItemDto
			{
				Id = itemId,
				CaptionVariants = ["Промо текст"],
				HasSentSinceReset = hasSentSinceReset,
				Files =
				[
					new RepostPoolPromoFileDto
					{
						Id = fileId,
						ContentType = "image/jpeg",
						FileName = "photo.jpg",
						S3Key = "repost-media/file-1",
						IsVideo = false,
						Order = 0,
						CachedSavedMessageId = cachedSavedMessageId
					}
				]
			}
		]
	};

	private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => utcNow;
	}
}
