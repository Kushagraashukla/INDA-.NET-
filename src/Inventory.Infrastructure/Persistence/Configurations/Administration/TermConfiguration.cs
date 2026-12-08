using Inventory.Domain.Modules.Administration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations.Administration;

/// <summary>T02 <c>adm_term</c> (DATABASE_DESIGN §4.1).</summary>
internal sealed class TermConfiguration : IEntityTypeConfiguration<Term>
{
    public void Configure(EntityTypeBuilder<Term> builder)
    {
        builder.ToTable("adm_term");

        builder.HasGuidPrimaryKey(e => e.Id);

        builder.Property(e => e.TermKey)
            .HasColumnName("term_key")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.LanguageCode)
            .HasColumnName("language_code")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.Property(e => e.TermText)
            .HasColumnName("term_text")
            .HasColumnType("TEXT")
            .IsRequired();

        builder.HasRowVersion(e => e.RowVersion);

        builder.HasCodeCheck("language_code", TermLanguages.All);

        builder.HasIndex(e => new { e.TermKey, e.LanguageCode })
            .IsUnique()
            .HasDatabaseName("ux_adm_term_term_key_language_code");
    }
}
