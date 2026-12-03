using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PianoApp.Api.Data;
using PianoApp.Api.Controllers;
using PianoApp.Api.Interfaces;
using PianoApp.Api.Models;
using PianoApp.Api.Services;

namespace PianoApp.Tests;

public sealed class CoursePracticeHttpIntegrationTests : IAsyncLifetime
{
    private const string Presentation = """{"question":"Which note is shown?","options":[{"id":"note-c","text":"C"},{"id":"note-g","text":"G"}]}""";
    private const string Evaluation = """{"correctOptionId":"note-c"}""";
    private readonly string _databaseName = $"http-tests-{Guid.NewGuid():N}";
    private WebApplication? _app;
    private HttpClient? _client;
    private int _courseId;
    private int _lessonId;
    private int _exerciseId;
    private int _invalidLessonId;
    private int _invalidExerciseId;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(PracticeController).Assembly);
        builder.Services.AddDbContext<PianoAppDbContext>(options => options.UseInMemoryDatabase(_databaseName));
        builder.Services.AddScoped<ILessonService, LessonService>();
        builder.Services.AddScoped<ICourseService, CourseService>();
        builder.Services.AddScoped<PracticeService>();

        _app = builder.Build();
        _app.MapControllers();
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        _client = new HttpClient { BaseAddress = new Uri(address) };

        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PianoAppDbContext>();
        var course = new Course { Title = "Beginner piano", Description = "Basics" };
        var lesson = CreateLesson("Note names", Presentation, Evaluation);
        var invalidLesson = CreateLesson("Invalid exercise", "{}", Evaluation);
        course.Lessons.Add(lesson);
        course.Lessons.Add(invalidLesson);
        db.Courses.Add(course);
        await db.SaveChangesAsync();

        _courseId = course.Id;
        _lessonId = lesson.Id;
        _exerciseId = lesson.ExerciseSet!.Items.Single().ExerciseId;
        _invalidLessonId = invalidLesson.Id;
        _invalidExerciseId = invalidLesson.ExerciseSet!.Items.Single().ExerciseId;
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    [Fact]
    public async Task LessonHttpResponsesGateExerciseSetsPerUserAndSerializeOnlyPresentationData()
    {
        var lessonRoutes = new[]
        {
            $"/api/lessons/{_lessonId}?userId=alice",
            $"/api/lessons?userId=alice",
            $"/api/courses/{_courseId}/lessons?userId=alice"
        };

        foreach (var route in lessonRoutes)
        {
            using var hiddenResponse = await Client.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, hiddenResponse.StatusCode);
            var hiddenBody = await hiddenResponse.Content.ReadAsStringAsync();
            Assert.DoesNotContain("note-c", hiddenBody);
            Assert.DoesNotContain("evaluationData", hiddenBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("correctOptionId", hiddenBody, StringComparison.OrdinalIgnoreCase);
        }

        using var bobBeforeCompletion = await Client.GetAsync($"/api/lessons/{_lessonId}?userId=bob");
        Assert.DoesNotContain("note-c", await bobBeforeCompletion.Content.ReadAsStringAsync());

        using var completion = await Client.PostAsync($"/api/practice/lessons/{_lessonId}/complete?userId=alice", null);
        Assert.Equal(HttpStatusCode.NoContent, completion.StatusCode);

        foreach (var route in lessonRoutes)
        {
            using var visibleResponse = await Client.GetAsync(route);
            Assert.Equal(HttpStatusCode.OK, visibleResponse.StatusCode);
            var visibleBody = await visibleResponse.Content.ReadAsStringAsync();
            Assert.Contains("note-c", visibleBody);
            Assert.Contains("Which note is shown?", visibleBody);
            Assert.DoesNotContain("evaluationData", visibleBody, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("correctOptionId", visibleBody, StringComparison.OrdinalIgnoreCase);
        }

        using var bobAfterAliceCompletes = await Client.GetAsync($"/api/lessons/{_lessonId}?userId=bob");
        Assert.DoesNotContain("note-c", await bobAfterAliceCompletes.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HttpSubmissionBindsJsonEnforcesStatusesAndPersistsOnlyValidAnswers()
    {
        using var beforeCompletion = await PostAttempt(_lessonId, _exerciseId, """{"userId":"alice","answer":{"optionId":"note-c"}}""");
        Assert.Equal(HttpStatusCode.Conflict, beforeCompletion.StatusCode);

        using var completion = await Client.PostAsync($"/api/practice/lessons/{_lessonId}/complete?userId=alice", null);
        Assert.Equal(HttpStatusCode.NoContent, completion.StatusCode);

        using var missing = await PostAttempt(_lessonId, _exerciseId, """{"userId":"alice"}""");
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        using var malformed = await PostAttempt(_lessonId, _exerciseId, "{" );
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);

        using var invalidAnswer = await PostAttempt(_lessonId, _exerciseId, """{"userId":"alice","answer":{"optionId":"unknown"}}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalidAnswer.StatusCode);

        using var invalidShape = await PostAttempt(_lessonId, _exerciseId, """{"userId":"alice","answer":["note-c"]}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalidShape.StatusCode);

        using var valid = await PostAttempt(_lessonId, _exerciseId,
            """{"userId":"alice","answer":{"optionId":"note-g"},"isCorrect":true}""");
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var validBody = await valid.Content.ReadAsStringAsync();
        Assert.DoesNotContain("evaluationData", validBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("correctOptionId", validBody, StringComparison.OrdinalIgnoreCase);
        using var validJson = JsonDocument.Parse(validBody);
        Assert.False(validJson.RootElement.GetProperty("isCorrect").GetBoolean());
        Assert.Equal("Course", validJson.RootElement.GetProperty("origin").GetString());

        using var correct = await PostAttempt(_lessonId, _exerciseId, """{"userId":"alice","answer":{"optionId":"note-c"}}""");
        Assert.Equal(HttpStatusCode.OK, correct.StatusCode);
        var correctBody = await correct.Content.ReadAsStringAsync();
        Assert.DoesNotContain("evaluationData", correctBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("correctOptionId", correctBody, StringComparison.OrdinalIgnoreCase);
        using var correctJson = JsonDocument.Parse(correctBody);
        Assert.True(correctJson.RootElement.GetProperty("isCorrect").GetBoolean());

        using var practiceBeforeUnlock = await Client.GetAsync("/api/practice/exercises?userId=bob");
        Assert.Equal(HttpStatusCode.OK, practiceBeforeUnlock.StatusCode);
        Assert.Equal("[]", await practiceBeforeUnlock.Content.ReadAsStringAsync());

        using var practiceAfterUnlock = await Client.GetAsync("/api/practice/exercises?userId=alice");
        Assert.Equal(HttpStatusCode.OK, practiceAfterUnlock.StatusCode);
        var unlockedBody = await practiceAfterUnlock.Content.ReadAsStringAsync();
        Assert.Contains("Which note is shown?", unlockedBody);
        Assert.DoesNotContain("evaluationData", unlockedBody, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("correctOptionId", unlockedBody, StringComparison.OrdinalIgnoreCase);

        await using var scope = _app!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PianoAppDbContext>();
        Assert.Equal(2, await db.ExerciseAttempts.CountAsync());
    }

    [Fact]
    public async Task InvalidStoredConfigurationReturnsServerErrorWithoutSavingAttempt()
    {
        using var completion = await Client.PostAsync($"/api/practice/lessons/{_invalidLessonId}/complete?userId=alice", null);
        Assert.Equal(HttpStatusCode.NoContent, completion.StatusCode);

        using var response = await PostAttempt(_invalidLessonId, _invalidExerciseId,
            """{"userId":"alice","answer":{"optionId":"note-c"}}""");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        await using var scope = _app!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PianoAppDbContext>();
        Assert.Empty(await db.ExerciseAttempts.ToListAsync());
    }

    private HttpClient Client => _client ?? throw new InvalidOperationException("HTTP test host has not started.");

    private Task<HttpResponseMessage> PostAttempt(int lessonId, int exerciseId, string json) =>
        Client.PostAsync($"/api/practice/lessons/{lessonId}/exercises/{exerciseId}/attempts",
            new StringContent(json, Encoding.UTF8, "application/json"));

    private static Lesson CreateLesson(string title, string presentation, string evaluation)
    {
        var exercise = new Exercise
        {
            Title = title,
            Instruction = "Choose an answer.",
            Type = "MultipleChoice",
            PresentationData = presentation,
            EvaluationData = evaluation
        };
        var lesson = new Lesson { Title = title, Description = "Test lesson", Order = 1 };
        lesson.ExerciseSet = new ExerciseSet
        {
            Lesson = lesson,
            IntroductoryInstructions = "Choose one option.",
            Items = { new ExerciseSetItem { Exercise = exercise, Order = 1 } }
        };
        return lesson;
    }
}
