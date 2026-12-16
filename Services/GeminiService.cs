using System.Net;
using System.Text;
using System.Text.Json;

namespace ResumeScreeningAPI.Services
{
    public class GeminiService
    {
        private readonly HttpClient _httpClient;
        private readonly string _apiKey;

        public GeminiService(HttpClient httpClient, IConfiguration configuration)
        {
            _httpClient = httpClient;
            _apiKey = configuration["Gemini:ApiKey"] 
                ?? throw new InvalidOperationException("Gemini API key is missing in appsettings.json.");
        }

        public async Task<string> ScreenResumeAsync(string resumeText, string jobDescription)
        {
            var prompt = $@"You are an expert ATS (Applicant Tracking System) and Technical Recruiter.
Evaluate the following resume against the provided job description.

Provide a structured evaluation with:
1. Match Percentage (0-100%) with brief reasoning
2. Core Skills Found
3. Missing Skills/Keywords
4. Summary of Candidate Fit

Job Description:
{jobDescription}

Resume Content:
{resumeText}";

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[]
                        {
                            new { text = prompt }
                        }
                    }
                }
            };

            var jsonContent = JsonSerializer.Serialize(requestBody);

            string[] models = { "gemini-2.5-flash", "gemini-3.5-flash-lite" };

            foreach (var model in models)
            {
                for (int attempt = 1; attempt <= 2; attempt++)
                {
                    var url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={_apiKey}";
                    using var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");
                    var response = await _httpClient.PostAsync(url, content);

                    if (response.IsSuccessStatusCode)
                    {
                        var responseString = await response.Content.ReadAsStringAsync();
                        using var doc = JsonDocument.Parse(responseString);
                        return doc.RootElement
                            .GetProperty("candidates")[0]
                            .GetProperty("content")
                            .GetProperty("parts")[0]
                            .GetProperty("text")
                            .GetString() ?? "No evaluation returned.";
                    }

                    if (response.StatusCode == HttpStatusCode.ServiceUnavailable ||
                        response.StatusCode == HttpStatusCode.TooManyRequests ||
                        response.StatusCode == HttpStatusCode.NotFound)
                    {
                        await Task.Delay(1500 * attempt);
                        continue;
                    }

                    var errorBody = await response.Content.ReadAsStringAsync();
                    return $"Error communicating with AI service: {response.StatusCode} - {errorBody}";
                }
            }

            return "AI service is temporarily overloaded across all models. Please try again in a few seconds.";
        }
    }
}
