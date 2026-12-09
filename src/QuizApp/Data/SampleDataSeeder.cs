using Microsoft.EntityFrameworkCore;

using QuizApp.Models;

namespace QuizApp.Data;

/// <summary>
/// Inserts a small set of sample quizzes so a fresh deployment (e.g. the live demo)
/// is usable right away. Runs only when the database has no quizzes.
/// </summary>
public static class SampleDataSeeder
{
    public static async Task SeedAsync(QuizAppDbContext db, CancellationToken cancellationToken = default)
    {
        if (await db.Quizzes.AnyAsync(cancellationToken))
        {
            return;
        }

        DateTime now = DateTime.UtcNow;

        db.Quizzes.AddRange(
            CreateQuiz(now, "C# Fundamentals", "Core concepts of the C# language.",
                ("Which keyword declares a value that cannot change after compilation?",
                    new[] { "const", "readonly", "static", "sealed" }, 0),
                ("What does the 'async' modifier allow inside a method?",
                    new[] { "Using 'await'", "Running on a new thread", "Returning only void", "Skipping exceptions" }, 0),
                ("Which type is a value type?",
                    new[] { "string", "int", "object", "List<int>" }, 1),
                ("What does LINQ's 'Where' return?",
                    new[] { "A single element", "A boolean", "A filtered sequence", "A dictionary" }, 2)),
            CreateQuiz(now, "ASP.NET Core Web APIs", "HTTP, middleware and dependency injection in ASP.NET Core.",
                ("Which service lifetime creates one instance per HTTP request?",
                    new[] { "Singleton", "Transient", "Scoped", "Static" }, 2),
                ("Which status code fits a successful POST that created a resource?",
                    new[] { "200 OK", "201 Created", "204 No Content", "302 Found" }, 1),
                ("Where is the order of middleware defined?",
                    new[] { "In appsettings.json", "In the controller attributes", "In the request pipeline (Program.cs)", "In the .csproj file" }, 2),
                ("What does a JWT bearer token carry to the API?",
                    new[] { "The user's password", "Signed claims about the user", "The database connection string", "The server certificate" }, 1)),
            CreateQuiz(now, "Messaging & Integration", "Concepts behind event-driven integrations.",
                ("Why should message handlers be idempotent?",
                    new[] { "To run faster", "Because a message can be delivered more than once", "To avoid using a database", "To skip retries" }, 1),
                ("What is a dead-letter queue used for?",
                    new[] { "Storing messages that repeatedly fail processing", "Deleting old messages", "Encrypting messages", "Sending emails" }, 0),
                ("What is a common retry strategy for transient failures?",
                    new[] { "Retry immediately forever", "Exponential backoff", "Never retry", "Restart the server" }, 1),
                ("In publish/subscribe, who receives a published event?",
                    new[] { "Only the first consumer", "Every subscriber of that topic", "Only the publisher", "Nobody until polled by the publisher" }, 1)));

        await db.SaveChangesAsync(cancellationToken);
    }

    private static Quiz CreateQuiz(
        DateTime now,
        string topic,
        string description,
        params (string Text, string[] Options, int CorrectIndex)[] questions)
    {
        var quiz = new Quiz
        {
            TopicName = topic,
            Description = description,
            CreatedAt = now,
            UpdatedAt = now
        };

        for (int i = 0; i < questions.Length; i++)
        {
            (string text, string[] options, int correctIndex) = questions[i];
            var question = new Question { Text = text, OrderIndex = i };

            for (int j = 0; j < options.Length; j++)
            {
                question.AnswerOptions.Add(new AnswerOption { Text = options[j], IsCorrect = j == correctIndex });
            }

            quiz.Questions.Add(question);
        }

        return quiz;
    }
}
