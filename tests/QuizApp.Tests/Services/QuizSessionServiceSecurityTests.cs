using Microsoft.EntityFrameworkCore;
using QuizApp.Data;
using QuizApp.DTOs;
using QuizApp.Exceptions;
using QuizApp.Models;
using QuizApp.Services;

namespace QuizApp.Tests.Services;

/// <summary>
/// Security rules of <see cref="QuizSessionService"/>: session ownership and answers that
/// must belong to the quiz of the session.
/// </summary>
public class QuizSessionServiceSecurityTests
{
    private static QuizAppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<QuizAppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static Quiz CreateQuiz(string topic)
    {
        var question = new Question { Text = $"{topic} question", OrderIndex = 0 };
        for (int i = 0; i < 4; i++)
        {
            question.AnswerOptions.Add(new AnswerOption { Text = $"Option {i}", IsCorrect = i == 0 });
        }

        var quiz = new Quiz
        {
            TopicName = topic,
            Description = $"{topic} quiz",
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        quiz.Questions.Add(question);
        return quiz;
    }

    [Fact]
    public async Task EnsureSessionAccess_AllowsAnyCaller_ForGuestSession()
    {
        await using var db = CreateDbContext();
        var quiz = CreateQuiz("Guest");
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync();
        var service = new QuizSessionService(db);
        var session = await service.StartSessionAsync(quiz.Id, userId: null);

        await service.EnsureSessionAccessAsync(session.Id, userId: null);
        await service.EnsureSessionAccessAsync(session.Id, userId: "someone");
    }

    [Fact]
    public async Task EnsureSessionAccess_AllowsOwner()
    {
        await using var db = CreateDbContext();
        var quiz = CreateQuiz("Owner");
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync();
        var service = new QuizSessionService(db);
        var session = await service.StartSessionAsync(quiz.Id, userId: "owner-id");

        await service.EnsureSessionAccessAsync(session.Id, userId: "owner-id");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("other-user")]
    public async Task EnsureSessionAccess_RejectsOtherCallers_ForOwnedSession(string? callerId)
    {
        await using var db = CreateDbContext();
        var quiz = CreateQuiz("Private");
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync();
        var service = new QuizSessionService(db);
        var session = await service.StartSessionAsync(quiz.Id, userId: "owner-id");

        // 404 (not 403) so other users' session ids are not confirmed
        var exception = await Assert.ThrowsAsync<NotFoundException>(
            () => service.EnsureSessionAccessAsync(session.Id, callerId));
        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public async Task EnsureSessionAccess_ThrowsNotFound_ForUnknownSession()
    {
        await using var db = CreateDbContext();
        var service = new QuizSessionService(db);

        await Assert.ThrowsAsync<NotFoundException>(
            () => service.EnsureSessionAccessAsync(Guid.NewGuid(), "anyone"));
    }

    [Fact]
    public async Task SubmitAnswer_RejectsQuestionFromAnotherQuiz()
    {
        await using var db = CreateDbContext();
        var quizA = CreateQuiz("A");
        var quizB = CreateQuiz("B");
        db.Quizzes.AddRange(quizA, quizB);
        await db.SaveChangesAsync();
        var service = new QuizSessionService(db);
        var session = await service.StartSessionAsync(quizA.Id, userId: null);

        Question foreignQuestion = quizB.Questions.First();
        AnswerOption foreignCorrectOption = foreignQuestion.AnswerOptions.First(o => o.IsCorrect);

        await Assert.ThrowsAsync<NotFoundException>(() => service.SubmitAnswerAsync(session.Id, new SubmitAnswerRequest
        {
            QuestionId = foreignQuestion.Id,
            SelectedAnswerOptionId = foreignCorrectOption.Id
        }));
    }
}
