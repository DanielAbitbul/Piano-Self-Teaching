using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PianoApp.Api.Data;
using PianoApp.Api.DTOs;
using PianoApp.Api.Models;

namespace PianoApp.Api.Services;

public class PracticeService
{
    private readonly PianoAppDbContext _context;
    public PracticeService(PianoAppDbContext context) => _context = context;

    public async Task<bool> CompleteLessonAsync(string userId, int lessonId)
    {
        if (!await _context.Lessons.AnyAsync(x => x.Id == lessonId)) return false;
        if (!await _context.LessonCompletions.AnyAsync(x => x.UserId == userId && x.LessonId == lessonId))
            _context.LessonCompletions.Add(new LessonCompletion { UserId = userId, LessonId = lessonId, CompletedAt = DateTimeOffset.UtcNow });
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<ExerciseAttemptDto?> SubmitCourseAttemptAsync(string userId, int lessonId, int exerciseId, JsonElement? answer)
    {
        var allowed = await _context.LessonCompletions.AnyAsync(x => x.UserId == userId && x.LessonId == lessonId)
            && await _context.ExerciseSetItems.AnyAsync(x => x.ExerciseSet!.LessonId == lessonId && x.ExerciseId == exerciseId);
        if (!allowed) return null;

        var exercise = await _context.Exercises.SingleAsync(x => x.Id == exerciseId);
        var submittedAnswer = answer ?? throw new InvalidExerciseAnswerException("Answer is required.");
        var isCorrect = EvaluateMultipleChoice(exercise, submittedAnswer);
        var attempt = new ExerciseAttempt { UserId = userId, ExerciseId = exerciseId, Origin = "Course", SubmittedAnswer = submittedAnswer.GetRawText(), IsCorrect = isCorrect, AttemptedAt = DateTimeOffset.UtcNow };
        _context.ExerciseAttempts.Add(attempt);
        await _context.SaveChangesAsync();
        return new ExerciseAttemptDto { Id = attempt.Id, UserId = userId, ExerciseId = exerciseId, Origin = attempt.Origin, SubmittedAnswer = attempt.SubmittedAnswer, IsCorrect = isCorrect, AttemptedAt = attempt.AttemptedAt };
    }

    public async Task<List<ExerciseDto>> GetUnlockedExercisesAsync(string userId, int? topicId, string? difficulty)
    {
        var query = _context.Exercises.AsNoTracking().Where(e => e.Attempts.Any(a => a.UserId == userId && a.Origin == "Course"));
        if (topicId.HasValue) query = query.Where(e => e.Topics.Any(t => t.TopicId == topicId));
        if (!string.IsNullOrWhiteSpace(difficulty)) query = query.Where(e => e.Difficulty == difficulty);
        var exercises = await query.OrderBy(e => e.Title).ToListAsync();
        return exercises.Select(e => new ExerciseDto
        {
            Id = e.Id,
            Title = e.Title,
            Instruction = e.Instruction,
            Difficulty = e.Difficulty,
            Type = e.Type,
            PresentationData = ParsePresentationData(e.PresentationData, e.Id)
        }).ToList();
    }

    private static bool EvaluateMultipleChoice(Exercise exercise, JsonElement answer)
    {
        if (!string.Equals(exercise.Type, "MultipleChoice", StringComparison.Ordinal))
            throw new ExerciseConfigurationException($"Exercise {exercise.Id} uses unsupported type '{exercise.Type}'.");

        using (var presentation = ParseConfiguration(exercise.PresentationData, exercise.Id))
        using (var evaluation = ParseConfiguration(exercise.EvaluationData, exercise.Id))
        {
            var display = presentation.RootElement;
            var grading = evaluation.RootElement;
            if (display.ValueKind != JsonValueKind.Object ||
                !TryGetNonEmptyString(display, "question", out _) ||
                !display.TryGetProperty("options", out var options) || options.ValueKind != JsonValueKind.Array || options.GetArrayLength() < 2)
                throw new ExerciseConfigurationException($"Exercise {exercise.Id} must have a non-empty question and at least two options.");

            var optionIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var option in options.EnumerateArray())
            {
                if (option.ValueKind != JsonValueKind.Object ||
                    !TryGetNonEmptyString(option, "id", out var optionId) ||
                    !TryGetNonEmptyString(option, "text", out _))
                    throw new ExerciseConfigurationException($"Exercise {exercise.Id} has an option without a non-empty ID and text.");
                if (!optionIds.Add(optionId))
                    throw new ExerciseConfigurationException($"Exercise {exercise.Id} has duplicate option ID '{optionId}'.");
            }

            if (grading.ValueKind != JsonValueKind.Object || !TryGetNonEmptyString(grading, "correctOptionId", out var correctOptionId) || !optionIds.Contains(correctOptionId))
                throw new ExerciseConfigurationException($"Exercise {exercise.Id} must configure a correctOptionId that matches one of its options.");

            if (answer.ValueKind != JsonValueKind.Object || answer.EnumerateObject().Count() != 1 || !TryGetNonEmptyString(answer, "optionId", out var submittedOptionId))
                throw new InvalidExerciseAnswerException("Answer must be an object containing only a non-empty optionId.");
            if (!optionIds.Contains(submittedOptionId))
                throw new InvalidExerciseAnswerException($"optionId '{submittedOptionId}' is not an available option for this exercise.");

            return string.Equals(correctOptionId, submittedOptionId, StringComparison.Ordinal);
        }
    }

    private static bool TryGetNonEmptyString(JsonElement element, string propertyName, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.String) return false;
        value = property.GetString() ?? string.Empty;
        return !string.IsNullOrWhiteSpace(value);
    }

    private static JsonElement ParsePresentationData(string content, int exerciseId)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            return document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            throw new ExerciseConfigurationException($"Exercise {exerciseId} has invalid presentation JSON.", exception);
        }
    }

    private static JsonDocument ParseConfiguration(string content, int exerciseId)
    {
        try
        {
            return JsonDocument.Parse(content);
        }
        catch (JsonException exception)
        {
            throw new ExerciseConfigurationException($"Exercise {exerciseId} has invalid JSON configuration.", exception);
        }
    }
}

public sealed class InvalidExerciseAnswerException(string message) : Exception(message);

public sealed class ExerciseConfigurationException(string message, Exception? innerException = null) : Exception(message, innerException);
