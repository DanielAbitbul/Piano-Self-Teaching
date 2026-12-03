namespace PianoApp.Api.Models;

public class ExerciseTopic
{
    public int ExerciseId { get; set; }
    public int TopicId { get; set; }
    public Exercise? Exercise { get; set; }
    public Topic? Topic { get; set; }
}
