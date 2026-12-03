using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PianoApp.Api.Controllers;
using PianoApp.Api.Data;
using PianoApp.Api.DTOs;
using PianoApp.Api.Models;
using PianoApp.Api.Services;

namespace PianoApp.Tests;

public class PracticeServiceTests
{
    private const string Presentation = """{"question":"Which note is shown?","options":[{"id":"c","text":"C"},{"id":"g","text":"G"}]}""";
    private const string Evaluation = """{"correctOptionId":"c"}""";

    private static PianoAppDbContext CreateContext() => new(new DbContextOptionsBuilder<PianoAppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static async Task<(Lesson Lesson, Exercise Exercise)> SeedExerciseAsync(PianoAppDbContext db, string presentation = Presentation, string evaluation = Evaluation)
    {
        var course = new Course { Title = "Basics" };
        var lesson = new Lesson { Title = "Notes", Course = course, Order = 1 };
        var exercise = new Exercise
        {
            Title = "Identify the note",
            Instruction = "Choose the displayed note.",
            Type = "MultipleChoice",
            PresentationData = presentation,
            EvaluationData = evaluation
        };
        lesson.ExerciseSet = new ExerciseSet
        {
            Lesson = lesson,
            IntroductoryInstructions = "Choose an answer.",
            Items = { new ExerciseSetItem { Exercise = exercise, Order = 1, AdditionalInstructions = "Use the note names." } }
        };
        course.Lessons.Add(lesson);
        db.Courses.Add(course);
        await db.SaveChangesAsync();
        return (lesson, exercise);
    }

    private static JsonElement Json(string value)
    {
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }

    [Fact]
    public async Task MultipleChoiceIsEvaluatedByBackendAndIncorrectCourseAttemptStillUnlocksForThatUser()
    {
        await using var db = CreateContext();
        var (lesson, exercise) = await SeedExerciseAsync(db);
        var service = new PracticeService(db);

        Assert.Empty(await service.GetUnlockedExercisesAsync("alice", null, null));
        Assert.True(await service.CompleteLessonAsync("alice", lesson.Id));
        Assert.Null(await service.SubmitCourseAttemptAsync("bob", lesson.Id, exercise.Id, Json("""{"optionId":"c"}""")));

        var correct = await service.SubmitCourseAttemptAsync("alice", lesson.Id, exercise.Id, Json("""{"optionId":"c"}"""));
        var incorrect = await service.SubmitCourseAttemptAsync("alice", lesson.Id, exercise.Id, Json("""{"optionId":"g"}"""));

        Assert.True(correct!.IsCorrect);
        Assert.False(incorrect!.IsCorrect);
        Assert.Equal("Course", incorrect.Origin);
        Assert.Single(await service.GetUnlockedExercisesAsync("alice", null, null));
        Assert.Empty(await service.GetUnlockedExercisesAsync("bob", null, null));
        Assert.DoesNotContain("correctOptionId", JsonSerializer.Serialize(await service.GetUnlockedExercisesAsync("alice", null, null)));
    }

    [Fact]
    public async Task EveryLessonReadPathHidesExerciseSetUntilThatUserCompletesLessonAndNeverReturnsEvaluationData()
    {
        await using var db = CreateContext();
        var (lesson, _) = await SeedExerciseAsync(db);
        var service = new LessonService(db);

        Assert.Null((await service.GetLessonByIdAsync(lesson.Id, "alice"))!.ExerciseSet);
        Assert.Null(Assert.Single(await service.GetAllLessonsAsync("alice")).ExerciseSet);
        Assert.Null(Assert.Single(await service.GetLessonsByCourseIdAsync(lesson.CourseId, "alice")).ExerciseSet);

        await new PracticeService(db).CompleteLessonAsync("alice", lesson.Id);
        Assert.NotNull((await service.GetLessonByIdAsync(lesson.Id, "alice"))!.ExerciseSet);
        Assert.NotNull(Assert.Single(await service.GetAllLessonsAsync("alice")).ExerciseSet);
        Assert.NotNull(Assert.Single(await service.GetLessonsByCourseIdAsync(lesson.CourseId, "alice")).ExerciseSet);
        Assert.Null((await service.GetLessonByIdAsync(lesson.Id, "bob"))!.ExerciseSet);

        var serialized = JsonSerializer.Serialize(await service.GetLessonByIdAsync(lesson.Id, "alice"));
        Assert.Contains("question", serialized);
        Assert.Contains("options", serialized);
        Assert.Contains("\"text\":\"C\"", serialized);
        Assert.DoesNotContain("EvaluationData", serialized);
        Assert.DoesNotContain("correctOptionId", serialized);
    }

    [Fact]
    public async Task RequestCannotSetCorrectnessAndMalformedAnswersDoNotPersistAttempts()
    {
        Assert.Null(typeof(SubmitExerciseAttemptRequest).GetProperty("IsCorrect", BindingFlags.Public | BindingFlags.Instance));

        await using var db = CreateContext();
        var (lesson, exercise) = await SeedExerciseAsync(db);
        var service = new PracticeService(db);
        await service.CompleteLessonAsync("alice", lesson.Id);
        var controller = new PracticeController(service);
        var maliciousRequest = JsonSerializer.Deserialize<SubmitExerciseAttemptRequest>(
            """{"userId":"alice","answer":{"optionId":"g"},"isCorrect":true}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var action = await controller.SubmitCourseAttempt(lesson.Id, exercise.Id, maliciousRequest);
        var response = Assert.IsAssignableFrom<ObjectResult>(action.Result);
        Assert.IsType<ExerciseAttemptDto>(response.Value);
        Assert.False(Assert.IsType<ExerciseAttemptDto>(response.Value).IsCorrect);

        foreach (var malformed in new[] { "null", "{}", "{\"optionId\":\"unknown\"}", "{\"optionId\":\"c\",\"other\":1}" })
        {
            var invalid = await controller.SubmitCourseAttempt(lesson.Id, exercise.Id, new SubmitExerciseAttemptRequest { UserId = "alice", Answer = Json(malformed) });
            Assert.IsType<BadRequestObjectResult>(invalid.Result);
        }

        var missing = await controller.SubmitCourseAttempt(lesson.Id, exercise.Id, new SubmitExerciseAttemptRequest { UserId = "alice" });
        var validation = Assert.IsType<BadRequestObjectResult>(missing.Result);
        Assert.Contains("Answer", Assert.IsType<ValidationProblemDetails>(validation.Value).Errors.Keys);
        Assert.Equal(1, await db.ExerciseAttempts.CountAsync());
    }

    [Theory]
    [InlineData("{", "{\"correctOptionId\":\"c\"}")]
    [InlineData("{\"question\":\"Q\",\"options\":[{\"id\":\"c\",\"text\":\"C\"},{\"id\":\"g\",\"text\":\"G\"}]}", "{")]
    [InlineData("{}", "{\"correctOptionId\":\"c\"}")]
    [InlineData("{\"question\":\" \",\"options\":[{\"id\":\"c\",\"text\":\"C\"},{\"id\":\"g\",\"text\":\"G\"}]}", "{\"correctOptionId\":\"c\"}")]
    [InlineData("{\"question\":\"Q\",\"options\":[{\"id\":\"c\",\"text\":\"C\"}]}", "{\"correctOptionId\":\"c\"}")]
    [InlineData("{\"question\":\"Q\",\"options\":[{\"id\":\"c\",\"text\":\"C\"},{\"id\":\"c\",\"text\":\"G\"}]}", "{\"correctOptionId\":\"c\"}")]
    [InlineData("{\"question\":\"Q\",\"options\":[{\"id\":\" \",\"text\":\"C\"},{\"id\":\"g\",\"text\":\"G\"}]}", "{\"correctOptionId\":\"g\"}")]
    [InlineData("{\"question\":\"Q\",\"options\":[{\"id\":\"c\",\"text\":\" \"},{\"id\":\"g\",\"text\":\"G\"}]}", "{\"correctOptionId\":\"c\"}")]
    [InlineData("{\"question\":\"Q\",\"options\":[{\"id\":\"c\",\"text\":\"C\"},{\"id\":\"g\",\"text\":\"G\"}]}", "{\"correctOptionId\":\"missing\"}")]
    public async Task InvalidStoredConfigurationIsServerErrorAndDoesNotSaveAttempt(string presentation, string evaluation)
    {
        await using var db = CreateContext();
        var (lesson, exercise) = await SeedExerciseAsync(db, presentation, evaluation);
        await new PracticeService(db).CompleteLessonAsync("alice", lesson.Id);
        var controller = new PracticeController(new PracticeService(db));

        var action = await controller.SubmitCourseAttempt(lesson.Id, exercise.Id,
            new SubmitExerciseAttemptRequest { UserId = "alice", Answer = Json("""{"optionId":"c"}""") });

        var error = Assert.IsType<ObjectResult>(action.Result);
        Assert.Equal(500, error.StatusCode);
        Assert.Empty(await db.ExerciseAttempts.ToListAsync());
    }

    [Fact]
    public async Task ExercisesCanBeReusedAcrossSetsAndAssociatedWithMultipleTopics()
    {
        await using var db = CreateContext();
        var shared = new Exercise { Title = "Identify note", Instruction = "Name the note.", Type = "MultipleChoice", PresentationData = Presentation, EvaluationData = Evaluation };
        var course = new Course { Title = "Notes", Lessons =
        {
            new Lesson { Title = "First", Order = 1, ExerciseSet = new ExerciseSet { IntroductoryInstructions = "Start here", Items = { new ExerciseSetItem { Exercise = shared, Order = 2, AdditionalInstructions = "Apply concept A" } } } },
            new Lesson { Title = "Second", Order = 2, ExerciseSet = new ExerciseSet { Items = { new ExerciseSetItem { Exercise = shared, Order = 1, AdditionalInstructions = "Apply concept B" } } } }
        }};
        var topics = new[] { new Topic { Name = "Notes" }, new Topic { Name = "Notation" } };
        db.Add(course);
        db.AddRange(topics);
        db.AddRange(topics.Select(topic => new ExerciseTopic { Exercise = shared, Topic = topic }));
        await db.SaveChangesAsync();

        var loaded = await db.Courses.Include(c => c.Lessons).ThenInclude(l => l.ExerciseSet).ThenInclude(s => s!.Items).ThenInclude(i => i.Exercise).SingleAsync();
        Assert.Equal(2, loaded.Lessons.Count);
        Assert.All(loaded.Lessons, lesson => Assert.Single(lesson.ExerciseSet!.Items));
        Assert.Equal(new[] { "Apply concept A", "Apply concept B" }, loaded.Lessons.OrderBy(lesson => lesson.Order).Select(lesson => lesson.ExerciseSet!.Items.Single().AdditionalInstructions));
        Assert.Equal(2, await db.ExerciseTopics.CountAsync());
    }
}
