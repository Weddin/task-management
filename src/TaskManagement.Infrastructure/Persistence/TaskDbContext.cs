using Microsoft.EntityFrameworkCore;
using TaskManagement.Core.Entities;

namespace TaskManagement.Infrastructure.Persistence;

/// <summary>
/// EF Core database context for the task management service.
/// </summary>
public class TaskDbContext : DbContext
{
    /// <summary>
    /// Initializes the context.
    /// </summary>
    /// <param name="options">EF Core options supplied by the composition root.</param>
    public TaskDbContext(DbContextOptions<TaskDbContext> options)
        : base(options)
    {
    }

    /// <summary>Task aggregates.</summary>
    public DbSet<TaskItem> Tasks => Set<TaskItem>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var task = modelBuilder.Entity<TaskItem>();

        task.ToTable("tasks");
        task.HasKey(item => item.Id);

        task.Property(item => item.Title)
            .HasMaxLength(TaskItem.MaxTitleLength)
            .IsRequired();

        task.Property(item => item.Description)
            .HasMaxLength(TaskItem.MaxDescriptionLength)
            .IsRequired();

        task.Property(item => item.Status)
            .HasConversion<int>()
            .IsRequired();

        task.Property(item => item.UserId)
            .IsRequired();

        task.Property(item => item.CreatedAt)
            .IsRequired();

        task.Property(item => item.UpdatedAt)
            .IsRequired();

        // Optimistic concurrency: the entity version is bumped by the domain on every change.
        task.Property(item => item.Version)
            .IsConcurrencyToken()
            .IsRequired();

        task.HasIndex(item => item.UserId);
        task.HasIndex(item => new { item.UserId, item.CreatedAt });
    }
}
