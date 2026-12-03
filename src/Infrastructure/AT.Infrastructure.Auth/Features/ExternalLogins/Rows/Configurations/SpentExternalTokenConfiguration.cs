using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Infrastructure.Auth.Features.ExternalLogins.Rows.Configurations;

internal sealed class SpentExternalTokenConfiguration : IEntityTypeConfiguration<SpentExternalTokenRecord>
{
    internal const string TableName = "SpentExternalTokens";

    internal const int TokenHashLength = 43;

    public void Configure(EntityTypeBuilder<SpentExternalTokenRecord> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable(TableName, AuthDbContext.IdentitySchema);

        builder.HasKey(token => token.TokenHash);

        builder.Property(token => token.TokenHash)
            .HasMaxLength(TokenHashLength)
            .IsFixedLength();

        builder.HasIndex(token => token.ExpiresAt);
    }
}
