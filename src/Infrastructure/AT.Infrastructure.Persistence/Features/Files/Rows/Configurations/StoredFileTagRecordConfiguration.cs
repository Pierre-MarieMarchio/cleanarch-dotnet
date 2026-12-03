using AppTemplate.Domain.Common.Tagging;
using AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Infrastructure.Persistence.Features.Files.Rows.Configurations;

internal sealed class StoredFileTagRecordConfiguration : IEntityTypeConfiguration<StoredFileTagRecord>
{
    public void Configure(EntityTypeBuilder<StoredFileTagRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("StoredFileTags", StoredFileRecordConfiguration.Schema);

        builder.HasKey(tag => new { tag.StoredFileId, tag.Value });

        builder.Property(tag => tag.Value)
            .HasMaxLength(Tag.MaxLength)
            .IsRequired();
    }
}
