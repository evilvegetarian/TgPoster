namespace TgPoster.API.Domain.UseCases.Repost.UpdateRepostPromoItem;

public sealed record RepostPromoItemState(bool HasFiles, bool IsActive = true, bool IsExhausted = false);

public interface IUpdateRepostPromoItemStorage
{
	/// <summary>
	/// Возвращает сведения о креативе пула, если он принадлежит пользователю
	/// </summary>
	/// <param name="id"></param>
	/// <param name="userId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<RepostPromoItemState?> GetStateAsync(Guid id, Guid userId, CancellationToken ct);

	/// <summary>
	/// Обновляет активность, варианты подписи и при необходимости сбрасывает историю повторов креатива
	/// </summary>
	/// <param name="id"></param>
	/// <param name="isActive"></param>
	/// <param name="captionVariants"></param>
	/// <param name="resetRepeatHistory"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task UpdateAsync(Guid id, bool isActive, string[] captionVariants, bool resetRepeatHistory, CancellationToken ct);
}
