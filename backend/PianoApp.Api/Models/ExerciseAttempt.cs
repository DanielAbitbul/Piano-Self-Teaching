namespace PianoApp.Api.Models;

public class ExerciseAttempt
{
    public long Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public int ExerciseId { get; set; }
    public string Origin { get; set; } = string.Empty;
    public string SubmittedAnswer { get; set; } = "{}";
    public bool IsCorrect { get; set; }
    public DateTimeOffset AttemptedAt { get; set; }
    public Exercise? Exercise { get; set; }
}
