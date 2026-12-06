using Extratag.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Extratag.Core.Persistence;

/// <summary>Mapeamento do domínio para o SQLite via Entity Framework Core.</summary>
public sealed class LedgerDbContext(DbContextOptions<LedgerDbContext> options) : DbContext(options)
{
    public DbSet<Transaction> Transactions => Set<Transaction>();

    public DbSet<Tag> Tags => Set<Tag>();

    public DbSet<TagRule> TagRules => Set<TagRule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.HasIndex(t => t.Fingerprint).IsUnique();
            entity.HasIndex(t => t.Date);
            entity.Property(t => t.Description).HasMaxLength(500);
            entity.Property(t => t.SourceFile).HasMaxLength(260);
            entity.Ignore(t => t.IsExpense);

            // Muitos-para-muitos: o EF cria a tabela de junção "TransactionTag" sozinho.
            entity.HasMany(t => t.Tags).WithMany(t => t.Transactions).UsingEntity("TransactionTag");
        });

        modelBuilder.Entity<Tag>(entity =>
        {
            // NOCASE: "mercado" e "Mercado" são a mesma etiqueta.
            entity.Property(t => t.Name).HasMaxLength(60).UseCollation("NOCASE");
            entity.HasIndex(t => t.Name).IsUnique();
        });

        modelBuilder.Entity<TagRule>(entity =>
        {
            entity.Property(r => r.Pattern).HasMaxLength(120);
            entity.HasIndex(r => new { r.Pattern, r.TagId }).IsUnique();
            entity.HasOne(r => r.Tag).WithMany().HasForeignKey(r => r.TagId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
