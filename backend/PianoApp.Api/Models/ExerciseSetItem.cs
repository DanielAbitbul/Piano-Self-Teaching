namespace PianoApp.Api.Models;

public class ExerciseSetItem
{
    public int ExerciseSetId { get; set; }
    public int ExerciseId { get; set; }
    public int Order { get; set; }
    public string? AdditionalInstructions { get; set; }
    public ExerciseSet? ExerciseSet { get; set; }
    public Exercise? Exercise { get; set; }
}
