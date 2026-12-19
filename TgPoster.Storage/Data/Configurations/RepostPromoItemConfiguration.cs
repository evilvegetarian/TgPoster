using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class RepostPromoItemConfiguration : BaseEntityConfiguration<RepostPromoItem>
{
	public override void Configure(EntityTypeBuilder<RepostPromoItem> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.RepostSettingsId)
			.IsRequired();

		builder.Property(x => x.IsActive)
			.HasDefaultValue(true);

		builder.Property(x => x.IsExhausted)
			.HasDefaultValue(false);

		builder.Property(x => x.HistoryResetAt)
			.IsRequired(false);

		builder.Property(x => x.CaptionVariants)
			.HasDefaultValueSql("'{}'::text[]")
			.IsRequired();

		builder.HasIndex(x => x.RepostSettingsId);

		builder.HasOne(x => x.RepostSettings)
			.WithMany(x => x.PromoItems)
			.HasForeignKey(x => x.RepostSettingsId)
			.OnDelete(DeleteBehavior.Cascade);

		builder.HasMany(x => x.Files)
			.WithOne(x => x.PromoItem)
			.HasForeignKey(x => x.RepostPromoItemId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}
