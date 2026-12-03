using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using PianoApp.Api.Data;
using PianoApp.Api.DTOs;
using PianoApp.Api.Interfaces;
using PianoApp.Api.Models;

namespace PianoApp.Api.Services;

public class LessonService : ILessonService
{
    private readonly PianoAppDbContext _context;

    public LessonService(PianoAppDbContext context)
    {
        _context = context;
    }

    public async Task<List<LessonDto>> GetAllLessonsAsync(string userId)
    {
        var lessons = await _context.Lessons
            .AsNoTracking()
            .OrderBy(lesson => lesson.Order)
            .Include(lesson => lesson.Slides)
                .ThenInclude(slide => slide.Elements)
            .Include(lesson => lesson.ExerciseSet)
                .ThenInclude(set => set!.Items)
                    .ThenInclude(item => item.Exercise)
            .ToListAsync();

        var completedLessonIds = await GetCompletedLessonIdsAsync(userId, lessons.Select(lesson => lesson.Id));
        return lessons.Select(lesson => ToDto(lesson, completedLessonIds.Contains(lesson.Id))).ToList();
    }

    public async Task<LessonDto?> GetLessonByIdAsync(int id, string userId)
    {
        var lesson = await _context.Lessons
            .AsNoTracking()
            .Where(lesson => lesson.Id == id)
            .Include(lesson => lesson.Slides)
                .ThenInclude(slide => slide.Elements)
            .Include(lesson => lesson.ExerciseSet)
                .ThenInclude(set => set!.Items)
                    .ThenInclude(item => item.Exercise)
            .FirstOrDefaultAsync();

        if (lesson is null) return null;
        var isCompleted = await _context.LessonCompletions.AnyAsync(completion => completion.UserId == userId && completion.LessonId == lesson.Id);
        return ToDto(lesson, isCompleted);
    }

    public async Task<List<LessonDto>> GetLessonsByCourseIdAsync(int courseId, string userId)
    {
        var lessons = await _context.Lessons
            .AsNoTracking()
            .Where(lesson => lesson.CourseId == courseId)
            .OrderBy(lesson => lesson.Order)
            .Include(lesson => lesson.Slides)
                .ThenInclude(slide => slide.Elements)
            .Include(lesson => lesson.ExerciseSet)
                .ThenInclude(set => set!.Items)
                    .ThenInclude(item => item.Exercise)
            .ToListAsync();

        var completedLessonIds = await GetCompletedLessonIdsAsync(userId, lessons.Select(lesson => lesson.Id));
        return lessons.Select(lesson => ToDto(lesson, completedLessonIds.Contains(lesson.Id))).ToList();
    }

    private async Task<HashSet<int>> GetCompletedLessonIdsAsync(string userId, IEnumerable<int> lessonIds)
    {
        var ids = lessonIds.ToArray();
        return await _context.LessonCompletions.AsNoTracking()
            .Where(completion => completion.UserId == userId && ids.Contains(completion.LessonId))
            .Select(completion => completion.LessonId)
            .ToHashSetAsync();
    }

    private static LessonDto ToDto(Lesson lesson, bool isCompleted)
    {
        return new LessonDto
        {
            Id = lesson.Id,
            CourseId = lesson.CourseId,
            Title = lesson.Title,
            Description = lesson.Description,
            Order = lesson.Order,
            ExerciseSet = !isCompleted || lesson.ExerciseSet is null ? null : new ExerciseSetDto
            {
                Id = lesson.ExerciseSet.Id,
                IntroductoryInstructions = lesson.ExerciseSet.IntroductoryInstructions,
                Items = lesson.ExerciseSet.Items.OrderBy(item => item.Order).Select(item => new ExerciseSetItemDto
                {
                    ExerciseId = item.ExerciseId,
                    Order = item.Order,
                    AdditionalInstructions = item.AdditionalInstructions,
                    Title = item.Exercise!.Title,
                    Instruction = item.Exercise.Instruction,
                    Difficulty = item.Exercise.Difficulty,
                    Type = item.Exercise.Type,
                    PresentationData = ParseContent(item.Exercise.PresentationData)
                }).ToList()
            },
            Slides = lesson.Slides
                .OrderBy(slide => slide.Order)
                .Select(slide => new SlideDto
                {
                    Id = slide.Id,
                    LessonId = slide.LessonId,
                    Title = slide.Title,
                    Order = slide.Order,
                    Elements = slide.Elements
                        .OrderBy(element => element.Order)
                        .Select(element => new SlideElementDto
                        {
                            Id = element.Id,
                            SlideId = element.SlideId,
                            Type = element.Type,
                            Order = element.Order,
                            Content = ParseContent(element.Content)
                        })
                        .ToList()
                })
                .ToList()
        };
    }

    private static JsonElement ParseContent(string content)
    {
        using var document = JsonDocument.Parse(content);
        return document.RootElement.Clone();
    }
}
