namespace PianoApp.Api.Models;

public class LessonCompletion
{
    public string UserId { get; set; } = string.Empty;
    public int LessonId { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
    public Lesson? Lesson { get; set; }
}
