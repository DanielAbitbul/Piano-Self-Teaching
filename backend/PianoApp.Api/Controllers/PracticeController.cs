using Microsoft.AspNetCore.Mvc;
using PianoApp.Api.DTOs;
using PianoApp.Api.Services;

namespace PianoApp.Api.Controllers;

// Temporary pre-auth API: caller-supplied userId is not trustworthy and must be replaced with an authenticated identity before production use.
[ApiController]
[Route("api/practice")]
public class PracticeController : ControllerBase
{
    private readonly PracticeService _service;
    public PracticeController(PracticeService service) => _service = service;

    [HttpPost("lessons/{lessonId:int}/complete")]
    public async Task<IActionResult> CompleteLesson(int lessonId, [FromQuery] string userId)
        => await _service.CompleteLessonAsync(userId, lessonId) ? NoContent() : NotFound();

    [HttpPost("lessons/{lessonId:int}/exercises/{exerciseId:int}/attempts")]
    public async Task<ActionResult<ExerciseAttemptDto>> SubmitCourseAttempt(int lessonId, int exerciseId, SubmitExerciseAttemptRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.UserId))
            ModelState.AddModelError(nameof(request.UserId), "UserId is required.");
        if (request.Answer is null)
            ModelState.AddModelError(nameof(request.Answer), "Answer is required.");
        if (!ModelState.IsValid)
            return BadRequest(new ValidationProblemDetails(ModelState) { Status = StatusCodes.Status400BadRequest });

        try
        {
            var result = await _service.SubmitCourseAttemptAsync(request.UserId, lessonId, exerciseId, request.Answer.GetValueOrDefault());
            if (result is null) return Conflict("Complete the lesson and use an exercise in its exercise set.");
            return Ok(result);
        }
        catch (InvalidExerciseAnswerException exception)
        {
            return BadRequest(new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "Invalid answer", Detail = exception.Message });
        }
        catch (ExerciseConfigurationException)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Exercise configuration is invalid.");
        }
    }

    [HttpGet("exercises")]
    public async Task<IActionResult> GetUnlockedExercises([FromQuery] string userId, [FromQuery] int? topicId, [FromQuery] string? difficulty)
    {
        try
        {
            var exercises = await _service.GetUnlockedExercisesAsync(userId, topicId, difficulty);
            return Ok(exercises);
        }
        catch (ExerciseConfigurationException)
        {
            return Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Exercise configuration is invalid.");
        }
    }
}
