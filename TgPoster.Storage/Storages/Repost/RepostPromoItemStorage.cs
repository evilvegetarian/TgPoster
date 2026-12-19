using Microsoft.EntityFrameworkCore;
using TgPoster.API.Domain.UseCases.Repost.CreateRepostPromoItem;
using TgPoster.API.Domain.UseCases.Repost.DeleteRepostPromoItem;
using TgPoster.API.Domain.UseCases.Repost.GetRepostPromoFile;
using TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;
using TgPoster.API.Domain.UseCases.Repost.UpdateRepostPromoItem;
using TgPoster.Storage.Data;
using TgPoster.Storage.Data.Entities;
using TgPoster.Storage.Data.Enum;

namespace TgPoster.Storage.Storages.Repost;

internal sealed class RepostPromoItemStorage(PosterContext context, GuidFactory guidFactory)
	: ICreateRepostPromoItemStorage,
		IUpdateRepostPromoItemStorage,
		IDeleteRepostPromoItemStorage,
		IGetRepostPromoFileStorage
{
	public Task<bool> SettingsExistsAsync(Guid repostSettingsId, Guid userId, CancellationToken ct) =>
		context.Set<RepostSettings>().AnyAsync(x => x.Id == repostSettingsId && x.UserId == userId, ct);

	public async Task<RepostPromoItemDto> CreateAsync(
		Guid repostSettingsId,
		string[] captionVariants,
		IReadOnlyList<NewPromoFileRecord> files,
		CancellationToken ct
	)
	{
		var itemId = guidFactory.New();
		var item = new RepostPromoItem
		{
			Id = itemId,
			RepostSettingsId = repostSettingsId,
			IsActive = true,
			CaptionVariants = captionVariants,
			Files = files
				.Select(f => new RepostPromoFile
				{
					Id = f.Id,
					RepostPromoItemId = itemId,
					FileType = f.IsVideo ? FileTypes.Video : FileTypes.Photo,
					ContentType = f.ContentType,
					FileName = f.FileName,
					S3Key = f.S3Key,
					Order = f.Order
				})
				.ToList()
		};

		await context.RepostPromoItems.AddAsync(item, ct);
		await context.SaveChangesAsync(ct);

		return new RepostPromoItemDto
		{
			Id = item.Id,
			IsActive = item.IsActive,
			CaptionVariants = item.CaptionVariants.ToList(),
			SentCount = 0,
			Created = item.Created ?? DateTimeOffset.UtcNow,
			Files = item.Files
				.OrderBy(f => f.Order)
				.Select(f => new RepostPromoFileDto
				{
					Id = f.Id,
					FileType = f.FileType.ToString(),
					ContentType = f.ContentType,
					FileName = f.FileName,
					Order = f.Order
				})
				.ToList()
		};
	}

	public Task<RepostPromoItemState?> GetStateAsync(Guid id, Guid userId, CancellationToken ct) =>
		context.RepostPromoItems
			.Where(x => x.Id == id && x.RepostSettings.UserId == userId)
			.Select(x => new RepostPromoItemState(x.Files.Any(), x.IsActive, x.IsExhausted))
			.FirstOrDefaultAsync(ct);

	public async Task UpdateAsync(
		Guid id,
		bool isActive,
		string[] captionVariants,
		bool resetRepeatHistory,
		CancellationToken ct
	)
	{
		var item = await context.RepostPromoItems.FirstAsync(x => x.Id == id, ct);
		item.IsActive = isActive;
		item.CaptionVariants = captionVariants;
		if (resetRepeatHistory)
		{
			item.IsExhausted = false;
			item.HistoryResetAt = DateTime.UtcNow;
		}

		await context.SaveChangesAsync(ct);
	}

	public async Task<List<string>?> GetFileS3KeysAsync(Guid id, Guid userId, CancellationToken ct)
	{
		var item = await context.RepostPromoItems
			.Where(x => x.Id == id && x.RepostSettings.UserId == userId)
			.Select(x => new { Keys = x.Files.Select(f => f.S3Key).ToList() })
			.FirstOrDefaultAsync(ct);

		return item?.Keys;
	}

	public async Task DeleteAsync(Guid id, CancellationToken ct)
	{
		var item = await context.RepostPromoItems.FirstAsync(x => x.Id == id, ct);
		context.RepostPromoItems.Remove(item);
		await context.SaveChangesAsync(ct);
	}

	public Task<RepostPromoFileMetadata?> GetFileMetadataAsync(Guid fileId, CancellationToken ct) =>
		context.RepostPromoFiles
			.Where(x => x.Id == fileId)
			.Select(x => new RepostPromoFileMetadata(
				x.PromoItem.RepostSettings.UserId,
				x.S3Key,
				x.ContentType,
				x.FileName))
			.FirstOrDefaultAsync(ct);
}
