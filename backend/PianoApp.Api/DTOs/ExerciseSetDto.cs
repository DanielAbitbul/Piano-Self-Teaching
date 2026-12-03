using System.Text.Json;

namespace PianoApp.Api.DTOs;

public class ExerciseSetDto
{
    public int Id { get; set; }
    public string IntroductoryInstructions { get; set; } = string.Empty;
    public List<ExerciseSetItemDto> Items { get; set; } = [];
}

public class ExerciseSetItemDto
{
    public int ExerciseId { get; set; }
    public int Order { get; set; }
    public string? AdditionalInstructions { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Instruction { get; set; } = string.Empty;
    public string Difficulty { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public JsonElement PresentationData { get; set; }
}
