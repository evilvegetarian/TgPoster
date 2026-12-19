using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shared.Enums;
using Shouldly;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Internal;
using TgPoster.Telegram.Models;
using TL;
using WTelegram;

namespace Shared.Tests.Telegram;

public sealed class TelegramProfileServiceShould
{
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Mock<ITelegramSessionAlertService> alerts = new();
	private readonly TelegramProfileService sut;

	public TelegramProfileServiceShould()
	{
		sut = new TelegramProfileService(
			new MissingClientResolver(),
			alerts.Object,
			NullLogger<TelegramProfileService>.Instance);
	}

	[Fact]
	public async Task ReturnValue_WhenActionSucceeds()
	{
		var result = await sut.ExecuteCoreAsync(sessionId, "test", () => Task.FromResult(42), CancellationToken.None);

		result.ShouldBe(42);
		alerts.VerifyNoOtherCalls();
	}

	[Theory]
	[InlineData("ABOUT_TOO_LONG", "Описание «О себе» превышает допустимую длину")]
	[InlineData("FIRSTNAME_INVALID", "Некорректное имя")]
	[InlineData("LASTNAME_INVALID", "Некорректная фамилия")]
	[InlineData("PUBLIC_BROADCAST_EXPECTED", "публичный канал")]
	[InlineData("CHAT_ADMIN_REQUIRED", "владельцем канала")]
	[InlineData("CHANNEL_PRIVATE", "недоступен")]
	[InlineData("PHOTO_CROP_SIZE_SMALL", "слишком маленькое")]
	[InlineData("PHOTO_EXT_INVALID", "Неподдерживаемый формат")]
	public async Task MapRpcError_ToTelegramProfileException(string rpcError, string expectedFragment)
	{
		var ex = await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.ExecuteCoreAsync<int>(
				sessionId,
				"test",
				() => Task.FromException<int>(new RpcException(400, rpcError)),
				CancellationToken.None));

		ex.Message.ShouldContain(expectedFragment);
		alerts.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task NotifyFloodWait_WhenTelegramRateLimits()
	{
		var ex = await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.ExecuteCoreAsync<int>(
				sessionId,
				"test",
				() => Task.FromException<int>(new RpcException(420, "FLOOD_WAIT", 120)),
				CancellationToken.None));

		ex.Message.ShouldContain("2 мин");
		alerts.Verify(
			x => x.NotifyAsync(sessionId, TelegramSessionProblem.FloodWait, "FLOOD_WAIT 120 сек.", CancellationToken.None),
			Times.Once);
	}

	[Theory]
	[InlineData(401, "SESSION_REVOKED")]
	[InlineData(400, "AUTH_KEY_UNREGISTERED")]
	[InlineData(400, "SESSION_EXPIRED")]
	public async Task NotifyAuthorizationRevoked_WhenSessionIsInvalid(int code, string rpcError)
	{
		var ex = await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.ExecuteCoreAsync<int>(
				sessionId,
				"test",
				() => Task.FromException<int>(new RpcException(code, rpcError)),
				CancellationToken.None));

		ex.Message.ShouldContain("недействительна");
		alerts.Verify(
			x => x.NotifyAsync(sessionId, TelegramSessionProblem.AuthorizationRevoked, rpcError, CancellationToken.None),
			Times.Once);
	}

	[Fact]
	public async Task DistinguishInternalTimeoutFromCallerCancellation()
	{
		var timeoutException = await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.ExecuteCoreAsync<int>(
				sessionId,
				"test",
				() => Task.FromException<int>(new OperationCanceledException()),
				CancellationToken.None));

		using var cts = new CancellationTokenSource();
		cts.Cancel();

		await Should.ThrowAsync<OperationCanceledException>(() =>
			sut.ExecuteCoreAsync<int>(
				sessionId,
				"test",
				() => Task.FromException<int>(new OperationCanceledException(cts.Token)),
				cts.Token));

		timeoutException.Message.ShouldContain("время ожидания");
	}

	[Fact]
	public async Task ThrowTelegramAuthSessionNotFoundException_WhenResolverHasNoClient()
	{
		await Should.ThrowAsync<TelegramAuthSessionNotFoundException>(() =>
			sut.GetProfileAsync(sessionId, CancellationToken.None));

		alerts.VerifyNoOtherCalls();
	}

	private sealed class MissingClientResolver : ITelegramClientResolver
	{
		public Task<Client?> GetClientAsync(Guid sessionId, CancellationToken ct = default) =>
			Task.FromResult<Client?>(null);

		public Task<Client?> GetClientAsync(TelegramSessionPurpose purpose, CancellationToken ct = default) =>
			Task.FromResult<Client?>(null);
	}
}
