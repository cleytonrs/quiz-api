namespace QuizApp.DTOs;

public record QuizSummaryDto
{
    public int Id { get; init; }
    public string TopicName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int QuestionCount { get; init; }
}

public record QuizDetailDto
{
    public int Id { get; init; }
    public string TopicName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public List<QuestionDto> Questions { get; init; } = new();
}

public record QuestionDto
{
    public int Id { get; init; }
    public string Text { get; init; } = string.Empty;
    public int OrderIndex { get; init; }
    public List<AnswerOptionDto> AnswerOptions { get; init; } = new();
}

public record AnswerOptionDto
{
    public int Id { get; init; }
    public string Text { get; init; } = string.Empty;
    public bool IsCorrect { get; init; }
}

/// <summary>
/// Quiz as seen by players. Same shape as <see cref="QuizDetailDto"/> but without the
/// correct answers, so the answer key is never sent to the browser.
/// </summary>
public record QuizPlayDto
{
    public int Id { get; init; }
    public string TopicName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public List<PlayQuestionDto> Questions { get; init; } = new();
}

public record PlayQuestionDto
{
    public int Id { get; init; }
    public string Text { get; init; } = string.Empty;
    public int OrderIndex { get; init; }
    public List<PlayAnswerOptionDto> AnswerOptions { get; init; } = new();
}

public record PlayAnswerOptionDto
{
    public int Id { get; init; }
    public string Text { get; init; } = string.Empty;
}

public static class QuizDtoMappings
{
    public static QuizPlayDto ToPlayDto(this QuizDetailDto quiz) => new()
    {
        Id = quiz.Id,
        TopicName = quiz.TopicName,
        Description = quiz.Description,
        Questions = quiz.Questions
            .Select(q => new PlayQuestionDto
            {
                Id = q.Id,
                Text = q.Text,
                OrderIndex = q.OrderIndex,
                AnswerOptions = q.AnswerOptions
                    .Select(a => new PlayAnswerOptionDto { Id = a.Id, Text = a.Text })
                    .ToList()
            })
            .ToList()
    };
}

public record CreateQuizRequest
{
    public string TopicName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public List<CreateQuestionRequest> Questions { get; init; } = new();
}

public record CreateQuestionRequest
{
    public string Text { get; init; } = string.Empty;
    public List<CreateAnswerOptionRequest> AnswerOptions { get; init; } = new();
}

public record CreateAnswerOptionRequest
{
    public string Text { get; init; } = string.Empty;
    public bool IsCorrect { get; init; }
}

public record UpdateQuizRequest
{
    public string TopicName { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public List<CreateQuestionRequest> Questions { get; init; } = new();
}
