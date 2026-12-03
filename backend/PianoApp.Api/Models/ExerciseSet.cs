namespace PianoApp.Api.Models;

public class ExerciseSet
{
    public int Id { get; set; }
    public int LessonId { get; set; }
    public string IntroductoryInstructions { get; set; } = string.Empty;
    public Lesson? Lesson { get; set; }
    public ICollection<ExerciseSetItem> Items { get; set; } = new List<ExerciseSetItem>();
}
