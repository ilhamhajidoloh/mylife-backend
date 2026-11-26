using System.ComponentModel.DataAnnotations;
using back_mylife.Data;
using back_mylife.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace back_mylife.Controllers;

[Route("api/[controller]")]
public class NoteController(AppDbContext context) : AuthorizedApiController
{
    [HttpGet("{userId:guid}")]
    public async Task<IActionResult> GetNotes(Guid userId, [FromQuery] string? search = null)
    {
        if (!IsCurrentUser(userId)) return Forbid();

        var query = context.Notes.AsNoTracking().Where(note => note.UserId == userId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(note =>
                note.Title.ToLower().Contains(term) ||
                (note.Content != null && note.Content.ToLower().Contains(term)));
        }

        return Ok(await query
            .OrderBy(note => note.RemindAt == null)
            .ThenBy(note => note.RemindAt)
            .ThenByDescending(note => note.UpdatedAt)
            .ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> CreateNote([FromBody] SaveNoteRequest request)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var note = new Note
        {
            UserId = CurrentUserId,
            Title = request.Title.Trim(),
            Content = NormalizeContent(request.Content),
            RemindAt = request.RemindAt,
            ReminderMinutes = NormalizeReminderMinutes(request.ReminderMinutes),
        };

        context.Notes.Add(note);
        await context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetNotes), new { userId = note.UserId }, note);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateNote(Guid id, [FromBody] SaveNoteRequest request)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var note = await context.Notes.FindAsync(id);
        if (note == null || note.UserId != CurrentUserId) return NotFound();

        var reminderMinutes = NormalizeReminderMinutes(request.ReminderMinutes);
        if (note.RemindAt != request.RemindAt || note.ReminderMinutes != reminderMinutes)
        {
            note.ReminderSentAt = null;
        }

        note.Title = request.Title.Trim();
        note.Content = NormalizeContent(request.Content);
        note.RemindAt = request.RemindAt;
        note.ReminderMinutes = reminderMinutes;
        note.UpdatedAt = DateTime.UtcNow;

        await context.SaveChangesAsync();
        return Ok(note);
    }

    [HttpPut("{id:guid}/reminder-sent")]
    public async Task<IActionResult> MarkReminderSent(Guid id)
    {
        var note = await context.Notes.FindAsync(id);
        if (note == null || note.UserId != CurrentUserId) return NotFound();
        if (!note.RemindAt.HasValue) return BadRequest(new { message = "Note นี้ไม่ได้ตั้งเวลาแจ้งเตือน" });

        note.ReminderSentAt = DateTime.UtcNow;
        note.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return Ok(note);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteNote(Guid id)
    {
        var note = await context.Notes.FindAsync(id);
        if (note == null || note.UserId != CurrentUserId) return NotFound();

        context.Notes.Remove(note);
        await context.SaveChangesAsync();
        return Ok(new { message = "ลบ Note สำเร็จ" });
    }

    private static string? NormalizeContent(string? content) =>
        string.IsNullOrWhiteSpace(content) ? null : content.Trim();

    private static int NormalizeReminderMinutes(int minutes) => Math.Clamp(minutes, 0, 10080);
}

public sealed class SaveNoteRequest
{
    [Required(ErrorMessage = "กรุณาระบุหัวข้อ Note")]
    [StringLength(1000)]
    public string Title { get; set; } = string.Empty;

    [StringLength(4000)]
    public string? Content { get; set; }

    public DateTime? RemindAt { get; set; }

    [Range(0, 10080)]
    public int ReminderMinutes { get; set; } = 15;
}
