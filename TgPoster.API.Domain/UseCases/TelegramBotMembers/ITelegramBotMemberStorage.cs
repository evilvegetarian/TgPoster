namespace TgPoster.API.Domain.UseCases.TelegramBotMembers;

public interface ITelegramBotMemberStorage
{
	Task<TelegramBotOwnerInfo?> GetBotOwnerInfoAsync(Guid botId, Guid userId, CancellationToken ct);
	Task UpdateBotUsernameAsync(Guid botId, string username, CancellationToken ct);
	Task<List<TelegramBotMemberData>> GetMembersAsync(Guid botId, CancellationToken ct);
	Task<TelegramBotMemberData?> GetMemberAsync(Guid botId, Guid memberId, CancellationToken ct);
	Task<bool> MemberChatExistsAsync(Guid botId, long chatId, CancellationToken ct);
	Task<bool> AllSchedulesBelongToBotAsync(Guid botId, Guid userId, IReadOnlyCollection<Guid> scheduleIds, CancellationToken ct);
	Task<Guid> CreateMemberAsync(CreateTelegramBotMemberData data, CancellationToken ct);
	Task UpdateMemberAsync(UpdateTelegramBotMemberData data, CancellationToken ct);
	Task RegenerateInviteAsync(Guid memberId, string inviteToken, DateTimeOffset inviteExpiresAt, bool resetTelegramBinding, CancellationToken ct);
	Task DeleteMemberAsync(Guid memberId, CancellationToken ct);
}
