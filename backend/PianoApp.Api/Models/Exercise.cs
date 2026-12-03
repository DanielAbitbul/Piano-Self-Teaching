namespace PianoApp.Api.Models;

public class Exercise
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Instruction { get; set; } = string.Empty;
    public string Difficulty { get; set; } = "Beginner";
    public string Type { get; set; } = string.Empty;
    public string PresentationData { get; set; } = "{}";
    // Opaque JSON used by type-specific evaluators (for example expected notes or answer rules).
    public string EvaluationData { get; set; } = "{}";
    public ICollection<ExerciseSetItem> ExerciseSetItems { get; set; } = new List<ExerciseSetItem>();
    public ICollection<ExerciseTopic> Topics { get; set; } = new List<ExerciseTopic>();
    public ICollection<ExerciseAttempt> Attempts { get; set; } = new List<ExerciseAttempt>();
}
