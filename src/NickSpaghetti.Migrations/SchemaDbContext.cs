using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NickSpaghetti.Migrations;

public sealed class SchemaDbContext(DbContextOptions<SchemaDbContext> options) : DbContext(options)
{
    public DbSet<PostEntity> Posts => Set<PostEntity>();
    public DbSet<ProjectEntity> Projects => Set<ProjectEntity>();
    public DbSet<TagEntity> Tags => Set<TagEntity>();
    public DbSet<PostTagEntity> PostTags => Set<PostTagEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<PostEntity>(entity =>
        {
            entity.ToTable("posts");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasMaxLength(12);
            entity.Property(e => e.Slug).HasColumnName("slug").IsRequired();
            entity.Property(e => e.Title).HasColumnName("title").IsRequired();
            entity.Property(e => e.Summary).HasColumnName("summary").IsRequired();
            entity.Property(e => e.BodyMarkdown).HasColumnName("body_markdown").IsRequired();
            entity.Property(e => e.Category).HasColumnName("category").IsRequired();
            entity.Property(e => e.CoverImageUrl).HasColumnName("cover_image_url");
            entity.Property(e => e.PublishedAt).HasColumnName("published_at");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
            entity.Property(e => e.IsPublished).HasColumnName("is_published").IsRequired();
            entity.Property(e => e.IsDeleted).HasColumnName("is_deleted").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");

            entity.HasIndex(e => e.Slug).IsUnique();
            entity.HasIndex(e => new { e.IsDeleted, e.IsPublished, e.PublishedAt });
            entity.HasIndex(e => new { e.IsDeleted, e.IsPublished, e.Category, e.PublishedAt });
            entity.HasIndex(e => new { e.IsDeleted, e.UpdatedAt });
            entity.HasIndex(e => new { e.IsDeleted, e.IsPublished, e.UpdatedAt });
            entity.HasIndex(e => new { e.IsDeleted, e.Category });
        });

        modelBuilder.Entity<ProjectEntity>(entity =>
        {
            entity.ToTable("projects");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasMaxLength(12);
            entity.Property(e => e.Slug).HasColumnName("slug").IsRequired();
            entity.Property(e => e.Name).HasColumnName("name").IsRequired();
            entity.Property(e => e.Tagline).HasColumnName("tagline").IsRequired();
            entity.Property(e => e.DescriptionMarkdown).HasColumnName("description_markdown").IsRequired();
            entity.Property(e => e.RepoUrl).HasColumnName("repo_url");
            entity.Property(e => e.LiveUrl).HasColumnName("live_url");
            entity.Property(e => e.Category).HasColumnName("category").IsRequired();
            entity.Property(e => e.TechTagsJson).HasColumnName("tech_tags_json").IsRequired();
            entity.Property(e => e.FeaturedOrder).HasColumnName("featured_order").IsRequired();
            entity.Property(e => e.CoverImageUrl).HasColumnName("cover_image_url");
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
            entity.Property(e => e.IsPublished).HasColumnName("is_published").IsRequired();
            entity.Property(e => e.IsDeleted).HasColumnName("is_deleted").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");

            entity.HasIndex(e => e.Slug).IsUnique();
            entity.HasIndex(e => new { e.IsDeleted, e.IsPublished, e.FeaturedOrder, e.Name });
            entity.HasIndex(e => new { e.IsDeleted, e.IsPublished, e.Category, e.FeaturedOrder, e.Name });
            entity.HasIndex(e => new { e.IsDeleted, e.Category });
        });

        modelBuilder.Entity<TagEntity>(entity =>
        {
            entity.ToTable("tags");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id").HasMaxLength(12);
            entity.Property(e => e.Name).HasColumnName("name").IsRequired();
            entity.Property(e => e.Slug).HasColumnName("slug").IsRequired();
            entity.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(e => e.UpdatedAt).HasColumnName("updated_at").IsRequired();
            entity.Property(e => e.IsDeleted).HasColumnName("is_deleted").HasDefaultValue(false).IsRequired();
            entity.Property(e => e.DeletedAt).HasColumnName("deleted_at");

            entity.HasIndex(e => e.Slug).IsUnique();
            entity.HasIndex(e => e.IsDeleted);
        });

        modelBuilder.Entity<PostTagEntity>(entity =>
        {
            entity.ToTable("post_tags");
            entity.HasKey(e => new { e.PostId, e.TagId });
            entity.Property(e => e.PostId).HasColumnName("post_id").HasMaxLength(12);
            entity.Property(e => e.TagId).HasColumnName("tag_id").HasMaxLength(12);

            entity.HasOne<PostEntity>()
                .WithMany()
                .HasForeignKey(e => e.PostId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<TagEntity>()
                .WithMany()
                .HasForeignKey(e => e.TagId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}

internal sealed class SchemaDbContextFactory : IDesignTimeDbContextFactory<SchemaDbContext>
{
    public SchemaDbContext CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<SchemaDbContext> optionsBuilder = new();
        optionsBuilder.UseSqlite("Data Source=migrations-design.db");
        return new SchemaDbContext(optionsBuilder.Options);
    }
}
