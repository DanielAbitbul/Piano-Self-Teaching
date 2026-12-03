using System.Text.Json;
using System.ComponentModel.DataAnnotations;

namespace PianoApp.Api.DTOs;

public class SubmitExerciseAttemptRequest
{
    [Required]
    public string UserId { get; set; } = string.Empty;
    [Required]
    public JsonElement? Answer { get; set; }
}
