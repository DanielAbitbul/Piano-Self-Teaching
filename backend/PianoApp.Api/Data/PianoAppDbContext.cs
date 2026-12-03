
using Microsoft.EntityFrameworkCore;
using PianoApp.Api.Models;

namespace PianoApp.Api.Data;

public class PianoAppDbContext : DbContext
{
    public PianoAppDbContext(DbContextOptions<PianoAppDbContext> options)
        : base(options)
    {
    }

    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<Slide> Slides => Set<Slide>();
    public DbSet<SlideElement> SlideElements => Set<SlideElement>();
    public DbSet<Exercise> Exercises => Set<Exercise>();
    public DbSet<ExerciseSet> ExerciseSets => Set<ExerciseSet>();
    public DbSet<ExerciseSetItem> ExerciseSetItems => Set<ExerciseSetItem>();
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<ExerciseTopic> ExerciseTopics => Set<ExerciseTopic>();
    public DbSet<ExerciseAttempt> ExerciseAttempts => Set<ExerciseAttempt>();
    public DbSet<LessonCompletion> LessonCompletions => Set<LessonCompletion>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Lesson>()
            .HasOne(lesson => lesson.Course)
            .WithMany(course => course.Lessons)
            .HasForeignKey(lesson => lesson.CourseId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Slide>()
            .HasOne(slide => slide.Lesson)
            .WithMany(lesson => lesson.Slides)
            .HasForeignKey(slide => slide.LessonId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SlideElement>(entity =>
        {
            entity.HasOne(slideElement => slideElement.Slide)
                .WithMany(slide => slide.Elements)
                .HasForeignKey(slideElement => slideElement.SlideId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.Property(slideElement => slideElement.Content)
                .HasColumnType("jsonb")
                .IsRequired();
        });

        modelBuilder.Entity<ExerciseSet>(entity =>
        {
            entity.HasIndex(x => x.LessonId).IsUnique();
            entity.HasOne(x => x.Lesson).WithOne(x => x.ExerciseSet).HasForeignKey<ExerciseSet>(x => x.LessonId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ExerciseSetItem>(entity =>
        {
            entity.HasKey(x => new { x.ExerciseSetId, x.ExerciseId });
            entity.HasIndex(x => new { x.ExerciseSetId, x.Order }).IsUnique();
            entity.HasOne(x => x.ExerciseSet).WithMany(x => x.Items).HasForeignKey(x => x.ExerciseSetId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Exercise).WithMany(x => x.ExerciseSetItems).HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ExerciseTopic>(entity =>
        {
            entity.HasKey(x => new { x.ExerciseId, x.TopicId });
            entity.HasOne(x => x.Exercise).WithMany(x => x.Topics).HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Topic).WithMany(x => x.Exercises).HasForeignKey(x => x.TopicId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<Exercise>(entity =>
        {
            entity.Property(x => x.PresentationData).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb").IsRequired();
            entity.Property(x => x.EvaluationData).HasColumnType("jsonb").IsRequired();
        });
        modelBuilder.Entity<ExerciseAttempt>(entity =>
        {
            entity.Property(x => x.SubmittedAnswer).HasColumnType("jsonb").IsRequired();
            entity.HasIndex(x => new { x.UserId, x.ExerciseId, x.Origin });
            entity.HasOne(x => x.Exercise).WithMany(x => x.Attempts).HasForeignKey(x => x.ExerciseId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LessonCompletion>(entity =>
        {
            entity.HasKey(x => new { x.UserId, x.LessonId });
            entity.HasOne(x => x.Lesson).WithMany(x => x.Completions).HasForeignKey(x => x.LessonId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
