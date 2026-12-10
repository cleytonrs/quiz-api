using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuizApp.Authorization;
using QuizApp.DTOs;
using QuizApp.Services;

namespace QuizApp.Controllers;

[ApiController]
[Route("api/quizzes")]
public class QuizController : ControllerBase
{
    private readonly IQuizService _quizService;

    public QuizController(IQuizService quizService)
    {
        _quizService = quizService;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<QuizSummaryDto>>> GetAllQuizzes()
    {
        var quizzes = await _quizService.GetAllQuizzesAsync();
        return Ok(quizzes);
    }

    /// <summary>Public view used to play a quiz: never includes the correct answers.</summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<QuizPlayDto>> GetQuizById(int id)
    {
        var quiz = await _quizService.GetQuizByIdAsync(id);
        return Ok(quiz.ToPlayDto());
    }

    /// <summary>Full view (with the answer key) used by administrators to edit a quiz.</summary>
    [Authorize(Policy = AppPolicies.AdminOnly)]
    [HttpGet("{id}/admin")]
    public async Task<ActionResult<QuizDetailDto>> GetQuizForAdmin(int id)
    {
        var quiz = await _quizService.GetQuizByIdAsync(id);
        return Ok(quiz);
    }

    [Authorize(Policy = AppPolicies.AdminOnly)]
    [HttpPost]
    public async Task<ActionResult<QuizDetailDto>> CreateQuiz([FromBody] CreateQuizRequest request)
    {
        var quiz = await _quizService.CreateQuizAsync(request);
        return CreatedAtAction(nameof(GetQuizById), new { id = quiz.Id }, quiz);
    }

    [Authorize(Policy = AppPolicies.AdminOnly)]
    [HttpPut("{id}")]
    public async Task<ActionResult<QuizDetailDto>> UpdateQuiz(int id, [FromBody] UpdateQuizRequest request)
    {
        var quiz = await _quizService.UpdateQuizAsync(id, request);
        return Ok(quiz);
    }

    [Authorize(Policy = AppPolicies.AdminOnly)]
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteQuiz(int id)
    {
        await _quizService.DeleteQuizAsync(id);
        return NoContent();
    }
}
