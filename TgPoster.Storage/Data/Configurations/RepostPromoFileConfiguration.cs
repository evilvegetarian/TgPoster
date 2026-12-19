using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class RepostPromoFileConfiguration : BaseEntityConfiguration<RepostPromoFile>
{
	public override void Configure(EntityTypeBuilder<RepostPromoFile> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.RepostPromoItemId)
			.IsRequired();

		builder.Property(x => x.FileType)
			.HasConversion<string>()
			.HasMaxLength(50)
			.IsRequired();

		builder.Property(x => x.ContentType)
			.HasMaxLength(128)
			.IsRequired();

		builder.Property(x => x.FileName)
			.HasMaxLength(256)
			.IsRequired();

		builder.Property(x => x.S3Key)
			.HasMaxLength(512)
			.IsRequired();

		builder.HasIndex(x => x.RepostPromoItemId);

		builder.HasOne(x => x.PromoItem)
			.WithMany(x => x.Files)
			.HasForeignKey(x => x.RepostPromoItemId)
			.OnDelete(DeleteBehavior.Cascade);

		builder.HasMany(x => x.MediaCaches)
			.WithOne(x => x.PromoFile)
			.HasForeignKey(x => x.RepostPromoFileId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}
