using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class RepostPromoMediaCacheConfiguration : BaseEntityConfiguration<RepostPromoMediaCache>
{
	public override void Configure(EntityTypeBuilder<RepostPromoMediaCache> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.RepostPromoFileId)
			.IsRequired();

		builder.Property(x => x.TelegramSessionId)
			.IsRequired();

		builder.Property(x => x.SavedMessageId)
			.IsRequired();

		builder.HasIndex(x => new { x.RepostPromoFileId, x.TelegramSessionId })
			.IsUnique()
			.HasFilter("\"Deleted\" IS NULL");

		builder.HasOne(x => x.PromoFile)
			.WithMany(x => x.MediaCaches)
			.HasForeignKey(x => x.RepostPromoFileId)
			.OnDelete(DeleteBehavior.Cascade);

		builder.HasOne(x => x.TelegramSession)
			.WithMany()
			.HasForeignKey(x => x.TelegramSessionId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}
