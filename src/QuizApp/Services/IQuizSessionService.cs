using QuizApp.DTOs;

namespace QuizApp.Services;

public interface IQuizSessionService
{
    Task<QuizSessionDto> StartSessionAsync(int quizId, string? userId);
    Task<AnswerResultDto> SubmitAnswerAsync(Guid sessionId, SubmitAnswerRequest request);
    Task<QuizResultDto> CompleteSessionAsync(Guid sessionId);
    Task<QuizResultDto> GetSessionResultAsync(Guid sessionId);

    /// <summary>
    /// Ensures the caller may use the session: guest sessions (no owner) are open to whoever
    /// holds the session id; sessions started by a signed-in user are only accessible to that
    /// user. Throws <see cref="Exceptions.NotFoundException"/> otherwise, so the existence of
    /// other users' sessions is not revealed.
    /// </summary>
    Task EnsureSessionAccessAsync(Guid sessionId, string? userId);
}
