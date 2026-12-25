using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.UseCases.TelegramBots.ListTelegramBot;
using TgPoster.Storage.Data;

namespace TgPoster.Storage.Storages;

internal sealed class ListTelegramBotStorage(PosterContext context) : IListTelegramBotStorage
{
	public Task<List<TelegramBotResponse>> GetTelegramBotListAsync(Guid userId, CancellationToken ct)
	{
		return context.TelegramBots
			.Where(x => x.OwnerId == userId)
			.Select(x => new TelegramBotResponse
			{
				Id = x.Id,
				Name = x.Name,
				Username = x.Username,
				MembersCount = x.Members.Count
			}).ToListAsync(ct);
	}

	public Task<bool> BelongsToUserAsync(Guid userId, Guid botId, CancellationToken ct)
	{
		return context.TelegramBots
			.AnyAsync(x => x.Id == botId && x.OwnerId == userId, ct);
	}
}
