using Microsoft.EntityFrameworkCore;
using ResumeScreeningAPI.Data;
using ResumeScreeningAPI.Services;
using ResumeScreeningAPI.Models;
using Microsoft.AspNetCore.Http;
using UglyToad.PdfPig;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Database configuration targeting local Sqlite instance
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

// Core security services initialization injection
builder.Services.AddAntiforgery();

builder.Services.AddHttpClient<GeminiService>(); 
builder.Services.AddScoped<ResumeService>();

var app = builder.Build();

app.UseDefaultFiles(); 
app.UseStaticFiles();  

app.UseAntiforgery();

// ==========================================
// STEP 1: Save Candidate Profile
// ==========================================
app.MapPost("/api/candidates", async (CandidateInput input, ApplicationDbContext db) =>
{
    if (string.IsNullOrEmpty(input.Name) || string.IsNullOrEmpty(input.Email))
        return Results.BadRequest("Name and Email are required.");

    var candidate = await db.Candidates
        .FirstOrDefaultAsync(c => c.Email.ToLower() == input.Email.ToLower());

    if (candidate == null)
    {
        candidate = new Candidate { Name = input.Name, Email = input.Email };
        db.Candidates.Add(candidate);
        await db.SaveChangesAsync();
    }

    return Results.Ok(new { id = candidate.Id });
});

// ==========================================
// STEP 2: FormData Binary Upload & Real Text Extraction
// ==========================================
app.MapPost("/api/resumes/upload", async (HttpRequest request, ApplicationDbContext db) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest("Media type mismatch configuration.");

    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    
    if (file == null || file.Length == 0) 
        return Results.BadRequest("No file uploaded.");
    
    if (!int.TryParse(form["candidateId"], out int candidateId))
        return Results.BadRequest("Missing candidate linkage references.");

    // REAL PDF TEXT EXTRACTION ENGINE USING PDFPIG
    var extractedTextBuilder = new StringBuilder();
    try
    {
        using (var stream = file.OpenReadStream())
        using (var pdfDocument = PdfDocument.Open(stream))
        {
            foreach (var page in pdfDocument.GetPages())
            {
                extractedTextBuilder.AppendLine(page.Text);
            }
        }
    }
    catch (Exception ex)
    {
        return Results.BadRequest($"Failed to parse PDF text content: {ex.Message}");
    }

    string finalExtractedText = extractedTextBuilder.ToString();

    if (string.IsNullOrWhiteSpace(finalExtractedText))
    {
        return Results.BadRequest("The uploaded PDF appears to be empty or contains non-scannable image text.");
    }

    // Track baseline entity row records within the Resumes tracking snapshot table
    var resumeRecord = new Resume
    {
        CandidateId = candidateId,
        FileName = file.FileName,
        FilePath = $"/uploads/{file.FileName}",
        RawText = finalExtractedText
    };
    db.Resumes.Add(resumeRecord);

    // Track baseline entity row records within the Evaluations evaluation model tracking matrix
    var evaluation = new ResumeEvaluation
    {
        CandidateId = candidateId,
        ResumeText = finalExtractedText,
        ScoreResultJson = "Awaiting AI screening assessment...",
        UploadedAt = DateTime.UtcNow
    };
    db.ResumeEvaluations.Add(evaluation);
    
    await db.SaveChangesAsync();

    return Results.Ok(new { resumeId = evaluation.Id });
}).DisableAntiforgery();

// ==========================================
// STEP 3: Run AI Assessment 
// ==========================================
app.MapPost("/api/resumes/screen", async (ScreenInput input, ApplicationDbContext db, GeminiService gemini) =>
{
    var evaluation = await db.ResumeEvaluations.FindAsync(input.ResumeId);
    if (evaluation == null) return Results.NotFound("Resume record tracking entry not found.");

    string geminiResultJson = await gemini.ScreenResumeAsync(evaluation.ResumeText, input.JobDescription);

    evaluation.ScoreResultJson = geminiResultJson;
    await db.SaveChangesAsync();

    return Results.Ok(new { result = geminiResultJson });
});

// ==========================================
// SIDEBAR WORKSPACE HISTORY ENDPOINTS (TYPO FIXED HERE)
// ==========================================
app.MapGet("/api/history", async (ApplicationDbContext db) =>
{
    var history = await db.Candidates
        .Include(c => c.Evaluations)
        .OrderBy(c => c.Name)
        .Select(c => new 
        {
            c.Id,
            c.Name,
            Resumes = c.Evaluations
                .OrderByDescending(e => e.UploadedAt)
                .Select(e => new { e.Id, e.UploadedAt })
                .ToList()
        })
        .ToListAsync();

    return Results.Ok(history);
});

app.MapGet("/api/evaluation/{id}", async (int id, ApplicationDbContext db) =>
{
    var evaluation = await db.ResumeEvaluations.FindAsync(id);
    return evaluation is not null ? Results.Ok(evaluation) : Results.NotFound();
});

app.Run();

public record CandidateInput(string Name, string Email);
public record ScreenInput(int ResumeId, string JobDescription);