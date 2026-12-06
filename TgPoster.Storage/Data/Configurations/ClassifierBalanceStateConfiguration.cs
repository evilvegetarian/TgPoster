using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class ClassifierBalanceStateConfiguration : BaseEntityConfiguration<ClassifierBalanceState>
{
	public override void Configure(EntityTypeBuilder<ClassifierBalanceState> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.Label).HasMaxLength(256);
		builder.Property(x => x.LimitReset).HasMaxLength(64);
		builder.Property(x => x.LastError).HasMaxLength(1000);
		builder.Property(x => x.LimitUsd).HasPrecision(12, 6);
		builder.Property(x => x.LimitRemainingUsd).HasPrecision(12, 6);
		builder.Property(x => x.UsageUsd).HasPrecision(12, 6);
		builder.Property(x => x.UsageDailyUsd).HasPrecision(12, 6);
		builder.Property(x => x.UsageWeeklyUsd).HasPrecision(12, 6);
		builder.Property(x => x.UsageMonthlyUsd).HasPrecision(12, 6);
	}
}
