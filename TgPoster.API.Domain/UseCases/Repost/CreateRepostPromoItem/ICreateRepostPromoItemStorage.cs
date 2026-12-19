using TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;

namespace TgPoster.API.Domain.UseCases.Repost.CreateRepostPromoItem;

public sealed record NewPromoFileRecord(
	Guid Id,
	bool IsVideo,
	string ContentType,
	string FileName,
	string S3Key,
	int Order);

public interface ICreateRepostPromoItemStorage
{
	/// <summary>
	/// Проверяет, что кампания репоста существует и принадлежит пользователю
	/// </summary>
	/// <param name="repostSettingsId"></param>
	/// <param name="userId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<bool> SettingsExistsAsync(Guid repostSettingsId, Guid userId, CancellationToken ct);

	/// <summary>
	/// Создаёт креатив и записи о его медиафайлах в БД
	/// </summary>
	/// <param name="repostSettingsId"></param>
	/// <param name="captionVariants"></param>
	/// <param name="files"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<RepostPromoItemDto> CreateAsync(
		Guid repostSettingsId,
		string[] captionVariants,
		IReadOnlyList<NewPromoFileRecord> files,
		CancellationToken ct
	);
}
