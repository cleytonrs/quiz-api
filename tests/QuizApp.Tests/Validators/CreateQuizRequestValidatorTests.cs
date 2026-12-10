using FluentValidation.TestHelper;
using QuizApp.DTOs;
using QuizApp.Validators;

namespace QuizApp.Tests.Validators;

public class CreateQuizRequestValidatorTests
{
    private readonly CreateQuizRequestValidator _validator = new();

    private static CreateQuestionRequest ValidQuestion(int i) => new()
    {
        Text = $"Question {i}",
        AnswerOptions = new List<CreateAnswerOptionRequest>
        {
            new() { Text = "A", IsCorrect = true },
            new() { Text = "B", IsCorrect = false },
            new() { Text = "C", IsCorrect = false },
            new() { Text = "D", IsCorrect = false }
        }
    };

    private static CreateQuizRequest QuizWith(int questionCount) => new()
    {
        TopicName = "Topic",
        Description = "Description",
        Questions = Enumerable.Range(0, questionCount).Select(ValidQuestion).ToList()
    };

    [Fact]
    public void Should_Pass_With_Max_Questions()
    {
        var result = _validator.TestValidate(QuizWith(QuizLimits.MaxQuestionsPerQuiz));
        result.ShouldNotHaveValidationErrorFor(x => x.Questions);
    }

    [Fact]
    public void Should_Fail_When_Quiz_Has_Too_Many_Questions()
    {
        var result = _validator.TestValidate(QuizWith(QuizLimits.MaxQuestionsPerQuiz + 1));
        result.ShouldHaveValidationErrorFor(x => x.Questions);
    }
}
