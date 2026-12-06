using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class RepostSettingsConfiguration : BaseEntityConfiguration<RepostSettings>
{
	public override void Configure(EntityTypeBuilder<RepostSettings> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.ScheduleId)
			.IsRequired();

		builder.Property(x => x.TelegramSessionId)
			.IsRequired();

		builder.Property(x => x.IsActive)
			.HasDefaultValue(true);

		builder.Property(x => x.DefaultDelayMinSeconds)
			.HasDefaultValue(0);

		builder.Property(x => x.DefaultDelayMaxSeconds)
			.HasDefaultValue(0);

		builder.Property(x => x.DefaultRepostEveryNth)
			.HasDefaultValue(1);

		builder.Property(x => x.DefaultSkipProbability)
			.HasDefaultValue(0);

		builder.Property(x => x.DefaultDropAuthor)
			.HasDefaultValue(false);

		builder.Property(x => x.DefaultDropMediaCaptions)
			.HasDefaultValue(false);

		builder.HasOne(x => x.Schedule)
			.WithMany(x => x.RepostSettings)
			.HasForeignKey(x => x.ScheduleId)
			.OnDelete(DeleteBehavior.Cascade);

		builder.HasOne(x => x.TelegramSession)
			.WithMany()
			.HasForeignKey(x => x.TelegramSessionId)
			.OnDelete(DeleteBehavior.Restrict);

		builder.HasMany(x => x.Destinations)
			.WithOne(x => x.RepostSettings)
			.HasForeignKey(x => x.RepostSettingsId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}