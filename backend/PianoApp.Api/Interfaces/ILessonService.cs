using PianoApp.Api.DTOs;

namespace PianoApp.Api.Interfaces;

public interface ILessonService
{
    Task<List<LessonDto>> GetAllLessonsAsync(string userId);
    Task<LessonDto?> GetLessonByIdAsync(int id, string userId);
    Task<List<LessonDto>> GetLessonsByCourseIdAsync(int courseId, string userId);
}
